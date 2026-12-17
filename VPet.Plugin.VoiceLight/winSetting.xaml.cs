using System;
using System.Globalization;
using System.Windows;
using LinePutScript.Localization.WPF;

namespace VPet.Plugin.VoiceLight
{
    public partial class winSetting : Window
    {
        private readonly VoiceLightPlugin plugin;

        public winSetting(VoiceLightPlugin p)
        {
            plugin = p;
            InitializeComponent();
            Resources = Application.Current.Resources;

            var s = plugin.Set;
            CbEnabled.IsChecked = s.Enabled;
            TbWakeWord.Text = s.WakeWord;
            TbOffBrightness.Text = s.OffBrightness.ToString("0", CultureInfo.InvariantCulture);
            TbWakeWindow.Text = s.WakeWindow.ToString("0", CultureInfo.InvariantCulture);
            TbMinConfidence.Text = s.MinConfidence.ToString("0.00", CultureInfo.InvariantCulture);
            CbHotkey.IsChecked = s.HotkeyEnabled;
            CbDebug.IsChecked = s.ShowRecognitionDebug;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            string wakeWord = string.IsNullOrWhiteSpace(TbWakeWord.Text) ? "萝莉斯" : TbWakeWord.Text.Trim();
            if (VoiceEngine.HasWakeConflict(wakeWord, out var conflict))
            {
                MessageBox.Show(this,
                    string.Format("唤醒词不能与命令词「{0}」相同、互相包含或同音，请换一个。".Translate(), conflict),
                    "语音关灯 设置".Translate(),
                    MessageBoxButton.OK,
                    MessageBoxImage.Warning);
                return;
            }

            var s = plugin.Set;
            s.Enabled = CbEnabled.IsChecked == true;
            s.WakeWord = wakeWord;
            s.OffBrightness = ParseNumber(TbOffBrightness.Text, 5, 0, 100);
            s.WakeWindow = ParseNumber(TbWakeWindow.Text, 8, 1, 30);
            s.MinConfidence = ParseNumber(TbMinConfidence.Text, 0.5, 0, 1);
            s.HotkeyEnabled = CbHotkey.IsChecked == true;
            s.ShowRecognitionDebug = CbDebug.IsChecked == true;
            plugin.ApplySettings();
            Close();
        }

        private static double ParseNumber(string text, double fallback, double min, double max)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return fallback;
            return Math.Min(max, Math.Max(min, value));
        }
    }
}
