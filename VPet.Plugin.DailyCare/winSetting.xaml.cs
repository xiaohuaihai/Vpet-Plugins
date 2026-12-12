using System;
using System.Globalization;
using System.Windows;
using LinePutScript.Localization.WPF;

namespace VPet.Plugin.DailyCare
{
    public partial class winSetting : Window
    {
        private readonly DailyCarePlugin plugin;

        public winSetting(DailyCarePlugin p)
        {
            plugin = p;
            InitializeComponent();
            Resources = Application.Current.Resources;   // 继承宿主全局主题

            var s = plugin.Set;
            CbEnabled.IsChecked = s.Enabled;
            CbWater.IsChecked = s.WaterEnabled;
            TbWaterInterval.Text = s.WaterInterval.ToString("0");
            CbSedentary.IsChecked = s.SedentaryEnabled;
            TbSedentaryInterval.Text = s.SedentaryInterval.ToString("0");
            CbOffWork.IsChecked = s.OffWorkEnabled;
            TbOffWorkTime.Text = s.OffWorkTime;
            TbOffWorkAhead.Text = s.OffWorkAhead.ToString("0");
            CbWorkdayOnly.IsChecked = s.WorkdayOnly;
            CbRestCare.IsChecked = s.RestCareEnabled;
            TbCalendarStatus.Text = ChinaWorkCalendar.HasData(DateTime.Now.Year)
                ? string.Format("内置工作日数据：{0}–{1}".Translate(),
                    ChinaWorkCalendar.MinYear, ChinaWorkCalendar.MaxYear)
                : "内置工作日数据已过期，请检查 MOD 更新".Translate();
            CbQuiet.IsChecked = s.QuietEnabled;
            TbQuietStart.Text = s.QuietStart;
            TbQuietEnd.Text = s.QuietEnd;
        }

        private void BtnTest_Click(object sender, RoutedEventArgs e)
        {
            plugin.TestWaterReminder();
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            var s = plugin.Set;
            s.Enabled = CbEnabled.IsChecked == true;
            s.WaterEnabled = CbWater.IsChecked == true;
            s.WaterInterval = ParseNumber(TbWaterInterval.Text, 60, 1, 1440);
            s.SedentaryEnabled = CbSedentary.IsChecked == true;
            s.SedentaryInterval = ParseNumber(TbSedentaryInterval.Text, 45, 1, 1440);
            s.OffWorkEnabled = CbOffWork.IsChecked == true;
            s.OffWorkTime = ParseTime(TbOffWorkTime.Text, "18:00");
            s.OffWorkAhead = ParseNumber(TbOffWorkAhead.Text, 15, 0, 240);
            s.WorkdayOnly = CbWorkdayOnly.IsChecked == true;
            s.RestCareEnabled = CbRestCare.IsChecked == true;
            s.QuietEnabled = CbQuiet.IsChecked == true;
            s.QuietStart = ParseTime(TbQuietStart.Text, "22:00");
            s.QuietEnd = ParseTime(TbQuietEnd.Text, "08:00");

            plugin.ApplySettings();
            Close();
        }

        private static double ParseNumber(string text, double fallback, double min, double max)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
                return fallback;
            return Math.Min(max, Math.Max(min, value));
        }

        private static string ParseTime(string text, string fallback)
        {
            var formats = new[] { "h\\:mm", "hh\\:mm", "H\\:mm", "HH\\:mm" };
            if (TimeSpan.TryParseExact(text, formats, CultureInfo.InvariantCulture,
                    TimeSpanStyles.None, out var value))
                return value.ToString("hh\\:mm");
            return fallback;
        }
    }
}
