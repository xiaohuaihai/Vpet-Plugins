using System;
using System.Collections.Generic;
using System.Globalization;

namespace VPet.Plugin.DailyCare
{
    /// <summary>
    /// 中国法定节假日与调休工作日判定。
    /// 数据直接抄自国务院办公厅《关于XXXX年部分节假日安排的通知》，完全离线、不推算。
    /// 每年 11 月新通知发布后，只需更新 Holidays / MakeUpWorkdays 两组日期和年份常量。
    /// </summary>
    internal static class ChinaWorkCalendar
    {
        /// <summary>内置数据的起始年份。</summary>
        public const int MinYear = 2026;

        /// <summary>内置数据的截止年份。</summary>
        public const int MaxYear = 2027;

        /// <summary>放假日：即使落在周一至周五也算休息。</summary>
        private static readonly HashSet<string> Holidays = new HashSet<string>(StringComparer.Ordinal)
        {
            // 2026 年（国办发明电〔2025〕7 号）
            "2026-01-01", "2026-01-02", "2026-01-03",                                 // 元旦
            "2026-02-15", "2026-02-16", "2026-02-17", "2026-02-18", "2026-02-19",     // 春节
            "2026-02-20", "2026-02-21", "2026-02-22", "2026-02-23",
            "2026-04-04", "2026-04-05", "2026-04-06",                                 // 清明节
            "2026-05-01", "2026-05-02", "2026-05-03", "2026-05-04", "2026-05-05",     // 劳动节
            "2026-06-19", "2026-06-20", "2026-06-21",                                 // 端午节
            "2026-09-25", "2026-09-26", "2026-09-27",                                 // 中秋节
            "2026-10-01", "2026-10-02", "2026-10-03", "2026-10-04",                   // 国庆节
            "2026-10-05", "2026-10-06", "2026-10-07",

            // 2027 年（国办发明电〔2026〕10 号）
            "2027-01-01", "2027-01-02", "2027-01-03",                                 // 元旦
            "2027-02-05", "2027-02-06", "2027-02-07", "2027-02-08", "2027-02-09",     // 春节
            "2027-02-10", "2027-02-11", "2027-02-12", "2027-02-13",
            "2027-04-03", "2027-04-04", "2027-04-05",                                 // 清明节
            "2027-05-01", "2027-05-02", "2027-05-03", "2027-05-04", "2027-05-05",     // 劳动节
            "2027-06-09",                                                             // 端午节
            "2027-09-15",                                                             // 中秋节
            "2027-10-01", "2027-10-02", "2027-10-03", "2027-10-04",                   // 国庆节
            "2027-10-05", "2027-10-06", "2027-10-07",
        };

        /// <summary>调休上班日：即使落在周六、周日也算工作日。优先级高于放假日。</summary>
        private static readonly HashSet<string> MakeUpWorkdays = new HashSet<string>(StringComparer.Ordinal)
        {
            // 2026 年
            "2026-01-04", "2026-02-14", "2026-02-28", "2026-05-09", "2026-09-20", "2026-10-10",

            // 2027 年
            "2027-01-31", "2027-02-14", "2027-05-08", "2027-09-26", "2027-10-09",
        };

        /// <summary>该年份是否在内置数据范围内。</summary>
        public static bool HasData(int year)
        {
            return year >= MinYear && year <= MaxYear;
        }

        /// <summary>
        /// 判定某天是否为工作日：
        /// 调休上班日 → 是；放假日 → 否；其余按周一至周五。
        /// 表外年份走同一条兜底规则，不会把周末误判成工作日。
        /// </summary>
        public static bool IsWorkday(DateTime date)
        {
            var key = date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (MakeUpWorkdays.Contains(key)) return true;
            if (Holidays.Contains(key)) return false;
            return date.DayOfWeek != DayOfWeek.Saturday && date.DayOfWeek != DayOfWeek.Sunday;
        }
    }
}
