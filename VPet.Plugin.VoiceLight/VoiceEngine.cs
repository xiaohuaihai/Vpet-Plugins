using System;
using System.Collections.Generic;
using System.Linq;
using System.Speech.Recognition;

namespace VPet.Plugin.VoiceLight
{
    internal enum VoiceCommand
    {
        None,
        LightOff,
        LightOn
    }

    /// <summary>
    /// SAPI 固定词条识别 + 唤醒门控。识别回调在后台线程，调用方必须自行切回 UI 线程。
    /// </summary>
    internal sealed class VoiceEngine : IDisposable
    {
        private static readonly string[] OffAliases =
        {
            "关灯", "熄灯", "把灯关了", "关灯啦", "睡觉吧", "暗一点"
        };

        private static readonly string[] OnAliases =
        {
            "开灯", "亮起来", "把灯打开", "开灯啦", "亮一点"
        };

        // 否定句需显式进入封闭语法，否则 SAPI 会把「别关灯」声学映射成「关灯」，C# 永远看不到否定词
        private static readonly string[] NegationAliases =
        {
            "别关灯", "不要关灯", "不用关灯", "先别关灯", "没必要关灯", "不需要关灯",
            "别开灯", "不要开灯", "不用开灯", "先别开灯", "没必要开灯", "不需要开灯"
        };

        // 否定词：命中后整句忽略，避免「别关灯 / 不要开灯」被当成命令执行
        private static readonly string[] Negations =
        {
            "别", "不要", "不用", "没必要", "不需要"
        };

        // 所有进入命令语法的短语（含否定句），用于唤醒词冲突校验
        internal static readonly string[] CommandGrammarPhrases =
            OffAliases.Concat(OnAliases).Concat(NegationAliases).ToArray();

        private SpeechRecognitionEngine _engine;
        private string _wakeWord = string.Empty;
        private List<string> _wakeCandidates = new List<string>();
        private double _wakeWindow = 5;
        private double _minConfidence = 0.5;
        private DateTime _wakeUntil = DateTime.MinValue;
        private DateTime _lastWakeAck = DateTime.MinValue;
        private DateTime _lastAudioDebug = DateTime.MinValue;
        private string _lastHypothesis = string.Empty;
        private DateTime _lastHypothesisAt = DateTime.MinValue;
        private volatile bool _debugEnabled;
        private bool _disposed;

        public bool IsListening => _engine != null;

        /// <summary>调试开启时才会格式化并发送调试事件，关闭时高频事件直接返回。</summary>
        public bool DebugOutputEnabled
        {
            get => _debugEnabled;
            set => _debugEnabled = value;
        }

        public event Action<VoiceCommand> CommandRecognized;
        public event Action WakeAcknowledged;

        /// <summary>调试输出：识别到或拒识的原始文本与判断过程。</summary>
        public event Action<string> RecognitionDebug;

        /// <summary>启动识别。失败时返回中文错误说明，不抛异常。</summary>
        public bool TryStart(string wakeWord, double wakeWindowSeconds, double minConfidence, out string error)
        {
            error = string.Empty;
            if (_engine != null) return true;

            try
            {
                var installed = SpeechRecognitionEngine.InstalledRecognizers();
                var recognizer =
                    installed.FirstOrDefault(r => r.Culture?.Name.Equals("zh-CN", StringComparison.OrdinalIgnoreCase) == true)
                    ?? installed.FirstOrDefault(r => r.Culture != null &&
                        r.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
                if (recognizer == null)
                {
                    error = "未找到中文语音识别器，请在 Windows 安装中文语言包与语音识别后重试。";
                    return false;
                }

                _wakeWord = string.IsNullOrWhiteSpace(wakeWord) ? "萝莉斯" : wakeWord.Trim();
                _wakeWindow = wakeWindowSeconds <= 0 ? 5 : wakeWindowSeconds;
                _minConfidence = Math.Min(1, Math.Max(0, minConfidence));
                _wakeCandidates = PinyinMatcher.BuildWakeCandidates(_wakeWord);
                _wakeUntil = DateTime.MinValue;
                _lastWakeAck = DateTime.MinValue;
                _lastAudioDebug = DateTime.MinValue;
                _lastHypothesis = string.Empty;
                _lastHypothesisAt = DateTime.MinValue;

                _engine = new SpeechRecognitionEngine(recognizer);
                try { _engine.MaxAlternates = 5; } catch { }

                var wakeBuilder = new GrammarBuilder(new Choices(_wakeCandidates.ToArray()))
                {
                    Culture = recognizer.Culture
                };
                var cmdBuilder = new GrammarBuilder(new Choices(CommandGrammarPhrases))
                {
                    Culture = recognizer.Culture
                };
                _engine.LoadGrammar(new Grammar(wakeBuilder));
                _engine.LoadGrammar(new Grammar(cmdBuilder));

                _engine.SpeechRecognized += OnSpeechRecognized;
                _engine.SpeechRecognitionRejected += OnSpeechRejected;
                _engine.SpeechDetected += OnSpeechDetected;
                _engine.SpeechHypothesized += OnSpeechHypothesized;
                _engine.AudioLevelUpdated += OnAudioLevelUpdated;
                _engine.SetInputToDefaultAudioDevice();
                _engine.RecognizeAsync(RecognizeMode.Multiple);
                return true;
            }
            catch (Exception ex)
            {
                Stop();
                error = ex.Message;
                return false;
            }
        }

        public void Stop()
        {
            if (_engine == null) return;
            try { _engine.RecognizeAsyncCancel(); } catch { }
            try { _engine.SpeechRecognized -= OnSpeechRecognized; } catch { }
            try { _engine.SpeechRecognitionRejected -= OnSpeechRejected; } catch { }
            try { _engine.SpeechDetected -= OnSpeechDetected; } catch { }
            try { _engine.SpeechHypothesized -= OnSpeechHypothesized; } catch { }
            try { _engine.AudioLevelUpdated -= OnAudioLevelUpdated; } catch { }
            try { _engine.Dispose(); } catch { }
            _engine = null;
            _wakeUntil = DateTime.MinValue;
        }

        /// <summary>唤醒词不能与任何命令短语相同、互相包含或同音（含否定句）。</summary>
        internal static bool HasWakeConflict(string wakeWord, out string conflict)
        {
            conflict = null;
            if (string.IsNullOrWhiteSpace(wakeWord)) return false;
            wakeWord = wakeWord.Trim();
            string pyWake = PinyinMatcher.ToPinyin(wakeWord);
            foreach (string alias in CommandGrammarPhrases)
            {
                if (alias.Contains(wakeWord) || wakeWord.Contains(alias)
                    || (pyWake.Length > 0 &&
                        string.Equals(PinyinMatcher.ToPinyin(alias), pyWake, StringComparison.OrdinalIgnoreCase)))
                {
                    conflict = alias;
                    return true;
                }
            }
            return false;
        }

        private void OnSpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            try
            {
                string text = e.Result?.Text ?? string.Empty;
                float confidence = e.Result?.Confidence ?? 0f;
                string alternates = _debugEnabled ? FormatAlternates(e.Result) : string.Empty;

                if (confidence < _minConfidence)
                {
                    FireDebug($"听到「{text}」 置信{confidence:F2} < 门槛{_minConfidence:F2}{alternates} → 忽略");
                    return;
                }

                VoiceCommand cmd = DetectCommand(text);
                bool wake = _wakeCandidates.Contains(text)
                            || (cmd == VoiceCommand.None && PinyinMatcher.IsSimilar(text, _wakeWord));
                bool inWindow = DateTime.Now < _wakeUntil;
                string action;

                if (cmd != VoiceCommand.None)
                {
                    if (inWindow)
                    {
                        _wakeUntil = DateTime.MinValue;
                        CommandRecognized?.Invoke(cmd);
                        action = "窗口内命令，执行";
                    }
                    else
                    {
                        action = "命令但窗口外，忽略";
                    }
                }
                else if (wake)
                {
                    var now = DateTime.Now;
                    _wakeUntil = now.AddSeconds(_wakeWindow);
                    // 唤醒确认加 2 秒冷却，避免连续识别到唤醒词时桌宠刷屏
                    if ((now - _lastWakeAck).TotalSeconds >= 2)
                    {
                        _lastWakeAck = now;
                        WakeAcknowledged?.Invoke();
                    }
                    action = "唤醒确认，开窗等待命令";
                }
                else
                {
                    action = inWindow ? "窗口内但未命中命令，忽略" : "未唤醒，忽略";
                }

                FireDebug($"听到「{text}」 置信{confidence:F2}{alternates} 唤醒={(wake ? "是" : "否")} " +
                          $"命令={cmd} 窗口内={(inWindow ? "是" : "否")} → {action}");
            }
            catch (Exception ex) { FireDebug("识别回调异常：" + ex.Message); }
        }

        private void OnSpeechRejected(object sender, SpeechRecognitionRejectedEventArgs e)
        {
            if (!_debugEnabled) return;
            string text = e.Result?.Text ?? string.Empty;
            float confidence = e.Result?.Confidence ?? 0f;
            string alternates = FormatAlternates(e.Result);
            FireDebug($"拒识「{text}」 置信{confidence:F2}{alternates} → 低于阈值，未触发");
        }

        private void OnSpeechDetected(object sender, SpeechDetectedEventArgs e)
        {
            if (!_debugEnabled) return;
            FireDebug($"检测到语音 @ {e.AudioPosition:hh\\:mm\\:ss\\.fff}");
        }

        private void OnAudioLevelUpdated(object sender, AudioLevelUpdatedEventArgs e)
        {
            if (!_debugEnabled) return;
            var now = DateTime.Now;
            if ((now - _lastAudioDebug).TotalMilliseconds < 1000) return;
            _lastAudioDebug = now;
            FireDebug($"音量 {e.AudioLevel}%");
        }

        private void OnSpeechHypothesized(object sender, SpeechHypothesizedEventArgs e)
        {
            if (!_debugEnabled) return;
            try
            {
                string text = e.Result?.Text ?? string.Empty;
                if (string.IsNullOrEmpty(text)) return;
                var now = DateTime.Now;
                if (text == _lastHypothesis && (now - _lastHypothesisAt).TotalMilliseconds < 1200) return;
                if ((now - _lastHypothesisAt).TotalMilliseconds < 400) return;
                _lastHypothesis = text;
                _lastHypothesisAt = now;
                float confidence = e.Result?.Confidence ?? 0f;
                FireDebug($"假设「{text}」 置信{confidence:F2}");
            }
            catch { }
        }

        private static string FormatAlternates(RecognitionResult result)
        {
            try
            {
                if (result?.Alternates == null || result.Alternates.Count <= 1) return string.Empty;
                var parts = result.Alternates
                    .Take(4)
                    .Select(p => p.Text + "(" + p.Confidence.ToString("F2") + ")");
                return " 候选=[" + string.Join("/", parts) + "]";
            }
            catch { return string.Empty; }
        }

        private void FireDebug(string line)
        {
            if (!_debugEnabled) return;
            try { RecognitionDebug?.Invoke(DateTime.Now.ToString("HH:mm:ss") + " " + line); } catch { }
        }

        private static VoiceCommand DetectCommand(string text)
        {
            if (NegationAliases.Any(a => text.Contains(a)) || Negations.Any(n => text.Contains(n)))
                return VoiceCommand.None;
            if (OffAliases.Any(a => text.Contains(a))) return VoiceCommand.LightOff;
            if (OnAliases.Any(a => text.Contains(a))) return VoiceCommand.LightOn;
            return VoiceCommand.None;
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
        }
    }
}