using LinePutScript;

namespace VPet.Plugin.DailyCare
{
    /// <summary>设置类：继承 Line，宿主负责持久化。</summary>
    public class Setting : Line
    {
        public Setting() : base("DailyCare", "") { }

        public Setting(ILine line) : base(line) { }

        /// <summary>总开关</summary>
        public bool Enabled
        {
            get => GetBool("Enabled");
            set => SetBool("Enabled", value);
        }

        /// <summary>喝水提醒开关</summary>
        public bool WaterEnabled
        {
            get => GetBool("WaterEnabled");
            set => SetBool("WaterEnabled", value);
        }

        /// <summary>喝水提醒间隔（分钟）</summary>
        public double WaterInterval
        {
            get => GetDouble("WaterInterval", 60);
            set => SetDouble("WaterInterval", value);
        }

        /// <summary>久坐提醒开关</summary>
        public bool SedentaryEnabled
        {
            get => GetBool("SedentaryEnabled");
            set => SetBool("SedentaryEnabled", value);
        }

        /// <summary>久坐提醒间隔（分钟）</summary>
        public double SedentaryInterval
        {
            get => GetDouble("SedentaryInterval", 45);
            set => SetDouble("SedentaryInterval", value);
        }

        /// <summary>下班提醒开关</summary>
        public bool OffWorkEnabled
        {
            get => GetBool("OffWorkEnabled");
            set => SetBool("OffWorkEnabled", value);
        }

        /// <summary>下班时间，格式 HH:mm</summary>
        public string OffWorkTime
        {
            get => GetString("OffWorkTime", "18:00");
            set => SetString("OffWorkTime", value);
        }

        /// <summary>提前提醒分钟数，0 表示不提前提醒</summary>
        public double OffWorkAhead
        {
            get => GetDouble("OffWorkAhead", 15);
            set => SetDouble("OffWorkAhead", value);
        }

        /// <summary>免打扰（安静时段）开关</summary>
        public bool QuietEnabled
        {
            get => GetBool("QuietEnabled");
            set => SetBool("QuietEnabled", value);
        }

        /// <summary>安静时段开始，格式 HH:mm</summary>
        public string QuietStart
        {
            get => GetString("QuietStart", "22:00");
            set => SetString("QuietStart", value);
        }

        /// <summary>安静时段结束，格式 HH:mm</summary>
        public string QuietEnd
        {
            get => GetString("QuietEnd", "08:00");
            set => SetString("QuietEnd", value);
        }

        /// <summary>下班提醒仅在中国工作日触发（周末/法定节假日不触发）</summary>
        public bool WorkdayOnly
        {
            get => GetBool("WorkdayOnly");
            set => SetBool("WorkdayOnly", value);
        }

        /// <summary>休息日关怀开关：前一晚预告 + 当天随机文案</summary>
        public bool RestCareEnabled
        {
            get => GetBool("RestCareEnabled");
            set => SetBool("RestCareEnabled", value);
        }

        /// <summary>已经发过「明天休息」预告的日期</summary>
        public string RestEveDay
        {
            get => GetString("RestEveDay", "");
            set => SetString("RestEveDay", value);
        }

        /// <summary>休息日当天已经发过关怀文案的日期</summary>
        public string RestCareDay
        {
            get => GetString("RestCareDay", "");
            set => SetString("RestCareDay", value);
        }

        /// <summary>休息日当天随机关怀时刻（yyyy-MM-dd HH:mm），跨天自动重抽</summary>
        public string RestCareAt
        {
            get => GetString("RestCareAt", "");
            set => SetString("RestCareAt", value);
        }

        /// <summary>已发过「工作日数据过期」口头提醒的年份</summary>
        public string ExpiryNoticeYear
        {
            get => GetString("ExpiryNoticeYear", "");
            set => SetString("ExpiryNoticeYear", value);
        }
    }
}
