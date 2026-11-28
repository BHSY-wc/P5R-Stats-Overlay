using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace P5ROverlay
{
    /// <summary>
    /// 「日常」页：
    ///   列表态 —— 竖排七个分类（书籍 / 游戏 / DVD / 以物易物 / 限定商品 / 填字游戏 / 锻炼），
    ///             点一个就打开对应的攻略页。
    ///   详情态 —— 顶部返回条，下面整页滚动显示 wiki 上的攻略，数据一律画成表格：
    ///             章节标题 / 小节标题 / 说明 / 表格（表头 + 数据行 + 分组带）/ 补充。
    /// 全部自绘，数据来自 <see cref="DailyData"/>（脚本从 wiki 生成，不手抄）。
    /// </summary>
    public sealed class DailyPage : PageBase
    {
        private const int PadX = 8;        // 表格页左右留白（比其它页窄，表格要宽度）
        private const int BtnH = 44;
        private const int BtnGap = 7;
        private const int TopH = 40;       // 顶部提示条占的高度
        private const int DetailTop = 42;  // 详情态：返回条下面从哪开始
        private const int CellPadX = 4;
        private const int CellPadY = 4;
        private static readonly string[] NameColKeys = { "名称", "物品", "商品", "问题", "問題", "道具名" };
        private const float FCell = 10.5f; // 表体字号
        private const float FHead = 10.5f;

        // PreserveGraphicsClipping：TextRenderer 走 GDI，不加这个标志就不会被 g.SetClip 裁住，
        // 滚动时文字会跑到「‹ 返回」条上面去
        private const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix
                                           | TextFormatFlags.NoPadding | TextFormatFlags.Left
                                           | TextFormatFlags.PreserveGraphicsClipping;

        private int _sel;                  // 列表态选中的分类
        private int _open = -1;            // -1 = 列表态，否则是分类下标
        private int _scroll;
        private float _contentH;

        private RectangleF[] _btns = new RectangleF[0];
        private RectangleF _back = RectangleF.Empty;

        // ============================================================ 布局模型
        private enum OK { Chapter, Sec, Note, Foot, Table }

        private sealed class Obj
        {
            public OK Kind;
            public string Text;
            public float Y, H;
            public Tbl T;
        }

        /// <summary>一张表的排版结果：列宽、每行位置 / 高度，算一次画到底。</summary>
        private sealed class Tbl
        {
            public DailyData.Table Src;
            public float[] W;        // 列宽
            public bool[] Num;       // 该列是否右对齐（纯数字，比如价格 / 次数）
            public float HeadH;
            public float[] RowY;     // 每行相对表顶的 y
            public float[] RowH;
            public float TotalW;
            public float H;          // 整张表高
        }

        private List<Obj> _objs;

        // ---- 布局缓存（宽度 / 分类变了才重算）
        private int _layoutW = -1, _layoutTopic = -2;

        public DailyPage()
        {
            SetStyle(ControlStyles.Selectable, true);
            BackColor = P5R.Ink;   // 实色，不然半透明窗口会把游戏画面透上来
        }

        // ============================================================ 自检
        public string DebugState() =>
            $"open={(_open < 0 ? "列表" : DailyData.All[_open].Name)} sel={_sel} scroll={_scroll} " +
            $"h={_contentH:0} 表={(CountTables(_open))} 行={(CountRows(_open))}";

        private static int CountTables(int idx)
        {
            if (idx < 0) return 0;
            int n = 0;
            foreach (var c in DailyData.All[idx].Chapters)
                foreach (var s in c.Secs) n += s.Tables.Length;
            return n;
        }

        private static int CountRows(int idx) =>
            idx < 0 ? 0 : DailyData.CountRows(DailyData.All[idx]);

        /// <summary>自检：直接打开某个分类并滚到指定位置（截图用）。idx &lt; 0 回列表。</summary>
        public void DebugOpen(int idx, int scroll = 0)
        {
            _open = idx;
            _scroll = scroll;
            _layoutTopic = -2;
            if (idx >= 0 && idx < DailyData.All.Length) _sel = idx;
            Invalidate();
        }

        // ============================================================ 交互
        private void OpenTopic(int i)
        {
            if (i < 0 || i >= DailyData.All.Length) return;
            _open = i;
            _sel = i;
            _scroll = 0;
            _layoutTopic = -2;
            Invalidate();
        }

        private void CloseTopic()
        {
            _open = -1;
            _scroll = 0;
            _layoutTopic = -2;
            Invalidate();
        }

        protected override bool HitRow(Point p) => true;

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) { base.OnMouseDown(e); return; }
            Focus();

            if (_open >= 0)
            {
                if (_back.Contains(e.Location)) { CloseTopic(); return; }
                base.OnMouseDown(e);
                return;
            }

            for (int i = 0; i < _btns.Length; i++)
                if (_btns[i].Contains(e.Location)) { OpenTopic(i); return; }
            base.OnMouseDown(e);
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (_open < 0) return;
            _scroll = (int)Math.Max(0, Math.Min(MaxScroll(), _scroll - e.Delta / 3));
            Invalidate();
        }

        private float MaxScroll()
        {
            float view = Height - DetailTop - 8;
            return Math.Max(0f, _contentH - view);
        }

        public override bool NavMove(int dx, int dy)
        {
            if (dy == 0 && dx == 0) return false;

            if (_open < 0)
            {
                _sel = Math.Max(0, Math.Min(DailyData.All.Length - 1, _sel + (dy != 0 ? dy : dx)));
                Invalidate();
                return true;
            }

            // 详情态：上下滚，左右不管
            if (dy == 0) return false;
            _scroll = (int)Math.Max(0, Math.Min(MaxScroll(), _scroll + dy * 56));
            Invalidate();
            return true;
        }

        public override bool NavConfirm()
        {
            if (_open >= 0) return false;      // 详情态回车不做事，返回键才是出口
            OpenTopic(_sel);
            return true;
        }

        public override bool NavBack()
        {
            if (_open >= 0) { CloseTopic(); return true; }
            return false;
        }

        public override void NavReset()
        {
            _sel = 0;
            _open = -1;
            _scroll = 0;
        }

        // ============================================================ 量文字
        // 单元格里可以用 «» 包住要强调的词（同伴名），排版按去标记后的宽度算，绘制时换成强调色
        private const char MkA = '«', MkB = '»';

        private static string NoMark(string s)
        {
            return s == null || s.IndexOf(MkA) < 0 ? s : s.Replace(MkA.ToString(), "").Replace(MkB.ToString(), "");
        }

        private static float LineH(string s, Font f, float w)
        {
            s = NoMark(s);
            if (string.IsNullOrEmpty(s)) return f.Height;
            float h = 0;
            int wi = Math.Max(8, (int)w);
            foreach (var part in s.Split('\n'))
                h += part.Length == 0 ? f.Height
                                      : TextRenderer.MeasureText(part, f, new Size(wi, 4000), Wrap).Height;
            return h;
        }

        private static float NatW(string s, Font f)
        {
            s = NoMark(s);
            if (string.IsNullOrEmpty(s)) return 0;
            float w = 0;
            foreach (var part in s.Split('\n'))
                if (part.Length > 0)
                    w = Math.Max(w, TextRenderer.MeasureText(part, f, new Size(4000, 4000),
                        TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width);
            return w;
        }

        private void DrawWrapped(Graphics g, string s, Font f, RectangleF r, Color c, bool right = false)
        {
            if (string.IsNullOrEmpty(s)) return;
            if (s.IndexOf(MkA) >= 0) { DrawMarked(g, s, f, r, c); return; }
            float y = r.Y;
            int w = Math.Max(8, (int)r.Width);
            var fl = right ? (Wrap | TextFormatFlags.Right) : Wrap;
            foreach (var part in s.Split('\n'))
            {
                if (part.Length == 0) { y += f.Height; continue; }
                var sz = TextRenderer.MeasureText(part, f, new Size(w, 4000), fl);
                TextRenderer.DrawText(g, part, f,
                    new Rectangle((int)r.X, (int)y, w, sz.Height + 3), c, fl);
                y += sz.Height;
            }
        }

        /// <summary>
        /// 带 «强调» 标记的单元格：逐字画，标记内的字用强调色。
        /// 标记段整体换行（「三岛」不会被拆到两行），中文等宽，逐字量的宽度和整段排版几乎一致。
        /// </summary>
        private static readonly Dictionary<(char, float), float> _charW = new Dictionary<(char, float), float>();

        private static float CharW(char c, Font f)
        {
            var k = (c, f.Size);
            if (_charW.TryGetValue(k, out float v)) return v;
            v = TextRenderer.MeasureText(c.ToString(), f, new Size(4096, 4096),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
            _charW[k] = v;
            return v;
        }

        private void DrawMarked(Graphics g, string s, Font f, RectangleF r, Color baseC)
        {
            var hlC = Theme.Blend(T.Accent, Color.White, 0.20f);
            float lineH = f.Height;
            float maxW = Math.Max(8f, r.Width);
            float rightX = r.X + maxW;
            float x = r.X, y = r.Y;
            int i = 0, n = s.Length;

            while (i < n)
            {
                char ch = s[i];
                if (ch == '\n') { x = r.X; y += lineH; i++; continue; }

                // 一个 token：«…» 整段算一个，其余按单字
                bool hl = false;
                int len = 1;
                if (ch == MkA)
                {
                    int e = s.IndexOf(MkB, i + 1);
                    if (e < 0) e = n;
                    len = e - i - 1;
                    i++;                    // 跳过 «
                    hl = true;
                    if (len <= 0) continue;
                }

                float sum = 0;
                for (int k = 0; k < len; k++) sum += CharW(s[i + k], f);

                // 整段放不下就整段换行（比逐字拆更好看）
                if (x + sum > rightX && x > r.X) { x = r.X; y += lineH; }

                for (int k = 0; k < len; k++)
                {
                    char c2 = s[i + k];
                    float cw = CharW(c2, f);
                    if (x + cw > rightX && x > r.X) { x = r.X; y += lineH; }
                    if (c2 != ' ')
                        TextRenderer.DrawText(g, c2.ToString(), f,
                            new Point((int)Math.Round(x), (int)Math.Round(y)),
                            hl ? hlC : baseC, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix
                                              | TextFormatFlags.PreserveGraphicsClipping);
                    x += cw;
                }
                i += len;
            }
        }

        // ============================================================ 排版
        private void BuildLayout()
        {
            if (_open < 0) return;
            if (_layoutW == Width && _layoutTopic == _open) return;
            _layoutW = Width;
            _layoutTopic = _open;

            var topic = DailyData.All[_open];
            _objs = new List<Obj>();
            float avail = Math.Max(140f, Width - PadX * 2 - 8);   // 右边留滚动条
            float y = 0;

            using var fChap = P5R.F(14f, FontStyle.Bold);
            using var fSec = P5R.F(12f, FontStyle.Bold);
            using var fNote = P5R.F(10.5f);
            using var fCell = P5R.F(FCell);
            using var fHead = P5R.F(FHead, FontStyle.Bold);

            foreach (var c in topic.Chapters)
            {
                if (!string.IsNullOrEmpty(c.Title))
                {
                    float h = LineH(c.Title, fChap, avail - 14);
                    _objs.Add(new Obj { Kind = OK.Chapter, Text = c.Title, Y = y, H = h + 8 });
                    y += h + 14;
                }

                foreach (var s in c.Secs)
                {
                    if (!string.IsNullOrEmpty(s.Title))
                    {
                        float h = LineH(s.Title, fSec, avail - 12);
                        _objs.Add(new Obj { Kind = OK.Sec, Text = s.Title, Y = y, H = h + 6 });
                        y += h + 11;
                    }

                    if (!string.IsNullOrEmpty(s.Note))
                    {
                        float h = LineH(s.Note, fNote, avail - 12);
                        _objs.Add(new Obj { Kind = OK.Note, Text = s.Note, Y = y, H = h });
                        y += h + 8;
                    }

                    foreach (var tb in s.Tables)
                    {
                        var t = MakeTable(tb, avail, fCell, fHead);
                        _objs.Add(new Obj { Kind = OK.Table, T = t, Y = y, H = t.H });
                        y += t.H + 12;
                    }

                    if (!string.IsNullOrEmpty(s.Foot))
                    {
                        float h = LineH(s.Foot, fNote, avail - 12);
                        _objs.Add(new Obj { Kind = OK.Foot, Text = s.Foot, Y = y, H = h });
                        y += h + 8;
                    }
                }

                y += 4;
            }

            _contentH = y + 6;
        }

        private Tbl MakeTable(DailyData.Table tb, float avail, Font fCell, Font fHead)
        {
            int n = tb.Head.Length;
            var t = new Tbl { Src = tb, W = new float[n], Num = new bool[n] };
            if (n == 0) { t.H = 0; t.RowY = new float[0]; t.RowH = new float[0]; return t; }

            // ---- 数字列右对齐（价格 / 次数这种）
            for (int i = 0; i < n; i++)
            {
                bool any = false, all = true;
                foreach (var r in tb.Rows)
                {
                    if (r.Kind != DailyData.RK.Data || i >= r.Cells.Length) continue;
                    string v = r.Cells[i].Trim();
                    if (v.Length == 0) continue;
                    any = true;
                    foreach (var ch in v)
                        if (!(char.IsDigit(ch) || ch == '.' || ch == ',' || ch == '％' || ch == '%'))
                        { all = false; break; }
                    if (!all) break;
                }
                t.Num[i] = any && all;
            }

            // ---- 列宽：先按「不折行要多宽」量，再按可用宽度缩放 / 保底
            var nat = new float[n];
            for (int i = 0; i < n; i++)
            {
                float m = NatW(tb.Head[i], fHead);
                foreach (var r in tb.Rows)
                    if (r.Kind == DailyData.RK.Data && i < r.Cells.Length)
                        m = Math.Max(m, NatW(r.Cells[i], fCell));
                nat[i] = m + CellPadX * 2;
            }
            // 名字类的列（名称 / 物品 / 商品 / 问题）保底给宽一点，别两个字就折行
            var lo = new float[n];
            float fair = (avail - (n + 1)) / n;
            for (int i = 0; i < n; i++)
            {
                bool nameCol = i == 0;
                foreach (var k in NameColKeys) if (tb.Head[i].Contains(k)) nameCol = true;
                lo[i] = nameCol ? Math.Max(60f, fair * 0.95f)
                                : (t.Num[i] ? Math.Max(34f, fair * 0.5f) : Math.Max(42f, fair * 0.62f));
            }
            FitWidths(nat, lo, avail - (n + 1), t.W);       // 竖线各占 1px

            // ---- 表头高
            float hh = 0;
            for (int i = 0; i < n; i++)
                hh = Math.Max(hh, LineH(tb.Head[i], fHead, t.W[i] - CellPadX * 2));
            t.HeadH = hh + CellPadY * 2 + 2;

            // ---- 每行高
            int rows = tb.Rows.Length;
            t.RowY = new float[rows];
            t.RowH = new float[rows];
            float y = t.HeadH;
            for (int r = 0; r < rows; r++)
            {
                float h;
                if (tb.Rows[r].Kind == DailyData.RK.Group)
                {
                    h = 21f;
                }
                else
                {
                    h = 0;
                    for (int i = 0; i < n && i < tb.Rows[r].Cells.Length; i++)
                        h = Math.Max(h, LineH(tb.Rows[r].Cells[i], fCell, t.W[i] - CellPadX * 2));
                    h += CellPadY * 2;
                    if (h < 19f) h = 19f;
                }
                t.RowY[r] = y;
                t.RowH[r] = h;
                y += h;
            }
            t.TotalW = 0;
            for (int i = 0; i < n; i++) t.TotalW += t.W[i];
            t.TotalW += n + 1;
            t.H = y + 1;
            return t;
        }

        /// <summary>
        /// 分列宽：先给每列一个保底宽度（第一列物品名给得多一点），
        /// 剩下的宽度按「离自然宽度还差多少」分——字多的列多拿，字少的列不浪费。
        /// </summary>
        private static void FitWidths(float[] nat, float[] floor, float avail, float[] w)
        {
            int n = nat.Length;
            float fair = avail / n;
            var lo = new float[n];
            for (int i = 0; i < n; i++)
                lo[i] = Math.Min(nat[i] > 0 ? nat[i] : fair, floor[i]);

            float sumLo = 0;
            for (int i = 0; i < n; i++) sumLo += lo[i];
            if (sumLo >= avail)
            {
                for (int i = 0; i < n; i++) w[i] = avail * lo[i] / sumLo;   // 挤不下，只能按比例压
                return;
            }

            float rest = avail - sumLo;

            // 剩余宽度按「差得少」优先满足（水管法）：短列先吃饱，
            // 真正长的列（长地址 / 长条件）平分剩下的，让它们折行，不连累别的列。
            var diff = new float[n];
            var order = new int[n];
            for (int i = 0; i < n; i++) { diff[i] = Math.Max(0f, nat[i] - lo[i]); order[i] = i; }
            for (int i = 0; i < n - 1; i++)
                for (int j = i + 1; j < n; j++)
                    if (diff[order[j]] < diff[order[i]]) { int tmp = order[i]; order[i] = order[j]; order[j] = tmp; }

            int k = 0;
            while (k < n && rest > 0.5f)
            {
                float share = rest / (n - k);
                bool moved = false;
                while (k < n && diff[order[k]] <= share)
                {
                    w[order[k]] = lo[order[k]] + diff[order[k]];
                    rest -= diff[order[k]];
                    k++;
                    moved = true;
                }
                if (!moved)
                {
                    // 剩下的列都吃不饱：按「还差多少」分，长的多拿一点
                    float need = 0;
                    for (int j = k; j < n; j++) need += diff[order[j]];
                    for (int j = k; j < n; j++)
                        w[order[j]] = lo[order[j]] + (need > 0.5f ? rest * diff[order[j]] / need : rest / (n - k));
                    rest = 0;
                }
            }
            for (int i = 0; i < n; i++)
                if (w[i] <= 0f) w[i] = lo[i];

            // 内容本来就装得下：把富余宽度分回去，表格铺满面板（像网页表格那样）
            if (rest > 0.5f)
            {
                float sw = 0;
                for (int i = 0; i < n; i++) sw += w[i];
                for (int i = 0; i < n; i++)
                    w[i] += sw > 1f ? rest * w[i] / sw : rest / n;
            }
        }

        // ============================================================ 绘制
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            PaintBackdrop(g);
            if (_open < 0) PaintList(g);
            else PaintTopicPage(g);
        }

        private void PaintList(Graphics g)
        {
            DrawTopBar(g, "日常 · 选一项查看攻略", $"{DailyData.All.Length} 项");

            float w = Width - PadX * 2;
            float y = TopH + 6;
            int cnt = DailyData.All.Length;
            // 项目变多 / 面板压低时自动压按钮高度，别把最后一项挤到窗外
            float avail = Height - y - 6;
            float gap = BtnGap, btnH = BtnH;
            if (cnt * btnH + (cnt - 1) * gap > avail)
            {
                gap = 4f;
                btnH = Math.Max(28f, (avail - (cnt - 1) * gap) / Math.Max(1, cnt));
            }
            _btns = new RectangleF[cnt];
            for (int i = 0; i < cnt; i++)
            {
                var r = new RectangleF(PadX, y, w, btnH);
                _btns[i] = r;
                bool on = i == _sel;

                P5R.Slab(g, r, on ? Color.FromArgb(210, P5R.Slate)
                                  : Theme.Blend(T.Bg, Color.White, 0.06),
                         Color.FromArgb(on ? 120 : 40, on ? T.Accent : P5R.Wire));
                // 左端红条：选中时更亮更粗
                P5R.Slab(g, new RectangleF(r.X + 6, r.Y + 8, on ? 5 : 3, r.Height - 16),
                         on ? T.Accent : Color.FromArgb(150, T.Accent));

                using (var f = P5R.F(15f, FontStyle.Bold))
                    TextRenderer.DrawText(g, DailyData.All[i].Name, f,
                        new Rectangle((int)r.X + 22, (int)r.Y, (int)r.Width - 96, (int)r.Height),
                        on ? T.Text : Theme.Blend(T.Text, T.Bg, 0.10),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                int rows = DailyData.CountRows(DailyData.All[i]);
                using (var f = P5R.F(10.5f))
                    TextRenderer.DrawText(g, rows + " 条", f,
                        new Rectangle((int)r.Right - 88, (int)r.Y, 62, (int)r.Height),
                        on ? Theme.Blend(T.Text, T.Bg, 0.18) : Theme.Blend(T.Text, T.Bg, 0.55),
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                using (var f = P5R.F(11f))
                    TextRenderer.DrawText(g, "▸", f,
                        new Rectangle((int)r.Right - 22, (int)r.Y, 16, (int)r.Height),
                        on ? T.Accent : Theme.Blend(T.Text, T.Bg, 0.62),
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                y += btnH + gap;
            }

            if (_btns.Length > 0)
                P5R.FocusFrame(g, RectangleF.Inflate(_btns[_sel], -2f, -2f), T.Accent);
        }

        private void DrawTopBar(Graphics g, string title, string right)
        {
            var bar = new RectangleF(PadX, 4, Width - PadX * 2, 28);
            P5R.Slab(g, bar, Color.FromArgb(210, P5R.Ink), Color.FromArgb(50, P5R.Wire));
            P5R.Slab(g, new RectangleF(bar.X + 6, bar.Y + 6, 4, bar.Height - 12), T.Accent);

            using (var f = P5R.F(12.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, title, f,
                    new Rectangle((int)bar.X + 16, (int)bar.Y, (int)bar.Width - 80, (int)bar.Height),
                    T.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            if (right.Length > 0)
            {
                using var f2 = P5R.F(10f);
                TextRenderer.DrawText(g, right, f2,
                    new Rectangle((int)bar.Right - 70, (int)bar.Y, 62, (int)bar.Height),
                    Theme.Blend(T.Text, T.Bg, 0.55),
                    TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }

        private void PaintTopicPage(Graphics g)
        {
            BuildLayout();
            var topic = DailyData.All[_open];

            // ---- 顶部返回条
            _back = new RectangleF(PadX, 4, 62, 28);
            P5R.Slab(g, _back, Color.FromArgb(200, P5R.Slate), Color.FromArgb(90, P5R.Wire));
            using (var f = P5R.F(11.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, "‹ 返回", f, Rectangle.Round(_back), T.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            var title = new RectangleF(_back.Right + 6, 4, Width - _back.Right - 6 - PadX - 8, 28);
            P5R.Slab(g, title, Color.FromArgb(210, P5R.Ink), Color.FromArgb(50, P5R.Wire));
            P5R.Slab(g, new RectangleF(title.X + 6, title.Y + 6, 4, title.Height - 12), T.Accent);
            using (var f = P5R.F(12.5f, FontStyle.Bold))
                TextRenderer.DrawText(g, topic.Name, f,
                    new Rectangle((int)title.X + 16, (int)title.Y, (int)title.Width - 22, (int)title.Height),
                    T.Text, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);

            // ---- 正文
            var old = g.Clip;
            var view = new RectangleF(0, DetailTop, Width, Height - DetailTop - 4);
            g.SetClip(view);

            float baseY = DetailTop + 4 - _scroll;
            using var fChap = P5R.F(14f, FontStyle.Bold);
            using var fSec = P5R.F(12f, FontStyle.Bold);
            using var fNote = P5R.F(10.5f);
            using var fCell = P5R.F(FCell);
            using var fHead = P5R.F(FHead, FontStyle.Bold);

            foreach (var o in _objs)
            {
                if (o.Y + baseY > view.Bottom + 40) break;          // 下面的都看不见了
                if (o.Y + baseY + o.H < view.Top - 40) continue;
                float y = o.Y + baseY;

                switch (o.Kind)
                {
                    case OK.Chapter:
                        P5R.Slab(g, new RectangleF(PadX, y + 3, 4, o.H - 6), T.Accent);
                        DrawWrapped(g, o.Text, fChap, new RectangleF(PadX + 10, y, Width - PadX * 2 - 18, o.H),
                            T.Text);
                        P5R.Slab(g, new RectangleF(PadX + 10, y + o.H - 1, Width - PadX * 2 - 18, 1),
                            Color.FromArgb(70, T.Accent));
                        break;

                    case OK.Sec:
                        P5R.Slab(g, new RectangleF(PadX + 2, y + 2, 3, o.H - 5), Theme.Blend(T.Accent, T.Bg, 0.15));
                        DrawWrapped(g, o.Text, fSec, new RectangleF(PadX + 11, y, Width - PadX * 2 - 19, o.H),
                            Theme.Blend(T.Text, T.Bg, 0.06));
                        break;

                    case OK.Note:
                    case OK.Foot:
                        DrawWrapped(g, o.Text, fNote, new RectangleF(PadX + 11, y, Width - PadX * 2 - 22, o.H),
                            Theme.Blend(T.Text, T.Bg, 0.42));
                        break;

                    case OK.Table:
                        DrawTable(g, o.T, PadX, y, fCell, fHead);
                        break;
                }
            }

            g.Clip = old;

            // ---- 滚动条
            float viewH = view.Height;
            float max = MaxScroll();
            if (max > 1f)
            {
                float th = Math.Max(24f, viewH * viewH / (viewH + max));
                float ty = view.Top + (viewH - th) * Math.Min(1f, _scroll / max);
                var tb = new RectangleF(Width - 6, ty, 3.5f, th);
                using var b = new SolidBrush(Color.FromArgb(120, T.Text));
                g.FillRectangle(b, tb);
            }
        }

        private void DrawTable(Graphics g, Tbl t, float x0, float top, Font fCell, Font fHead)
        {
            var tb = t.Src;
            int n = t.W.Length;
            var lineV = Color.FromArgb(26, T.Text);
            var lineH = Color.FromArgb(34, T.Text);

            // ---- 表头
            using (var b = new SolidBrush(Theme.Blend(T.Bg, T.Text, 0.11)))
                g.FillRectangle(b, x0, top, t.TotalW, t.HeadH);
            using (var b = new SolidBrush(T.Accent))
                g.FillRectangle(b, x0, top + t.HeadH - 1.5f, t.TotalW, 1.5f);

            float x = x0;
            for (int i = 0; i < n; i++)
            {
                var cell = new RectangleF(x + CellPadX, top + CellPadY,
                    t.W[i] - CellPadX * 2, t.HeadH - CellPadY * 2);
                DrawWrapped(g, tb.Head[i], fHead, cell, T.Text, t.Num[i]);
                x += t.W[i];
                if (i < n - 1)
                    using (var p = new Pen(lineV, 1f))
                        g.DrawLine(p, x, top + 2, x, top + t.HeadH - 2);
            }

            // ---- 数据行
            for (int r = 0; r < tb.Rows.Length; r++)
            {
                var row = tb.Rows[r];
                float ry = top + t.RowY[r];
                float rh = t.RowH[r];

                if (row.Kind == DailyData.RK.Group)
                {
                    using (var b = new SolidBrush(Theme.Blend(T.Bg, T.Accent, 0.13)))
                        g.FillRectangle(b, x0, ry, t.TotalW, rh);
                    using (var b = new SolidBrush(T.Accent))
                        g.FillRectangle(b, x0, ry, 3f, rh);
                    using (var b = new SolidBrush(Theme.Blend(T.Text, T.Accent, 0.10)))
                        g.FillRectangle(b, x0, ry + rh - 1, t.TotalW, 1);
                    DrawWrapped(g, row.Text, fCell,
                        new RectangleF(x0 + 9, ry + (rh - fCell.Height) / 2f, t.TotalW - 14, rh),
                        Theme.Blend(T.Accent, T.Text, 0.35f));
                    continue;
                }

                bool zebra = (r % 2) == 1;
                if (zebra)
                    using (var b = new SolidBrush(Color.FromArgb(16, T.Text)))
                        g.FillRectangle(b, x0, ry, t.TotalW, rh);

                x = x0;
                for (int i = 0; i < n; i++)
                {
                    string v = i < row.Cells.Length ? row.Cells[i] : "";
                    if (v.Length > 0)
                    {
                        // 第一列是名字，亮一点；其余略压暗，扫读不打架
                        var c = i == 0 ? Theme.Blend(T.Text, T.Bg, 0.02)
                                       : Theme.Blend(T.Text, T.Bg, 0.22);
                        var cell = new RectangleF(x + CellPadX, ry + CellPadY,
                            t.W[i] - CellPadX * 2, rh - CellPadY * 2);
                        DrawWrapped(g, v, fCell, cell, c, t.Num[i]);
                    }
                    x += t.W[i];
                    if (i < n - 1)
                        using (var p = new Pen(lineV, 1f))
                            g.DrawLine(p, x, ry + 2, x, ry + rh - 2);
                }
                using (var p = new Pen(lineH, 1f))
                    g.DrawLine(p, x0, ry + rh - 0.5f, x0 + t.TotalW, ry + rh - 0.5f);
            }

            // ---- 外框
            using (var p = new Pen(Color.FromArgb(34, T.Text), 1f))
                g.DrawRectangle(p, x0, top, t.TotalW, t.H - 1);
        }
    }
}
