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

        private SpeechRecognitionEngine _engine;
        private string _wakeWord = string.Empty;
        private List<string> _wakeCandidates = new List<string>();
        private double _wakeWindow = 5;
        private DateTime _wakeUntil = DateTime.MinValue;
        private DateTime _lastWakeAck = DateTime.MinValue;
        private bool _disposed;

        public bool IsListening => _engine != null;

        public event Action<VoiceCommand> CommandRecognized;
        public event Action WakeAcknowledged;

        /// <summary>启动识别。失败时返回中文错误说明，不抛异常。</summary>
        public bool TryStart(string wakeWord, double wakeWindowSeconds, out string error)
        {
            error = string.Empty;
            if (_engine != null) return true;

            try
            {
                var recognizer = SpeechRecognitionEngine.InstalledRecognizers()
                    .FirstOrDefault(r => r.Culture != null &&
                        r.Culture.Name.StartsWith("zh", StringComparison.OrdinalIgnoreCase));
                if (recognizer == null)
                {
                    error = "未找到中文语音识别器，请在 Windows 安装中文语言包与语音识别后重试。";
                    return false;
                }

                _wakeWord = string.IsNullOrWhiteSpace(wakeWord) ? "萝莉斯" : wakeWord.Trim();
                _wakeWindow = wakeWindowSeconds <= 0 ? 5 : wakeWindowSeconds;
                _wakeCandidates = PinyinMatcher.BuildWakeCandidates(_wakeWord);
                _wakeUntil = DateTime.MinValue;
                _lastWakeAck = DateTime.MinValue;

                _engine = new SpeechRecognitionEngine(recognizer);
                _engine.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(_wakeCandidates.ToArray()))));
                _engine.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(OffAliases.Concat(OnAliases).ToArray()))));
                _engine.SpeechRecognized += OnSpeechRecognized;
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
            try { _engine.Dispose(); } catch { }
            _engine = null;
            _wakeUntil = DateTime.MinValue;
        }

        private void OnSpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            try
            {
                string text = e.Result?.Text ?? string.Empty;
                bool wake = _wakeCandidates.Any(c => text.Contains(c)) || PinyinMatcher.IsSimilar(text, _wakeWord);
                VoiceCommand cmd = DetectCommand(text);

                if (wake)
                {
                    if (cmd != VoiceCommand.None)
                    {
                        _wakeUntil = DateTime.MinValue;
                        CommandRecognized?.Invoke(cmd);
                    }
                    else
                    {
                        var now = DateTime.Now;
                        _wakeUntil = now.AddSeconds(_wakeWindow);
                        // 唤醒确认加 2 秒冷却，避免连续识别到唤醒词时桌宠刷屏
                        if ((now - _lastWakeAck).TotalSeconds >= 2)
                        {
                            _lastWakeAck = now;
                            WakeAcknowledged?.Invoke();
                        }
                    }
                    return;
                }

                if (cmd != VoiceCommand.None && DateTime.Now < _wakeUntil)
                {
                    _wakeUntil = DateTime.MinValue;
                    CommandRecognized?.Invoke(cmd);
                }
            }
            catch { }
        }

        private static VoiceCommand DetectCommand(string text)
        {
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
