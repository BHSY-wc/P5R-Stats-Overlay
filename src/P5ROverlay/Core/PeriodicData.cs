// 由 _tut/gen_periodic.py 生成，请勿手改（改脚本后重跑）
// 来源：https://wiki.biligame.com/persona/P5R/周期事件一览
using System;
using System.Collections.Generic;

namespace P5ROverlay
{
    /// <summary>
    /// 日历页下方的「周期性事件」：星期固定的、每月固定的、每天都有的、以及限时兑换期间。
    /// 只做能从日期推出来的部分；天气（恶劣天气）判断不了，统一放在页脚提示里。
    /// </summary>
    public static class PeriodicData
    {
        public const int Day = 0, Night = 1, All = 2;

        // ---- 星期内（0 = 周日 … 6 = 周六）
        private static readonly string[][] WeekDay =
        {
            new string[] {  },   // 周日
            new string[] { "商店每周补充进货，自动贩卖机补货" },   // 周一
            new string[] {  },   // 周二
            new string[] { "涩谷花店打工特别事件（体贴上升♪1）" },   // 周三
            new string[] {  },   // 周四
            new string[] { "学校小卖部：可以买「炒面面包」" },   // 周五
            new string[] { "涩谷花店打工特别事件（体贴上升♪1）" },   // 周六
        };

        private static readonly string[][] WeekNight =
        {
            new string[] { "四轩茶屋澡堂：药浴（魅力+♪3）", "新宿酒吧打工特别事件", "吉祥寺：滚滚炸肉饼（SP 恢复）", "吉祥寺·爵士俱乐部：同伴学技能" },   // 周日
            new string[] { "吉祥寺·爵士俱乐部：最大HP+20、等级+1" },   // 周一
            new string[] { "吉祥寺·爵士俱乐部：力、耐、运 +4" },   // 周二
            new string[] { "吉祥寺·爵士俱乐部：最大SP+10、等级+1" },   // 周三
            new string[] { "吉祥寺·爵士俱乐部：魔、速、运 +4" },   // 周四
            new string[] { "吉祥寺·爵士俱乐部：全能力+1、最大HP+10、最大SP+5" },   // 周五
            new string[] { "吉祥寺·爵士俱乐部：周一到周五随机一种效果" },   // 周六
        };

        private static readonly string[][] WeekAll =
        {
            new string[] { "涩谷地下通道饮料站：青汁", "卢布朗：电视购物", "神田教会：义卖" },   // 周日
            new string[] {  },   // 周一
            new string[] {  },   // 周二
            new string[] {  },   // 周三
            new string[] {  },   // 周四
            new string[] {  },   // 周五
            new string[] { "秋叶原女仆咖啡店：印章 +4 积分" },   // 周六
        };

        // ---- 每月 / 每天
        private static readonly string[] MonDay1 = { "各商店每月进货补充" };
        private static readonly string[] MonD29Night = { "涩谷牛丼店打工特别事件（灵巧上升♪1）" };
        private static readonly string[] Mon727Day = { "涩谷777便利店打工特别事件（魅力上升♪1）" };
        private static readonly string[] Mon727All = { "秋叶原游戏中心：抓娃娃机机械臂强化" };
        private static readonly string[] EveryNight = { "四轩茶屋击球练习场：不限次数击球（没有奖品）" };
        private static readonly string[] RestDay = { "自己房间锻炼可以连做两次（休息日的白天）" };

        public const string Note = "※ 恶劣天气的夜晚：市谷钓鱼更易出鱼王、制作潜入道具 +1；隔周的周日起蒙面人出现在吉祥寺小巷（下面按兑换期标出）";

        // ---- 假期（粗判：周末另算，这里只列成段的假期）
        private static readonly DateTime[] HolFrom =
        {
            new DateTime(2016, 4, 29),
            new DateTime(2016, 7, 21),
            new DateTime(2016, 12, 23),
            new DateTime(2017, 3, 24),
        };
        private static readonly DateTime[] HolTo =
        {
            new DateTime(2016, 5, 8),
            new DateTime(2016, 8, 31),
            new DateTime(2017, 1, 8),
            new DateTime(2017, 3, 31),
        };

        // ---- 吉祥寺以物易物的限时兑换（蒙面人只会在这几段出现）
        private struct Swap { public int M1, D1, M2, D2; public string Item; }
        private static readonly Swap[] Swaps =
        {
            new Swap { M1 = 6, D1 = 12, M2 = 6, D2 = 17, Item = "外国制蛋白粉" },
            new Swap { M1 = 6, D1 = 26, M2 = 7, D2 = 2, Item = "炒面面包" },
            new Swap { M1 = 7, D1 = 11, M2 = 7, D2 = 12, Item = "夏季限定中华疗面" },
            new Swap { M1 = 7, D1 = 26, M2 = 7, D2 = 30, Item = "军粮MRE" },
            new Swap { M1 = 8, D1 = 7, M2 = 8, D2 = 13, Item = "除灵水" },
            new Swap { M1 = 8, D1 = 22, M2 = 8, D2 = 27, Item = "限定蜜瓜面包" },
            new Swap { M1 = 9, D1 = 4, M2 = 9, D2 = 6, Item = "怪盗威化巧克力" },
            new Swap { M1 = 9, D1 = 19, M2 = 9, D2 = 24, Item = "怪盗面具" },
            new Swap { M1 = 10, D1 = 2, M2 = 10, D2 = 8, Item = "预告信明信片" },
            new Swap { M1 = 10, D1 = 30, M2 = 11, D2 = 5, Item = "黑暗火锅罐头" },
            new Swap { M1 = 11, D1 = 13, M2 = 11, D2 = 17, Item = "名产" },
            new Swap { M1 = 11, D1 = 27, M2 = 12, D2 = 3, Item = "传说中的烤番薯" },
            new Swap { M1 = 12, D1 = 11, M2 = 12, D2 = 17, Item = "名产" },
            new Swap { M1 = 1, D1 = 13, M2 = 1, D2 = 14, Item = "限定包乐粽" },
            new Swap { M1 = 1, D1 = 22, M2 = 2, D2 = 2, Item = "超级星堡" },
        };

        /// <summary>某一天适用的周期性事件，按 白天 / 晚上 / 全天 分好组。</summary>
        public static void Collect(DateTime d, List<string> day, List<string> night, List<string> all)
        {
            int dow = (int)d.DayOfWeek;
            Add(day, WeekDay[dow]);
            Add(night, WeekNight[dow]);
            Add(all, WeekAll[dow]);

            if (d.Day == 1) Add(all, MonDay1);
            string ds = d.Day.ToString();
            if (ds.IndexOf('2') >= 0 || ds.IndexOf('9') >= 0) Add(night, MonD29Night);
            if (d.Day == 7 || d.Day == 17 || d.Day == 27)
            {
                Add(day, Mon727Day);
                Add(all, Mon727All);
            }

            Add(night, EveryNight);
            if (IsRestDay(d)) Add(day, RestDay);

            foreach (var s in Swaps)
                if (InSwap(d, s))
                    all.Add("吉祥寺以物易物：拿 " + s.Item + " 去找蒙面人换东西");
        }

        private static void Add(List<string> dst, string[] src)
        {
            foreach (var s in src) if (!string.IsNullOrEmpty(s)) dst.Add(s);
        }

        /// <summary>休息日：周六 / 周日 / 成段假期。</summary>
        public static bool IsRestDay(DateTime d)
        {
            if (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday) return true;
            for (int i = 0; i < HolFrom.Length; i++)
                if (d >= HolFrom[i] && d <= HolTo[i]) return true;
            return false;
        }

        private static bool InSwap(DateTime d, Swap s)
        {
            int y = d.Year;
            var a = new DateTime(s.M1 >= 4 ? 2016 : 2017, s.M1, s.D1);
            var b = new DateTime(s.M2 >= 4 ? 2016 : 2017, s.M2, s.D2);
            return d >= a && d <= b;
        }
    }
}
