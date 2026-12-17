using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LinePutScript.Localization.WPF;
using VPet_Simulator.Windows.Interface;

namespace VPet.Plugin.VoiceLight
{
    /// <summary>
    /// 语音关灯插件：唤醒词 + 常听，听到关灯调暗亮度并盖黑幕，听到开灯恢复。
    /// 必须是 MainPlugin 的直接子类，宿主才会反射加载。
    /// </summary>
    public class VoiceLightPlugin : MainPlugin
    {
        private static readonly string[] BundledAssemblies =
        {
            "System.Speech", "System.Management", "TinyPinyin"
        };

        static VoiceLightPlugin()
        {
            AppDomain.CurrentDomain.AssemblyResolve += ResolveBundledAssembly;
        }

        private static Assembly ResolveBundledAssembly(object sender, ResolveEventArgs args)
        {
            try
            {
                string name = new AssemblyName(args.Name).Name;
                if (!BundledAssemblies.Contains(name)) return null;
                string dir = Path.GetDirectoryName(typeof(VoiceLightPlugin).Assembly.Location);
                if (string.IsNullOrEmpty(dir)) return null;
                // 依赖放在 mod 根目录的 lib\，不进 plugin\，避免被 VPet 代码插件扫描器拦下
                var candidates = new[]
                {
                    Path.GetFullPath(Path.Combine(dir, "..", "lib", name + ".dll")),
                    Path.Combine(dir, name + ".dll")
                };
                foreach (string path in candidates)
                    if (File.Exists(path)) return Assembly.LoadFrom(path);
                return null;
            }
            catch { return null; }
        }

        public Setting Set { get; private set; } = new Setting();

        private winSetting SetWindow;
        private readonly BrightnessController _brightness = new BrightnessController();
        private ScreenOverlay _overlay;
        private HotkeyHook _hotkey;
        private VoiceEngine _voice;
        private bool _lightsOff;
        private bool _hotkeyRegistered;
        private MenuItem _listenMenuItem;
        private MenuItem _lightMenuItem;
        private MenuItem _debugMenuItem;
        private const string DebugLogName = "recognition-debug.log";
        private const long DebugLogMaxBytes = 1024 * 1024;
        private volatile bool _debugEnabled;
        private readonly ConcurrentQueue<string> _debugLogQueue = new ConcurrentQueue<string>();
        private DispatcherTimer _debugLogTimer;
        private long _lastDebugLabelTick;

        /// <summary>存档里的宠物名字，未设定时回退为「萝莉斯」。</summary>
        private string PetName => GetSaveName(false);

        /// <summary>存档里的主人称呼，未设定时回退为「主人」。</summary>
        private string HostName => GetSaveName(true);

        private string GetSaveName(bool host)
        {
            string fallback = host ? "主人" : "萝莉斯";
            try
            {
                var save = MW.GameSavesData?.GameSave;
                string value = host ? save?.HostName : save?.Name;
                return string.IsNullOrWhiteSpace(value) ? fallback : value;
            }
            catch { return fallback; }
        }

        public VoiceLightPlugin(IMainWindow mainwin) : base(mainwin)
        {
        }

        public override string PluginName => "VoiceLight";

        public override void LoadPlugin()
        {
            try { Set = new Setting(MW.Set["VoiceLight"]); }
            catch { Set = new Setting(); }

            // 默认语音关闭；亮度相关给安全默认值
            if (!Set.Contains("Enabled")) Set.Enabled = false;
            if (!Set.Contains("OffBrightness")) Set.OffBrightness = 5;
            if (!Set.Contains("WakeWindow")) Set.WakeWindow = 8;
            if (!Set.Contains("HotkeyEnabled")) Set.HotkeyEnabled = true;
            if (!Set.Contains("MinConfidence")) Set.MinConfidence = 0.5;
            if (string.IsNullOrWhiteSpace(Set.WakeWord)) Set.WakeWord = "萝莉斯";
            ValidateWakeWordOrFallback();
            _debugEnabled = Set.ShowRecognitionDebug;
            EnsureDebugLogTimer();

            try { _brightness.TryInitialize(out _); } catch { }

            // 上次异常退出时可能停留在关灯状态：先还原亮度，再清掉持久化标记
            if (Set.LightsOff)
            {
                try
                {
                    bool restored = _brightness.IsSupported && Set.SavedBrightnessValue >= 0 && _brightness.Restore();
                    if (restored)
                    {
                        Set.LightsOff = false;
                        Notify("{0}悄悄把{1}的亮度拧回来啦，昨天的黑布收好咯～", 5000, PetName, HostName);
                    }
                }
                catch { }
            }

            try
            {
                _overlay = new ScreenOverlay();
                _overlay.SetHint(Format("按 Esc 或喊“开灯”，{0}就回来啦", PetName));
                _hotkey = new HotkeyHook();
                _hotkey.HotkeyPressed += OnHotkeyPressed;
                if (Set.HotkeyEnabled)
                {
                    try
                    {
                        _hotkey.Register();
                        _hotkeyRegistered = true;
                    }
                    catch
                    {
                        _hotkeyRegistered = false;
                        Notify("{0}的 Esc 小开关没装上呢…不过{1}还能喊「开灯」叫{0}回来哦～", 6000, PetName, HostName);
                    }
                }
            }
            catch { }

            try { MW.Dispatcher.ShutdownStarted += OnShutdownStarted; } catch { }

            _voice = new VoiceEngine();
            _voice.DebugOutputEnabled = _debugEnabled;
            _voice.CommandRecognized += cmd =>
                MW.Dispatcher.BeginInvoke(new Action(() => OnVoiceCommand(cmd)));
            _voice.WakeAcknowledged += () =>
                MW.Dispatcher.BeginInvoke(new Action(() => Say("来了来了，{1}！", PetName, HostName)));
            _voice.RecognitionDebug += line =>
            {
                if (!_debugEnabled) return;
                MW.Dispatcher.BeginInvoke(new Action(() => OnRecognitionDebug(line)));
            };

            if (Set.Enabled) StartListeningDelayed();
            SaveSettings();
        }

        private void OnShutdownStarted(object sender, EventArgs e)
        {
            try
            {
                _debugLogTimer?.Stop();
                FlushDebugLog();
            }
            catch { }
            if (!_lightsOff) return;
            try
            {
                if (_brightness.IsSupported) _brightness.Restore();
                Set.LightsOff = false;
                SaveSettings();
            }
            catch { }
        }

        public void SaveSettings()
        {
            try { MW.Set["VoiceLight"] = Set; } catch { }
        }

        /// <summary>先翻译再格式化，避免把名字拼进 key 导致查不到词条。</summary>
        private static string Format(string key, params object[] args)
        {
            string text = key.Translate();
            return args != null && args.Length > 0 ? string.Format(text, args) : text;
        }

        private void Say(string key, params object[] args)
        {
            try { MW.Main.SayRnd(Format(key, args), true); } catch { }
        }

        private void Notify(string key, int milliseconds, params object[] args)
        {
            try { MW.Main.LabelDisplayShow(Format(key, args), milliseconds); } catch { }
        }

        /// <summary>设置窗口保存后调用：同步热键、重建语法并按需重启聆听。</summary>
        public void ApplySettings()
        {
            ValidateWakeWordOrFallback();
            _debugEnabled = Set.ShowRecognitionDebug;
            if (_voice != null) _voice.DebugOutputEnabled = _debugEnabled;
            SaveSettings();

            if (_hotkey != null)
            {
                try
                {
                    if (Set.HotkeyEnabled && !_hotkeyRegistered)
                    {
                        _hotkey.Register();
                        _hotkeyRegistered = true;
                    }
                    else if (!Set.HotkeyEnabled && _hotkeyRegistered)
                    {
                        _hotkey.Unregister();
                        _hotkeyRegistered = false;
                    }
                }
                catch
                {
                    _hotkeyRegistered = false;
                    Notify("{0}的 Esc 小开关没装上呢…不过{1}还能喊「开灯」叫{0}回来哦～", 6000, PetName, HostName);
                }
            }

            UpdateDebugMenu();

            if (_voice == null) return;
            if (_voice.IsListening) _voice.Stop();
            if (Set.Enabled) StartListeningDelayed();
            else UpdateListenMenu();
        }

        private void StartListeningDelayed()
        {
            _ = Task.Run(async () =>
            {
                await Task.Delay(1500);
                StartListening();
            });
        }

        private void ValidateWakeWordOrFallback()
        {
            if (string.IsNullOrWhiteSpace(Set.WakeWord)) Set.WakeWord = "萝莉斯";
            if (VoiceEngine.HasWakeConflict(Set.WakeWord, out var conflict))
            {
                string bad = Set.WakeWord;
                Set.WakeWord = "萝莉斯";
                Notify("唤醒词「{0}」和命令词「{1}」冲突，已自动换回「萝莉斯」～", 6000, bad, conflict);
            }
        }

        private void StartListening()
        {
            if (_voice == null || _voice.IsListening) return;
            if (_voice.TryStart(Set.WakeWord, Set.WakeWindow, Set.MinConfidence, out var error))
            {
                MW.Dispatcher.Invoke(() =>
                {
                    UpdateListenMenu();
                    Say("{0}开始认真听啦，{1}喊一声「{2}」试试嘛～", PetName, HostName, Set.WakeWord);
                });
                return;
            }

            Set.Enabled = false;
            SaveSettings();
            string message = Format("{0}的小耳朵没连上呢：", PetName) + error;
            MW.Dispatcher.Invoke(() =>
            {
                UpdateListenMenu();
                try { MW.Main.LabelDisplayShow(message, 6000); } catch { }
            });
        }

        private void StopListening()
        {
            if (_voice == null) return;
            _voice.Stop();
            UpdateListenMenu();
            Say("{0}把小耳朵收起来咯，{1}有事再喊我呀～", PetName, HostName);
        }

        private void UpdateListenMenu()
        {
            if (_listenMenuItem == null) return;
            _listenMenuItem.Header = Set.Enabled ? "停止聆听".Translate() : "开始聆听".Translate();
        }

        private void UpdateLightMenu()
        {
            if (_lightMenuItem == null) return;
            _lightMenuItem.Header = _lightsOff ? "立即开灯".Translate() : "立即关灯".Translate();
        }

        private void UpdateDebugMenu()
        {
            if (_debugMenuItem == null) return;
            _debugMenuItem.Header = Set.ShowRecognitionDebug ? "识别调试：开".Translate() : "识别调试：关".Translate();
        }

        private void OnRecognitionDebug(string line)
        {
            if (!_debugEnabled) return;
            WriteDebugLog(line);
            long now = Environment.TickCount64;
            if (now - _lastDebugLabelTick < 300) return;
            _lastDebugLabelTick = now;
            try { MW.Main.LabelDisplayShow(line, 5000); } catch { }
        }

        private void EnsureDebugLogTimer()
        {
            if (_debugLogTimer != null) return;
            _debugLogTimer = new DispatcherTimer
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            _debugLogTimer.Tick += (s, e) => FlushDebugLog();
            _debugLogTimer.Start();
        }

        private void WriteDebugLog(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            _debugLogQueue.Enqueue(line);
        }

        private void FlushDebugLog()
        {
            if (_debugLogQueue.IsEmpty) return;
            var sb = new StringBuilder();
            while (sb.Length < 64 * 1024 && _debugLogQueue.TryDequeue(out var line))
                sb.AppendLine(line);
            if (sb.Length == 0) return;

            try
            {
                string dir = ModStorage.GetPath("VoiceLight");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, DebugLogName);
                var fi = new FileInfo(path);
                if (fi.Exists && fi.Length >= DebugLogMaxBytes)
                {
                    string oldPath = Path.Combine(dir, "recognition-debug.old.log");
                    try { File.Move(path, oldPath, true); }
                    catch { try { File.Delete(path); } catch { } }
                }
                File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        private void OnVoiceCommand(VoiceCommand command)
        {
            switch (command)
            {
                case VoiceCommand.LightOff:
                    TurnOffLights();
                    break;
                case VoiceCommand.LightOn:
                    TurnOnLights();
                    break;
            }
        }

        private void OnHotkeyPressed()
        {
            MW.Dispatcher.Invoke(() =>
            {
                if (_lightsOff) TurnOnLights();
            });
        }

        public void ToggleLightsManually()
        {
            if (_lightsOff) TurnOnLights();
            else TurnOffLights();
        }

        private void TurnOffLights()
        {
            if (_lightsOff) return;

            if (Set.HotkeyEnabled && !_hotkeyRegistered)
            {
                Notify("{0}没抢到 Esc 小开关，怕{1}出不来，这次先不拉黑布啦～", 6000, PetName, HostName);
                return;
            }

            _lightsOff = true;

            if (_brightness.IsSupported)
            {
                _brightness.SaveCurrent();
                bool ok = _brightness.SetBrightness((int)Math.Round(Set.OffBrightness));
                Set.SavedBrightnessValue = _brightness.SavedBrightness;
                if (!ok)
                    Notify("{0}没找到{1}的开关呢～给{1}拉张小黑布，呼啦一下暗下来！", 4000, PetName, HostName);
            }
            else
            {
                Notify("{0}找不到{1}屏幕的亮度旋钮啦，先给{1}拉块黑布顶一顶～", 4000, PetName, HostName);
            }

            Set.LightsOff = true;
            SaveSettings();

            try { _overlay?.ShowDim(); } catch { }
            UpdateLightMenu();
            Say("好嘞～{0}给{1}把灯灯藏起来啦，黑布呼～盖好！", PetName, HostName);
        }

        private void TurnOnLights()
        {
            if (!_lightsOff) return;
            _lightsOff = false;

            if (_brightness.IsSupported && !_brightness.Restore() && Set.SavedBrightnessValue >= 0)
                _brightness.SetBrightness((int)Math.Round(Set.SavedBrightnessValue));

            Set.LightsOff = false;
            SaveSettings();

            try { _overlay?.HideDim(); } catch { }
            UpdateLightMenu();
            Say("开灯开灯～{1}的小屋亮起来咯，{0}完成啦～", PetName, HostName);
        }

        public override void Setting()
        {
            if (SetWindow == null)
            {
                SetWindow = new winSetting(this);
                SetWindow.Closed += (s, e) => { SetWindow = null; };
                SetWindow.Show();
            }
            else
            {
                if (SetWindow.WindowState == WindowState.Minimized)
                    SetWindow.WindowState = WindowState.Normal;
                SetWindow.Activate();
            }
        }

        public override void LoadDIY()
        {
            try
            {
                var menu = new MenuItem
                {
                    Header = "语音关灯".Translate(),
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center
                };

                _listenMenuItem = new MenuItem
                {
                    Header = Set.Enabled ? "停止聆听".Translate() : "开始聆听".Translate(),
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center
                };
                _listenMenuItem.Click += (s, e) =>
                {
                    if (_voice != null && _voice.IsListening)
                    {
                        Set.Enabled = false;
                        StopListening();
                    }
                    else
                    {
                        Set.Enabled = true;
                        StartListening();
                    }
                    SaveSettings();
                };
                menu.Items.Add(_listenMenuItem);

                _lightMenuItem = new MenuItem
                {
                    Header = _lightsOff ? "立即开灯".Translate() : "立即关灯".Translate(),
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center
                };
                _lightMenuItem.Click += (s, e) => ToggleLightsManually();
                menu.Items.Add(_lightMenuItem);

                _debugMenuItem = new MenuItem
                {
                    Header = Set.ShowRecognitionDebug ? "识别调试：开".Translate() : "识别调试：关".Translate(),
                    HorizontalContentAlignment = System.Windows.HorizontalAlignment.Center
                };
                _debugMenuItem.Click += (s, e) =>
                {
                    Set.ShowRecognitionDebug = !Set.ShowRecognitionDebug;
                    _debugEnabled = Set.ShowRecognitionDebug;
                    if (_voice != null) _voice.DebugOutputEnabled = _debugEnabled;
                    SaveSettings();
                    UpdateDebugMenu();
                    if (Set.ShowRecognitionDebug)
                        Notify("识别调试打开啦，听到的都会告诉你哦～", 4000);
                    else
                        Notify("识别调试关上咯～", 4000);
                };
                menu.Items.Add(_debugMenuItem);

                MW.Main.ToolBar.MenuDIY.Items.Add(menu);
            }
            catch (Exception ex)
            {
                string message = Format("{0}的小菜单摔了一跤…{1}等等，{0}再摆好嘛～", PetName, HostName) + ex.Message;
                try { MW.Main.LabelDisplayShow(message, 5000); } catch { }
            }
        }
    }
}
