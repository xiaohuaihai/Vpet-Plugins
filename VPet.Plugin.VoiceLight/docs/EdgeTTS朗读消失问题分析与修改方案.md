# 开启聆听后 EdgeTTS 朗读消失：定位与修改方案

> 状态：**仅分析与方案，未改源码、未编译、未做 VPet 实机听感验证**
> 结论来自本机反编译、缓存文件、音频回环探针与 EdgeTTS 延时探针，探针都在 `_trash/2026-12-16/` 下。
> 当前 VPet 进程已退出，`Setting.lps` 里 `VoiceLight:Enabled#False`、`EdgeTTS:Enable#True`。

## 一、结论速览

- **主因（高置信）：EdgeTTS 的播放门控卡时间窗，第一次合成的台词大概率被静默跳过。**
  VoiceLight 全部用 `MW.Main.SayRnd(text, true)`（`force=true`），走「Say 动画 A_Start → 动画结束回调里才 ShowMsg 开始打字 → MessageBar 150ms 打 2 个字」。
  EdgeTTS 合成完成后必须在这个窗口内命中它的播放条件，否则直接 `return`、不出声；
  而首次联网合成实测约 **2.3 秒**（一次采样，网络波动会更大），窗口只有 **2.15–3.08 秒**（取决于随机到的 Say 动画变体），是最紧的边界。
  三条语音缓存已落盘（18:28:06 / 18:28:23 / 18:30:35），说明**合成成功、只是没被播放**。
- **次因（代码路径成立，未实机确认是否发生在你机器）：自听回声。**
  `StartListening()` 先开麦再喊「**萝莉斯**开始认真听啦……「**萝莉斯**」试试嘛～」，唤醒应答又是「在呢在呢，WAIT！**萝莉斯**竖起耳朵听着哦～」，开/关灯台词也带 `{PetName}`（萝莉斯）。
  SAPI 在播放时可能从扬声器听到唤醒词，再次触发 `WakeAcknowledged` → 又 `SayRnd` → EdgeTTS 的 `latestSpeech` 变化会把上一条待播语音判掉，或不断重置气泡/动画，表现也会像「没声 / 断续」。
- **排除项：不是 SAPI 抢占音频输出设备。**
  本机回环探针实测：SAPI 连续识别开启前后，`SoundPlayer` 峰值 0.36625612 → 0.36625612，WPF `MediaPlayer` 播放缓存 mp3 峰值 0.27189416 → 0.27189535，完全一致。
- **立即可做的验证**：三条台词现在都已进缓存（缓存命中走毫秒级快路径）。**再开启一次聆听**，如果这次能听到「萝莉斯开始认真听啦……」，就坐实是首次合成的时序问题；若连已缓存台词也仍然无声，再按第七节查 `PlayingVoice` / MediaElement 失败。
- **改法一句话**：VoiceLight 侧做「合成落盘后补播一次」+ 播放期间屏蔽 SAPI 自听；可选再从 EdgeTTS 门控根因修（不在本项目内，作为备选）。

## 二、EdgeTTS 的播放门控链路（反编译事实）

EdgeTTS 是创意工坊 mod `3018320779`（`D:\steam\steamapps\workshop\content\1920960\3018320779\plugin\VPet.Plugin.VPetTTS.dll` + `EdgeTTS.Net.dll`）。

1. `LoadPlugin` 把 `GenerateSpeech` 注册进宿主 `MW.Main.SayProcess`（`List<Action<SayInfo>>`）。
2. `Main.Say(...)` 在后台 `Task.Run` 中依次执行 `OnSay` → `SayProcess.ForEach(a => a(sayinfo))`（EdgeTTS 在这里启动）→ `force` 为真时 `Display(graphName, A_Start, <Say>b__3)`。
3. `GenerateSpeech(SayInfo speech)`（async void）：
   - `latestSpeech = speech`；
   - 若 `Set.Enable == true`，`Task.Run` 里算缓存路径：
     `cache\voice\<Hash(speaker\npitchStr\nrateStr\nfilteredText)>.mp3`；
   - **文件存在则直接返回 `Uri(path)`（毫秒级）**；
   - 不存在就新建 `EdgeTTSClient(true, false, 1000)`，`SynthesisAsync(text, speaker, pitch, rate, "+100%").WaitAsync(30s)` 联网合成，写 `*.tmp` 后 `File.Move` 到缓存路径；
   - 完成后若 `latestSpeech == speech`，`await main.Dispatcher.InvokeAsync(b__0, DispatcherPriority.Background)`。
4. `<GenerateSpeech>b__0`（UI 线程）的播放条件只有三条，全不满足就**静默 return**：
   - `GraphInfo dt = main.DisplayType; bool sameGraph = dt.Name.Equals(speech.GraphName, OrdinalIgnoreCase);`
   - ① `sameGraph && dt.Animat == 1(A_Start)` → `PlayVoice(voice)`；
   - ② `main.MsgBar is MessageBar mb && mb.Visibility == Visible` 且 `speech` 是 `SayInfoWithOutStream` 且 `mb.ShowTimer.Enabled` 且 `speech.Text.StartsWith(mb.TText.Text, Ordinal)` → `PlayVoice(voice)`；
   - ③ `speech` 是 `SayInfoWithStream` && `sameGraph` && `dt.Animat == 2(B_Loop)` && `!mb.EndTimer.Enabled` → `PlayVoice(voice)`。
5. 宿主 `force=true` 的 `Say`：
   - `Display(graphName, A_Start, b__3)` 先把 `DisplayType` 设为该 Say 动画的 `A_Start`；
   - 等 A_Start 动画播完才执行 `<Say>b__3`：`ShowMsg()` 然后 `DisplayBLoopingForce(graphName)`；
   - `MessageBar.Show` 开始 `ShowTimer`（`Interval=150ms`，每 tick 取 `Math.Min(2, count)` 个字追加到 `TText`）；打字完 `ShowTimer.Stop()`。

因此 `b__0` 能播出的截止时间是：**A_Start 动画时长 + 打字时长**（如果合成的在 A_Start 期间完成，直接命中条件①，不受打字时长限制）。

## 三、时间账（为什么「合成成功但没声」）

本机核心桌宠 `mod\0000_core\pet\vup\Say\` 有 4 个变体，`FindName(GraphType.Say)` 每次随机取一个；A_Start 帧时长按文件名后缀毫秒相加：

| Say 变体 | A_Start 时长 |
| --- | ---: |
| Serious | 500 ms |
| Shy | 625 ms |
| Shining | 875 ms |
| Self | 1125 ms |

VoiceLight 现有台词长度与窗口（打字时长 = `ceil(len / 2) × 150ms`）：

| 台词 | 字数 | 打字时长 | 最紧窗口(Serious) | 最宽窗口(Self) |
| --- | ---: | ---: | ---: | ---: |
| 开始认真听啦…「萝莉斯」试试嘛～ | 26 | 1950 ms | 2450 ms | 3075 ms |
| 收起小耳朵…有事再喊我呀～ | 23 | 1800 ms | 2300 ms | 2925 ms |
| 在呢在呢…竖起耳朵听着哦～ | 21 | 1650 ms | 2150 ms | 2775 ms |
| 关灯台词「好嘞～萝莉斯给…」 | 26 | 1950 ms | 2450 ms | 3075 ms |
| 开灯台词「开灯开灯～…」 | 24 | 1800 ms | 2300 ms | 2925 ms |

EdgeTTS 首次合成延时实测：`_trash\2026-12-16\edgetts-latency-probe` 直接调用工坊 `EdgeTTS.Net.dll`（`zh-CN-XiaoyiNeural`、`+10.00Hz`、`+0.00%`、`+100%`、新文本 14 字）**耗时 2303 ms**，`Code=Success`，音频流 19296 字节。仅一次采样，不含网络抖动；每次 `GenerateSpeech` 都会 `new EdgeTTSClient(...)` 重新建连。

2303 ms 正好卡在窗口下沿：随机到 Serious/Shy 的短动画就超时；网络稍慢（>2.8s）则几乎必超时。超时后 `b__0` 三条全不满足，直接 return → **听不到声音，但 mp3 已经写进缓存**。缓存里今天的三个新文件正好对应 VoiceLight 三句新台词（`hash-probe` 反查哈希核对）：

| 缓存文件（`D:\steam\steamapps\common\VPet\cache\voice\`） | 大小 | 修改时间 | 对应台词 |
| --- | ---: | --- | --- |
| `C0839174C74C145F.mp3` | 29664 B | 18:28:06 | 开始认真听啦…（首次开启聆听） |
| `698B131292A83B65.mp3` | 27792 B | 18:28:23 | 收起小耳朵…（停止聆听） |
| `683C26C87750FC4F.mp3` | 28656 B | 18:30:35 | 在呢在呢…（唤醒确认） |

`Setting.lps`：`EdgeTTS:Enable#True`、`Speaker#zh-CN-XiaoyiNeural|Rate#0|Pitch#10`，配置正常，不是被禁用。
**缓存命中时** `File.Exists` 只需毫秒级，`b__0` 基本都会在 A_Start 期间执行并走条件① → 所以「第一次没声、以后再听又有声」是这套链路的典型表现；这也是我判断主因的关键。

### 为什么平时点桌宠说话看起来正常？

普通对话走 `SayRnd(text, false)`：不强制 Display，通常直接 `ShowMsg` 并开始打字。虽然也有同样的窗口限制（打字时长更短），但游戏内固定台词早就被缓存过，命中快路径；偶尔遇到长文本首次合成同样可能没声。VoiceLight 的台词全是**独有的新文本**，每条第一次必然走慢合成，所以一开聆听就「整套朗读消失」。

## 四、次因：自听回声会把语音链路继续搅乱

代码路径（`VoiceLightPlugin.cs`、`VoiceEngine.cs`）：

1. `StartListening()` 第 233 行 `_voice.TryStart(...)` 已经 `RecognizeAsync(Multiple)` 开麦监听；第 238 行紧接着 `Say("萝莉斯开始认真听啦，WAIT喊一声「萝莉斯」试试嘛～")`。
2. 唤醒应答第 145 行：`"在呢在呢，WAIT！萝莉斯竖起耳朵听着哦～"`。
3. 开关灯台词第 355 / 371 行也都含 `{PetName}`，即「萝莉斯」。
4. 只要 EdgeTTS 出声、麦克风能拾到，SAPI 就可能把「萝莉斯」识别成唤醒词；`OnSpeechRecognized` 的 `_lastWakeAck` 只有 2 秒冷却，冷却一过就再次 `WakeAcknowledged` → `SayRnd`。
5. 每次新的 `SayRnd` 都会新建 `SayInfo` 并覆盖 EdgeTTS 的 `latestSpeech`；前一条尚未 `b__0` 的语音会被 `latestSpeech != speech` 直接丢弃，MessageBar 和 Say 动画也会被不断重置，用户听感就是没声 / 断续 / 重复。

目前 VPet 已退出，没有实机抓取「识别调试」日志，所以这一条标记为**待实测确认的风险**；但无论是否已发生，都建议一起修，否则修好首次合成后可能立刻进入刷唤醒循环。

## 五、VoiceLight 侧修改方案（推荐，改我们自己的 mod 即可）

### 11.1 合成落盘后补播（解决首次合成超时）

思路：调用 `SayRnd(text, true)` 前给 `cache\voice\*.mp3` 拍快照；后台每 200ms 轮询最多 8 秒：

- 若 `MW.Main.PlayingVoice == true` → 第一遍已成功播放，结束；
- 若检测到缓存目录出现新 mp3（EdgeTTS 合成落盘）→ 再等 450ms 给它的 `b__0` 机会；仍 `PlayingVoice == false` → 在 UI 线程**用同一句 text 再调一次 `SayRnd(text, true)`**。此时缓存已命中，`b__0` 毫秒级到达，DisplayType 正处于新的 A_Start → 条件①必中 → 出声；
- 若出现更新的台词（`_saySeq` 变化）→ 放弃旧的补播任务；
- EdgeTTS 未启用或断网时不会产生新 mp3，因此不会瞎补播；不会在正常播放时重复出声。

`VoiceLightPlugin.cs` 草稿（需落地编译验证 `GraphCore.CachePath` 与 `MW.Main.PlayingVoice` 是否在 NuGet 的 Interface 引用里可访问；若不可访问，缓存路径改用 `AppDomain.CurrentDomain.BaseDirectory` 拼 `cache\voice`，`PlayingVoice` 用反射）：

```csharp
private int _saySeq;

private void Say(string key, params object[] args)
{
    string text = Format(key, args);
    var before = SnapshotVoiceCache();
    int seq = Interlocked.Increment(ref _saySeq);
    try { MW.Main.SayRnd(text, true); } catch { return; }
    _ = Task.Run(() => RescueVoiceAsync(text, before, seq));
}

private static HashSet<string> SnapshotVoiceCache()
{
    var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    try
    {
        string dir = Path.Combine(GraphCore.CachePath, "voice");
        if (Directory.Exists(dir))
            foreach (var f in Directory.EnumerateFiles(dir, "*.mp3"))
                set.Add(Path.GetFileName(f) + "|" + File.GetLastWriteTimeUtc(f).Ticks);
    }
    catch { }
    return set;
}

private static bool HasNewVoiceFile(HashSet<string> before)
{
    try
    {
        string dir = Path.Combine(GraphCore.CachePath, "voice");
        if (!Directory.Exists(dir)) return false;
        foreach (var f in Directory.EnumerateFiles(dir, "*.mp3"))
            if (!before.Contains(Path.GetFileName(f) + "|" + File.GetLastWriteTimeUtc(f).Ticks))
                return true;
    }
    catch { }
    return false;
}

private async Task RescueVoiceAsync(string text, HashSet<string> before, int seq)
{
    for (int i = 0; i < 40; i++) // 200ms × 40 = 8s
    {
        await Task.Delay(200).ConfigureAwait(false);
        if (seq != Volatile.Read(ref _saySeq)) return;
        if (MW.Main.PlayingVoice) return;
        if (!HasNewVoiceFile(before)) continue;

        await Task.Delay(450).ConfigureAwait(false); // 给 EdgeTTS 的 b__0 留窗口
        if (seq != Volatile.Read(ref _saySeq) || MW.Main.PlayingVoice) return;
        try { MW.Dispatcher.Invoke(() => MW.Main.SayRnd(text, true)); } catch { }
        return;
    }
}
```

副作用：补播时同一句台词的 Say 动画和气泡会重开一次（因为必须重新走宿主的 `Say`）；声音能正常播的台词不会触发，缓存命中的台词直接走原快路径不触发，可以接受。如果以后想让补播不重开气泡，需要自己复刻 EdgeTTS 的缓存 hash/filter 并直接 `MW.Main.PlayVoice(uri)`，耦合太深，不推荐。

### 11.2 播放期间屏蔽 SAPI 自听（解决回声）

在 `VoiceLightPlugin` 启动一个 100ms 轮询的播放监视任务，记录 `PlayingVoice` 变为 true/结束的时间；给 `VoiceEngine` 加一个抑制谓词，识别回调开头直接丢弃：

```csharp
// VoiceLightPlugin 字段
private long _lastVoiceActiveTicks;
private long _lastVoiceEndTicks;
private volatile bool _disposed;

private void StartPlaybackMonitor()
{
    _ = Task.Run(async () =>
    {
        bool wasPlaying = false;
        while (!_disposed)
        {
            bool now = false;
            try { now = MW.Main.PlayingVoice; } catch { }
            if (now)
                Interlocked.Exchange(ref _lastVoiceActiveTicks, DateTime.UtcNow.Ticks);
            else if (wasPlaying)
                Interlocked.Exchange(ref _lastVoiceEndTicks, DateTime.UtcNow.Ticks);
            wasPlaying = now;
            await Task.Delay(100);
        }
    });
}

private bool IsEchoWindow()
{
    bool playing = false;
    try { playing = MW.Main.PlayingVoice; } catch { }
    if (playing) return true;
    long end = Interlocked.Read(ref _lastVoiceEndTicks);
    return end != 0 &&
           (DateTime.UtcNow.Ticks - end) < TimeSpan.FromMilliseconds(900).Ticks;
}
```

`VoiceEngine` 增加 `public Func<bool> RecognitionSuppressed { get; set; }`；在 `OnSpeechRecognized` 开头：

```csharp
if (RecognitionSuppressed?.Invoke() == true)
{
    FireDebug($"扬声器播放中，忽略自听「{e.Result?.Text}」");
    return; // 不更新 _wakeUntil / _lastWakeAck，不触发事件
}
```

`TryStart` 之前不需要改签名；在 VoiceLight 里给 `_voice.RecognitionSuppressed = IsEchoWindow;` 即可（字段在 `TryStart` 前或 `ApplySettings` 重建时设置）。只在真正有语音播放（`PlayingVoice` 为真及其结束后 0.9s）时屏蔽，EdgeTTS 未启用时不会影响正常听说。

同时建议**把聆听期间会念的台词里的唤醒词拿掉**，作为双保险（需同步改 4 个 lang 文件）：
- 开启聆听：`"{0}开始认真听啦，{1}喊我一声试试嘛～"`（去掉 `「{2}」`，因为唤醒词本身就是自听源；界面上仍显示当前唤醒词）；
- 唤醒应答：`"在呢在呢，{1}！竖起耳朵听着哦～"`（去掉 `{0}` 萝莉斯）；
- 开/关灯反馈：同理去掉 `{0}` 或在 `IsEchoWindow()` 守卫下保留；由于命令执行后窗口已消耗，保留问题不大。

### 11.3 可选：从 EdgeTTS 门控根因修（不在本项目内）

若能/愿意改工坊插件（注意创意工坊更新会覆盖，且影响所有桌宠，需另存本地兼容补丁）：
- `<GenerateSpeech>b__0` 第一条放宽为 `sameGraph && (Animat == A_Start || Animat == B_Loop)`；
- 第二条不再只认 `ShowTimer.Enabled`，改为气泡还处于显示期（`ShowTimer || EndTimer || 后续关泡计时器`）且文本相互前缀匹配（`so.Text.StartsWith(TText.Text) || TText.Text.StartsWith(so.Text)`）也可播。
这样首次合成不管几秒，只要气泡还在都能出声。这个方案最干净，但改动不在 `VPet_mod` 仓库，且要处理反编译/签名/工坊文件，不列为默认实施项。

## 六、建议实施顺序（并入原修改方案）

1. 先做 11.1 补播（只动 `VoiceLightPlugin.Say` + 2 个辅助方法），关闭 VPet 后 `dotnet build -c Release`，核对发布目录 DLL 时间/大小。
2. 再做 11.2 自听守卫（`VoiceLightPlugin` 监视 + `VoiceEngine.RecognitionSuppressed`）。
3. 文案去唤醒词作为可选收尾（4 个 lang 文件）。
4. 原《语音识别问题修改方案.md》的 #1/#4/#6/#10 等按原批次合并实施；`Say` 补播独立于识别逻辑，可先单独上。

## 七、回归验证清单与未决项

1. **冷合成测试**：临时把三句台词对应的 mp3 改名/移走（或换一个新唤醒词触发新文本），开启聆听：3 秒左右应听到补播的开启台词；`cache\voice` 出现新 mp3。
2. **热缓存测试**：不删缓存再次开启聆听：应直接正常出声，**不能听到两遍**（验证 `PlayingVoice` 拦截补播生效）。
3. **回声测试**：开启聆听后保持安静不喊；不应听到连续「在呢在呢…」；若开了「识别调试」，日志不应出现自己台词触发的 `唤醒确认`。然后正常喊「萝莉斯」→「关灯」应按预期。
4. **普通对话回归**：点击桌宠触发一句 EdgeTTS 语音，确认普通 TTS 仍正常；若普通新文本也无声音，那是 EdgeTTS 自身同类问题（不在本 mod），可用同一门控分析解释。
5. **未验证项**：尚未在运行中的 VPet 实机听音验证「缓存句第二次是否必出声」以及「自听回声是否真实发生」。如果 Z 确认**连已缓存的开启台词第二次也无声音**，需要再补一个探针：在 `SayRnd` 后检查 `MW.Main.PlayingVoice` 与 `VoicePlayer` 的 MediaFailed/Volume；当前证据仍优先怀疑门控时序，而不是音频设备（回环探针已排除 SAPI 抢占）。