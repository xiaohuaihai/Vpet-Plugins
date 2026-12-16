using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TinyPinyin;

namespace VPet.Plugin.VoiceLight
{
    /// <summary>
    /// 拼音工具：把唤醒词转成少量谐音候选，并用拼音相似度做兜底匹配。
    /// 候选数量刻意控制，避免近音词太多反而让 SAPI 在相似发音间摇摆。
    /// </summary>
    internal static class PinyinMatcher
    {
        private const int MaxCandidates = 16;
        private const int AlternativesPerChar = 3;
        private const int PoolSizePerPinyin = 8;

        // 常用字表：同音字候选优先从这里取，避免生成「伌/佁」这类几乎用不到的字。
        private const string CommonChars =
            "的一是在不了有和人这中大为上个国我以要他时来用们生到作地于出就分对成会可主发年动同工也能下过子说产种面而方后多定行学法所民得经十三之进着等部度家电力里如水化高自二理起小物现实加量都两体制机当使点从业本去把性好应开它合还因由其些然前外天政四日那社义事平形相全表间样与关各重新线内数正心反你明看原又么利比或但质气第向道命此变条只没结解问意建月公无系军很情者最立代想已通并提直题程展五果料象员革位入常文总次品式活设及管特件长求老头基资边流路级少图山统接知较将组见计别她手角期根论运农指几九区强放决西被干做必战先回则任取据处队南给色光门即保治北造百规热领七海口东导器压志世金增争济阶油思术极交受联什认六共权收证改清己美再采转更单风切打白教速花带安场身车例真务具万每目至达走积示议声报斗完类八离华名确才科张信马节话米整空元况今集温传土许步群广石记需段研界拉林律叫且究观越织装影算低持音众书布复容儿须际商非验连断深难近矿千周委素技备半办青省列习响约支般史感劳便团往酸历市克何除消构府称太准精值号率族维划选标写存候毛亲快效斯院查江型眼王按格养易置派层片始却专状育厂京识适属圆包火住调满县局照参红细引听该铁价严首底液官德随病苏失尔死讲配女黄推显谈罪神艺席含企望密批营项防举球英氧势告李台落木帮轮破亚师围注远字材排供河态封另施减树溶怎止案言士均武固叶鱼波视仅费紧爱左章早朝害续轻服试食充兵源判护司足某练差致板田降黑犯负击范继兴似余坚曲输修故城夫够送笔船占右财吃富春职觉汉画功巴跟虽杂飞检吸助升阳互初创抗考投坏策古径换未跑留钢曾端责站简述钱副尽帝射草冲承独令限阿宣环双请超微让控州良轴找否纪益依优顶础载倒房突坐粉敌略客袁冷胜绝析块剂测丝协重诉念陈仍罗盐友洋错苦夜刑移频逐靠混母短皮终聚汽村云哪既距卫停烈央察烧行迅境若印洲刻括激孔搞甚室待核校散侵吧甲游久菜味旧模湖货损预阻毫普稳乙妈植息扩银语挥酒守拿序纸医缺雨吗针刘啊急唱误训愿审附获茶鲜粮斤孩脱硫肥善龙演父渐血欢械掌歌沙著攻谓盾讨晚粒乱燃矛乎杀药宁鲁贵钟煤读班伯香介迫句丰培握兰担弦蛋沉假穿执答乐谁顺烟缩征脸喜松脚困异免背星福买染井概慢怕磁倍祖皇促静补评翻肉践尼衣宽扬棉希伤操垂秋宜套笔督振架亮末宪庆编牛触映雷销诗座居抓裂胞呼娘景威绿晶厚盟衡鸡孙延危胶还屋乡临陆顾掉呀灯岁措束耐剧玉赵跳哥季课凯胡额款绍卷齐伟蒸殖永宗苗川炉岩弱零杨奏沿露杆探滑镇饭浓航怀赶库夺伊灵税途灭赛归召鼓播盘裁险康唯录菌纯借糖盖横符私努堂域枪润幅哈竟熟虫泽脑壤碳欧遍侧寨敢彻虑斜薄庭纳弹饲伸折麦湿暗荷瓦塞床筑恶户访塔奇透梁刀旋迹卡氯遇份毒泥退洗摆灰彩卖耗夏择忙铜献硬予繁圈雪函亦抽篇阵阴丁尺追堆雄迎泛爸楼避谋吨野猪旗累偏典馆索秦脂潮爷豆忽托惊塑遗愈朱替纤粗倾尚";

        private static readonly Dictionary<string, List<char>> ReverseMap = BuildReverseMap();

        private static Dictionary<string, List<char>> BuildReverseMap()
        {
            var map = new Dictionary<string, List<char>>(StringComparer.OrdinalIgnoreCase);

            void Add(char ch)
            {
                if (ch < 0x4E00 || ch > 0x9FA5) return;
                string py = PinyinHelper.GetPinyin(ch.ToString(), "");
                if (string.IsNullOrEmpty(py)) return;
                if (!map.TryGetValue(py, out var list))
                {
                    list = new List<char>(PoolSizePerPinyin);
                    map[py] = list;
                }
                if (list.Count < PoolSizePerPinyin && !list.Contains(ch)) list.Add(ch);
            }

            // 只从常用字表建池：CommonChars 个别韵母覆盖不全时宁可少给候选，也不拿生僻字凑数
            foreach (char ch in CommonChars) Add(ch);
            return map;
        }

        /// <summary>把任意文本转成小写无空格拼音（非汉字原样保留）。</summary>
        public static string ToPinyin(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            string raw = PinyinHelper.GetPinyin(text, "") ?? string.Empty;
            var sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }

        /// <summary>
        /// 生成唤醒词候选：原名 + 逐字替换一个同音字，最多 16 条。
        /// </summary>
        public static List<string> BuildWakeCandidates(string wakeWord)
        {
            var result = new List<string>();
            if (string.IsNullOrWhiteSpace(wakeWord)) return result;

            wakeWord = wakeWord.Trim();
            result.Add(wakeWord);

            char[] chars = wakeWord.ToCharArray();
            for (int i = 0; i < chars.Length && result.Count < MaxCandidates; i++)
            {
                char current = chars[i];
                if (current < 0x4E00 || current > 0x9FA5) continue;   // 非汉字不做同音替换
                string py = PinyinHelper.GetPinyin(current.ToString(), "");
                if (string.IsNullOrEmpty(py) || !ReverseMap.TryGetValue(py, out var list)) continue;

                int added = 0;
                var ordered = list
                    .Where(c => c != current)
                    .OrderBy(c => { int idx = CommonChars.IndexOf(c); return idx >= 0 ? idx : int.MaxValue; })
                    .ThenBy(c => c);

                foreach (char alt in ordered)
                {
                    var copy = (char[])chars.Clone();
                    copy[i] = alt;
                    string candidate = new string(copy);
                    if (!result.Contains(candidate))
                    {
                        result.Add(candidate);
                        added++;
                    }
                    if (added >= AlternativesPerChar || result.Count >= MaxCandidates) break;
                }
            }
            return result;
        }

        /// <summary>拼音相似度兜底：完全一致或编辑距离不超过 1（长词放宽到 2）算命中。</summary>
        public static bool IsSimilar(string recognized, string wakeWord)
        {
            string a = ToPinyin(recognized);
            string b = ToPinyin(wakeWord);
            if (a.Length == 0 || b.Length == 0) return false;
            if (a == b) return true;
            int distance = Levenshtein(a, b);
            return distance <= 1 || (b.Length >= 6 && distance <= 2);
        }

        private static int Levenshtein(string a, string b)
        {
            int n = a.Length, m = b.Length;
            var dp = new int[n + 1, m + 1];
            for (int i = 0; i <= n; i++) dp[i, 0] = i;
            for (int j = 0; j <= m; j++) dp[0, j] = j;
            for (int i = 1; i <= n; i++)
            {
                for (int j = 1; j <= m; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    dp[i, j] = Math.Min(Math.Min(dp[i - 1, j] + 1, dp[i, j - 1] + 1), dp[i - 1, j - 1] + cost);
                }
            }
            return dp[n, m];
        }
    }
}
