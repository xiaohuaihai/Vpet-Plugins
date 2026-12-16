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

        // 否定词：命中后整句忽略，避免「别关灯 / 不要开灯」被当成命令执行
        private static readonly string[] Negations =
        {
            "别", "不要", "不用", "没必要", "不需要"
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

        /// <summary>调试输出：识别到或拒识的原始文本与判断过程。</summary>
        public event Action<string> RecognitionDebug;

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
                _engine.SpeechRecognitionRejected += OnSpeechRejected;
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
            try { _engine.Dispose(); } catch { }
            _engine = null;
            _wakeUntil = DateTime.MinValue;
        }

        private void OnSpeechRecognized(object sender, SpeechRecognizedEventArgs e)
        {
            try
            {
                string text = e.Result?.Text ?? string.Empty;
                float confidence = e.Result?.Confidence ?? 0f;
                bool wake = _wakeCandidates.Any(c => text.Contains(c)) || PinyinMatcher.IsSimilar(text, _wakeWord);
                VoiceCommand cmd = DetectCommand(text);
                bool inWindow = DateTime.Now < _wakeUntil;
                string action;

                if (wake)
                {
                    if (cmd != VoiceCommand.None)
                    {
                        _wakeUntil = DateTime.MinValue;
                        action = "唤醒+命令，执行";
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
                        action = "唤醒确认，开窗等待命令";
                    }
                }
                else if (cmd != VoiceCommand.None && inWindow)
                {
                    _wakeUntil = DateTime.MinValue;
                    action = "窗口内命令，执行";
                    CommandRecognized?.Invoke(cmd);
                }
                else
                {
                    action = inWindow ? "窗口内但未命中命令，忽略" : "未唤醒，忽略";
                }

                FireDebug($"听到「{text}」 置信{confidence:F2} 唤醒={(wake ? "是" : "否")} " +
                          $"命令={cmd} 窗口内={(inWindow ? "是" : "否")} → {action}");
            }
            catch (Exception ex) { FireDebug("识别回调异常：" + ex.Message); }
        }

        private void OnSpeechRejected(object sender, SpeechRecognitionRejectedEventArgs e)
        {
            string text = e.Result?.Text ?? string.Empty;
            float confidence = e.Result?.Confidence ?? 0f;
            FireDebug($"拒识「{text}」 置信{confidence:F2} → 低于阈值，未触发");
        }

        private void FireDebug(string line)
        {
            try { RecognitionDebug?.Invoke(DateTime.Now.ToString("HH:mm:ss") + " " + line); } catch { }
        }

        private static VoiceCommand DetectCommand(string text)
        {
            if (Negations.Any(n => text.Contains(n))) return VoiceCommand.None;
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
