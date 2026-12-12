using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using LinePutScript.Localization.WPF;
using VPet_Simulator.Windows.Interface;

namespace VPet.Plugin.DailyCare
{
    /// <summary>
    /// 提醒喝水小助手萝莉斯：喝水、久坐、下班提醒，带免打扰与暂停。
    /// 下班提醒可按中国法定节假日/调休判断工作日，休息日另有预告与关怀文案。
    /// 必须是 MainPlugin 的直接子类，宿主才会反射加载。
    /// </summary>
    public class DailyCarePlugin : MainPlugin
    {
        public Setting Set { get; private set; } = new Setting();
        private winSetting SetWindow;
        private DispatcherTimer timer;
        private readonly Random random = new Random();

        // {0} = 主人称呼（GameSave.HostName）；{1} = 桌宠名字（GameSave.Name），
        // 两者都在 SayTranslated 发送前替换，玩家改名后自动跟随。
        private static readonly string[] WaterLines =
        {
            "喝水时间到！喝杯水，休息一下吧～",
            "该喝水啦，别等到口渴才想起来哦～",
            "{0}，刚才只顾着聊，有没有喝口水呀？",
            "{0}，嗓子还润着呢？记得喝两口水哦～",
        };

        private static readonly string[] SedentaryLines =
        {
            "坐太久啦，站起来伸个懒腰吧～",
            "久坐提醒：起来走两步，活动一下肩颈～",
        };

        private static readonly string[] BeforeOffWorkLines =
        {
            "快下班啦，整理一下东西准备回家吧～",
        };

        private static readonly string[] OffWorkLines =
        {
            "下班时间到，今天也辛苦啦！",
        };

        /// <summary>休息日前一晚（20:00–23:00）的预告文案。</summary>
        private static readonly string[] BeforeRestLines =
        {
            "{0}，明天不用上班啦，{1}已经提前开心起来了～",
            "{0}，今晚早点睡，明天就可以和{1}慢慢玩了～",
        };

        /// <summary>休息日当天（08:00–11:00 随机时刻）的互动文案。</summary>
        private static readonly string[] RestCareLines =
        {
            "嘿嘿~{0}今天看起来好放松呀！既然今天是{0}的休息日，那我们可以一起做些有趣的事情喵~",
            "{0}{0}~你看我新学会的舞蹈动作，怎么样？可爱吗？（眨眨眼，俏皮地转了个圈）",
            "诶嘿~其实我最近还学会了抓娃娃机的小技巧呢，要不要一起去游戏厅玩玩看？（眼睛闪闪发光，期待地看着你）",
            "或者我们可以在家玩《虚拟主播模拟器》！我已经准备好新的挑战任务啦！（兴奋地搓搓手）",
            "{0}陪{1}一起玩嘛~求求你啦~（抱住你的胳膊，轻轻摇晃）",
        };

        /// <summary>内置工作日数据表过期时的提示文案。</summary>
        private static readonly string[] CalendarExpiryLines =
        {
            "工作日数据需要更新啦，去创意工坊看看新版本吧～",
        };

        public DailyCarePlugin(IMainWindow mainwin) : base(mainwin)
        {
        }

        public override string PluginName => "DailyCare";

        public override void LoadPlugin()
        {
            // 读取设置（宿主按插件名隔离存储）
            try { Set = new Setting(MW.Set[PluginName]); }
            catch { Set = new Setting(); }

            // 首次运行时默认开启总开关与两类常规提醒
            if (!Set.Contains("Enabled")) Set.Enabled = true;
            if (!Set.Contains("WaterEnabled")) Set.WaterEnabled = true;
            if (!Set.Contains("SedentaryEnabled")) Set.SedentaryEnabled = true;
            if (!Set.Contains("QuietEnabled")) Set.QuietEnabled = true;
            if (!Set.Contains("WorkdayOnly")) Set.WorkdayOnly = true;
            if (!Set.Contains("RestCareEnabled")) Set.RestCareEnabled = true;

            // 计时器绑定宿主 UI Dispatcher，Tick 内可以直接让桌宠说话
            try
            {
                timer = new DispatcherTimer(DispatcherPriority.Background, MW.Dispatcher);
                timer.Interval = TimeSpan.FromSeconds(1);
                timer.Tick += Timer_Tick;
                timer.Start();
            }
            catch { }

            SaveSettings();
        }

        /// <summary>保存设置到宿主存储。</summary>
        public void SaveSettings()
        {
            try { MW.Set[PluginName] = Set; } catch { }
        }

        /// <summary>设置变更后重置两类周期提醒的计时，避免刚保存就被旧计时触发。</summary>
        public void ApplySettings()
        {
            var now = DateTime.Now.Ticks.ToString();
            Set.SetString("LastWater", now);
            Set.SetString("LastSedentary", now);
            Set.SetString("RestCareAt", "");   // 让新的随机时刻立刻生效
            SaveSettings();
        }

        private void Timer_Tick(object sender, EventArgs e)
        {
            try
            {
                if (!Set.Enabled) return;
                var now = DateTime.Now;

                // 手动「暂停一小时」拦截全部提醒；安静时段只拦截周期性提醒。
                if (IsPaused(now)) return;

                if (!IsQuietNow(now))
                {
                    if (Set.WaterEnabled && Set.WaterInterval > 0)
                    {
                        var last = ParseTicks(Set.GetString("LastWater", ""), now);
                        if ((now - last).TotalMinutes >= Set.WaterInterval)
                        {
                            SayRandom(WaterLines);
                            Set.SetString("LastWater", now.Ticks.ToString());
                            SaveSettings();
                        }
                    }

                    if (Set.SedentaryEnabled && Set.SedentaryInterval > 0)
                    {
                        var last = ParseTicks(Set.GetString("LastSedentary", ""), now);
                        if ((now - last).TotalMinutes >= Set.SedentaryInterval)
                        {
                            SayRandom(SedentaryLines);
                            Set.SetString("LastSedentary", now.Ticks.ToString());
                            SaveSettings();
                        }
                    }
                }

                // 下班提醒不受安静时段影响（晚班用户需要在下班时收到提醒）。
                CheckOffWork(now);

                // 休息日关怀：前一晚预告 + 当天随机文案，同样绕过安静时段。
                if (Set.WorkdayOnly) CheckRestReminders(now);

                // 内置数据表过期时，元旦口头提醒一次。
                CheckCalendarExpiry(now);
            }
            catch { }
        }

        /// <summary>供设置窗口的测试按钮调用，立即演示一次喝水提醒。</summary>
        public void TestWaterReminder()
        {
            SayRandom(WaterLines);
        }

        private void CheckOffWork(DateTime now)
        {
            if (!Set.OffWorkEnabled) return;
            // 休息日不喊下班；调休上班日照常提醒。
            if (Set.WorkdayOnly && !ChinaWorkCalendar.IsWorkday(now.Date)) return;
            if (!TryParseTime(Set.OffWorkTime, out var offTime)) return;

            var dayKey = now.Date.ToString("yyyy-MM-dd");
            var target = now.Date.Add(offTime);

            var ahead = Math.Max(0, Set.OffWorkAhead);
            if (ahead > 0 && Set.GetString("OffWorkAheadDay", "") != dayKey)
            {
                var aheadTarget = target.AddMinutes(-ahead);
                if (now >= aheadTarget && now < aheadTarget.AddMinutes(2))
                {
                    SayRandom(BeforeOffWorkLines);
                    Set.SetString("OffWorkAheadDay", dayKey);
                    SaveSettings();
                }
            }

            if (Set.GetString("OffWorkDay", "") != dayKey &&
                now >= target && now < target.AddMinutes(5))
            {
                SayRandom(OffWorkLines);
                Set.SetString("OffWorkDay", dayKey);
                SaveSettings();
            }
        }

        /// <summary>
        /// 休息日的两条关怀：
        /// ① 前一晚预告——今天上班、明天休息，且软件正好在 20:00–23:00 开着才发，错过不补；
        /// ② 当天互动——休息日 08:00–11:00 随机抽一个时刻，过点启动则立即补发一次。
        /// 两条都按日期去重，且不受安静时段影响。
        /// </summary>
        private void CheckRestReminders(DateTime now)
        {
            if (!Set.RestCareEnabled) return;

            var todayKey = now.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

            // ① 前一晚预告
            if (Set.GetString("RestEveDay", "") != todayKey
                && ChinaWorkCalendar.IsWorkday(now.Date)
                && !ChinaWorkCalendar.IsWorkday(now.Date.AddDays(1))
                && now.Hour >= 20 && now.Hour < 23)
            {
                SayRandom(BeforeRestLines);
                Set.SetString("RestEveDay", todayKey);
                SaveSettings();
            }

            // ② 当天随机关怀
            if (ChinaWorkCalendar.IsWorkday(now.Date) ||
                Set.GetString("RestCareDay", "") == todayKey) return;

            var atText = Set.GetString("RestCareAt", "");
            DateTime at;
            if (!DateTime.TryParse(atText, CultureInfo.InvariantCulture, DateTimeStyles.None, out at)
                || at.Date != now.Date)
            {
                at = now.Date.AddMinutes(8 * 60 + random.Next(0, 180)); // 08:00–10:59
                Set.SetString("RestCareAt", at.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
                SaveSettings();
            }

            if (now >= at)
            {
                SayRandom(RestCareLines);
                Set.SetString("RestCareDay", todayKey);
                SaveSettings();
            }
        }

        /// <summary>内置数据表过期时，元旦口头提醒一次；ExpiryNoticeYear 保证同年内不重复。</summary>
        private void CheckCalendarExpiry(DateTime now)
        {
            if (ChinaWorkCalendar.HasData(now.Year)) return;
            if (now.Month != 1 || now.Day != 1) return;

            var yearKey = now.Year.ToString(CultureInfo.InvariantCulture);
            if (Set.GetString("ExpiryNoticeYear", "") == yearKey) return;

            SayRandom(CalendarExpiryLines);
            Set.SetString("ExpiryNoticeYear", yearKey);
            SaveSettings();
        }

        /// <summary>
        /// 从文案数组随机取一条并让桌宠说出。
        /// {0} = 主人称呼（GameSave.HostName），{1} = 桌宠名字（GameSave.Name）。
        /// </summary>
        private void SayRandom(string[] lines)
        {
            try
            {
                SayTranslated(lines[random.Next(lines.Length)]);
            }
            catch { }
        }

        /// <summary>
        /// 翻译文案并替换占位符。译文漏写占位符时回退中文原文，避免称呼丢失。
        /// </summary>
        private void SayTranslated(string raw)
        {
            try
            {
                var text = raw.Translate();
                if (raw.Contains("{0}") && !text.Contains("{0}")) text = raw;
                if (raw.Contains("{1}") && !text.Contains("{1}")) text = raw;
                if (raw.Contains("{0}") || raw.Contains("{1}"))
                    text = string.Format(text, GetHostName(), GetPetName());
                MW.Main.SayRnd(text, true);
            }
            catch { }
        }

        /// <summary>读取桌宠存档里的主人称呼；读取失败或未设定时返回「主人」。</summary>
        private string GetHostName()
        {
            try
            {
                var name = MW.GameSavesData?.GameSave?.HostName;
                return string.IsNullOrWhiteSpace(name) ? "主人".Translate() : name;
            }
            catch
            {
                return "主人".Translate();
            }
        }

        /// <summary>读取桌宠当前名字；读取失败或未设定时返回「萝莉斯」。</summary>
        private string GetPetName()
        {
            try
            {
                var name = MW.GameSavesData?.GameSave?.Name;
                return string.IsNullOrWhiteSpace(name) ? "萝莉斯".Translate() : name;
            }
            catch
            {
                return "萝莉斯".Translate();
            }
        }

        private bool IsPaused(DateTime now)
        {
            if (!long.TryParse(Set.GetString("PauseUntil", ""), out var ticks)) return false;
            return now.Ticks < ticks;
        }

        private bool IsQuietNow(DateTime now)
        {
            if (!Set.QuietEnabled) return false;
            if (!TryParseTime(Set.QuietStart, out var start) ||
                !TryParseTime(Set.QuietEnd, out var end)) return false;
            if (start == end) return false;

            var time = now.TimeOfDay;
            return start < end
                ? time >= start && time < end
                : time >= start || time < end; // 跨午夜
        }

        private static DateTime ParseTicks(string value, DateTime fallback)
        {
            return long.TryParse(value, out var ticks) && ticks > 0
                ? new DateTime(ticks)
                : fallback;
        }

        private static bool TryParseTime(string value, out TimeSpan time)
        {
            var formats = new[] { "h\\:mm", "hh\\:mm", "H\\:mm", "HH\\:mm" };
            return TimeSpan.TryParseExact(value, formats,
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.TimeSpanStyles.None, out time);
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
                SetWindow.Close();
                SetWindow = new winSetting(this);
                SetWindow.Closed += (s, e) => { SetWindow = null; };
                SetWindow.Show();
            }
        }

        public override void LoadDIY()
        {
            try
            {
                var menu = new MenuItem()
                {
                    Header = "提醒喝水小助手萝莉斯".Translate(),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };

                var menuSetting = new MenuItem()
                {
                    Header = "设置".Translate(),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };
                menuSetting.Click += (s, e) => { Setting(); };
                menu.Items.Add(menuSetting);

                var menuToggle = new MenuItem()
                {
                    Header = Set.Enabled ? "关闭".Translate() : "启用".Translate(),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };
                menuToggle.Click += (s, e) =>
                {
                    Set.Enabled = !Set.Enabled;
                    menuToggle.Header = Set.Enabled ? "关闭".Translate() : "启用".Translate();
                    SaveSettings();
                    MW.Main.SayRnd(Set.Enabled
                        ? "提醒喝水小助手萝莉斯已启用！".Translate()
                        : "提醒喝水小助手萝莉斯已关闭。".Translate(), true);
                };
                menu.Items.Add(menuToggle);

                var menuPause = new MenuItem()
                {
                    Header = PauseHeader(),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };
                menuPause.Click += (s, e) =>
                {
                    if (IsPaused(DateTime.Now))
                    {
                        Set.SetString("PauseUntil", "");
                        MW.Main.SayRnd("已恢复提醒。".Translate(), true);
                    }
                    else
                    {
                        Set.SetString("PauseUntil", DateTime.Now.AddHours(1).Ticks.ToString());
                        MW.Main.SayRnd("已暂停一小时，需要时点「恢复提醒」继续。".Translate(), true);
                    }
                    menuPause.Header = PauseHeader();
                    SaveSettings();
                };
                menu.Items.Add(menuPause);

                MW.Main.ToolBar.MenuDIY.Items.Add(menu);
            }
            catch (Exception ex)
            {
                try
                {
                    MW.Main.LabelDisplayShow("提醒喝水小助手萝莉斯菜单加载失败：".Translate() + ex.Message, 5000);
                }
                catch { }
            }
        }

        private string PauseHeader()
        {
            return IsPaused(DateTime.Now) ? "恢复提醒".Translate() : "暂停一小时".Translate();
        }
    }
}
