using LinePutScript;

namespace VPet.Plugin.VoiceLight
{
    /// <summary>设置类：继承 Line，宿主负责持久化。</summary>
    public class Setting : Line
    {
        public Setting() : base("VoiceLight", "") { }

        public Setting(ILine line) : base(line) { }

        /// <summary>总开关：是否启用语音聆听。默认关闭。</summary>
        public bool Enabled
        {
            get => GetBool("Enabled");
            set => SetBool("Enabled", value);
        }

        /// <summary>唤醒词（桌宠名字）。</summary>
        public string WakeWord
        {
            get => GetString("WakeWord", "萝莉斯");
            set => SetString("WakeWord", value);
        }

        /// <summary>关灯时把亮度降到的百分比。</summary>
        public double OffBrightness
        {
            get => GetDouble("OffBrightness", 5);
            set => SetDouble("OffBrightness", value);
        }

        /// <summary>唤醒后可直接说命令的窗口秒数。</summary>
        public double WakeWindow
        {
            get => GetDouble("WakeWindow", 5);
            set => SetDouble("WakeWindow", value);
        }

        /// <summary>低于该置信度的识别结果忽略；0–1，0 表示不过滤。</summary>
        public double MinConfidence
        {
            get => GetDouble("MinConfidence", 0.5);
            set => SetDouble("MinConfidence", System.Math.Min(1, System.Math.Max(0, value)));
        }

        /// <summary>是否注册 Esc 全局恢复热键。</summary>
        public bool HotkeyEnabled
        {
            get => Contains("HotkeyEnabled") ? GetBool("HotkeyEnabled") : true;
            set => SetBool("HotkeyEnabled", value);
        }

        /// <summary>识别调试：把 SAPI 听到的文本、置信度与判断结果显示出来并写日志。</summary>
        public bool ShowRecognitionDebug
        {
            get => GetBool("ShowRecognitionDebug");
            set => SetBool("ShowRecognitionDebug", value);
        }

        /// <summary>关灯状态持久化：异常退出后重启可自动还原亮度。</summary>
        public bool LightsOff
        {
            get => Contains("LightsOff") && GetBool("LightsOff");
            set => SetBool("LightsOff", value);
        }

        /// <summary>关灯前的亮度值，异常退出后用于还原。</summary>
        public double SavedBrightnessValue
        {
            get => GetDouble("SavedBrightnessValue", -1);
            set => SetDouble("SavedBrightnessValue", value);
        }
    }
}
