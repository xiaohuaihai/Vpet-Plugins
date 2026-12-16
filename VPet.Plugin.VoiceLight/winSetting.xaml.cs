using System;
using System.Globalization;
using System.Windows;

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
            CbHotkey.IsChecked = s.HotkeyEnabled;
            CbDebug.IsChecked = s.ShowRecognitionDebug;
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var s = plugin.Set;
            s.Enabled = CbEnabled.IsChecked == true;
            s.WakeWord = string.IsNullOrWhiteSpace(TbWakeWord.Text) ? "萝莉斯" : TbWakeWord.Text.Trim();
            s.OffBrightness = ParseNumber(TbOffBrightness.Text, 5, 0, 100);
            s.WakeWindow = ParseNumber(TbWakeWindow.Text, 5, 1, 30);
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
