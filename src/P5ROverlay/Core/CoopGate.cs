using System.Collections.Generic;

namespace P5ROverlay
{
    /// <summary>
    /// 「卡」判定用的表：每一档的下一次活动，带着同阿尔卡那面具、每一问都选最优，
    /// 最多能拿多少好感（按考试成绩上游/第一的最高那一档，电话那通也算在里面）。
    /// 数值取自 Wiki 各 COOP 对话页「提升事件」表的「好感最大获得量」一行，
    /// 由 _tut/gen_coop_gate.py 生成，不要手改。
    /// 0 = 该档没有可选对话（剧情自动 / 任务触发），或 Wiki 没给数值 —— 此时不下判断。
    /// </summary>
    internal static class CoopGate
    {
        private static readonly Dictionary<int, int[]> Max = new Dictionary<int, int[]>
        {
            // 新岛真
            [3] = new[] { 44, 44, 55, 55, 33, 101, 33, 111, 0 },
            // 奥村春
            [4] = new[] { 89, 66, 123, 66, 112, 101, 101, 79, 0 },
            // 喜多川祐介
            [5] = new[] { 36, 43, 29, 44, 0, 36, 22, 44, 0 },
            // 佐仓惣治郎
            [6] = new[] { 44, 33, 55, 66, 55, 22, 33, 67, 0 },
            // 高卷杏
            [7] = new[] { 123, 66, 157, 33, 60, 33, 101, 56, 0 },
            // 坂本龙司
            [8] = new[] { 45, 44, 44, 66, 101, 66, 89, 89, 0 },
            // 明智吾郎
            [9] = new[] { 36, 22, 66, 29, 88, 37, 30, 0, 0 },
            // 佐仓双叶
            [10] = new[] { 29, 44, 44, 37, 29, 29, 44, 44, 0 },
            // 御船千早
            [11] = new[] { 14, 0, 22, 15, 29, 29, 44, 29, 0 },
            // 岩井宗久
            [13] = new[] { 7, 30, 22, 37, 37, 37, 29, 44, 0 },
            // 武见妙
            [14] = new[] { 21, 14, 29, 29, 22, 29, 51, 29, 0 },
            // 川上贞代
            [15] = new[] { 33, 56, 45, 33, 56, 55, 123, 89, 0 },
            // 大宅一子
            [16] = new[] { 14, 14, 14, 22, 28, 51, 29, 36, 0 },
            // 织田信也
            [17] = new[] { 58, 14, 14, 51, 37, 0, 44, 51, 0 },
            // 东乡一二三
            [18] = new[] { 14, 21, 21, 21, 21, 30, 21, 29, 0 },
            // 芳泽霞
            [33] = new[] { 33, 100, 88, 147, 11, 78, 123, 111, 0 },
            // 丸喜拓人
            [35] = new[] { 29, 35, 59, 51, 36, 81, 104, 15, 0 },
        };

        /// <summary>rank → rank+1 这条活动最多能拿多少（带对应面具）；0 = 未知。</summary>
        public static int NextMax(int cid, int rank)
        {
            if (Max.TryGetValue(cid, out var a) && rank >= 1 && rank <= a.Length) return a[rank - 1];
            return 0;
        }

        /// <summary>
        /// 「卡」：把你带到这一级的那次活动（rank-1 → rank），带同阿尔卡那面具、全程最优，
        /// 最多也只能拿到 prev；而这一级要开下一次活动，门槛是 need。prev < need 就是卡：
        /// 每个好感等级只算一次活动的前提下，光靠活动永远差一截，得靠占卜 / 明信片 / 礼物补。
        /// 未知数值、需求为空（任务 / 剧情 / 人格指数 / 自动升级）、1 级与满级，一律返回 false。
        /// </summary>
        public static bool Stuck(int cid, int rank, int? need)
        {
            if (rank < 2 || rank > 9 || !need.HasValue || need.Value <= 0) return false;
            int prev = NextMax(cid, rank - 1);
            if (prev <= 0) return false;
            return prev < need.Value;
        }
    }
}
