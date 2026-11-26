using System;
using System.Drawing;
using System.Windows.Forms;

namespace P5ROverlay
{
    /// <summary>
    /// 「日常」页：
    ///   列表态 —— 竖排七个分类（书籍 / 游戏 / DVD / 以物易物 / 限定商品 / 填字游戏 / 锻炼），
    ///             点一个就打开对应的攻略页。
    ///   详情态 —— 顶部返回条，下面整页滚动显示 wiki 上的描述（小标题 / 条目 / 灰字明细）。
    /// 全部自绘，数据来自 <see cref="DailyData"/>（脚本从 wiki 生成，不手抄）。
    /// </summary>
    public sealed class DailyPage : PageBase
    {
        private const int PadX = 12;
        private const int BtnH = 44;
        private const int BtnGap = 7;
        private const int TopH = 40;      // 顶部提示条占的高度
        private const int DetailTop = 42; // 详情态：返回条下面从哪开始

        private int _sel;                 // 列表态选中的分类
        private int _open = -1;           // -1 = 列表态，否则是分类下标
        private int _scroll;
        private float _contentH;

        private RectangleF[] _btns = new RectangleF[0];
        private RectangleF _back = RectangleF.Empty;

        // ---- 行高缓存（宽度 / 分类变了才重算）
        private int _layoutW = -1, _layoutTopic = -2;
        private float[] _hs = new float[0];

        public DailyPage()
        {
            SetStyle(ControlStyles.Selectable, true);
            BackColor = P5R.Ink;   // 实色，不然半透明窗口会把游戏画面透上来
        }

        // ============================================================ 自检
        public string DebugState() =>
            $"open={(_open < 0 ? "列表" : DailyData.All[_open].Name)} sel={_sel} scroll={_scroll} h={_contentH:0}";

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
                if (dy != 0)
                {
                    _sel = Math.Max(0, Math.Min(DailyData.All.Length - 1, _sel + dy));
                }
                else
                {
                    _sel = Math.Max(0, Math.Min(DailyData.All.Length - 1, _sel + dx));
                }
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

        // ============================================================ 行高
        private static Font FontOf(DailyData.K k) =>
            k == DailyData.K.Head ? P5R.F(13.5f, FontStyle.Bold)
            : k == DailyData.K.Sub ? P5R.F(10.5f)
            : P5R.F(13f, FontStyle.Bold);

        private static float GapOf(DailyData.K k) =>
            k == DailyData.K.Head ? 9f : k == DailyData.K.Sub ? 3f : 5f;

        private void EnsureLayout()
        {
            if (_open < 0) return;
            if (_layoutW == Width && _layoutTopic == _open) return;
            _layoutW = Width;
            _layoutTopic = _open;

            var lines = DailyData.All[_open].Lines;
            _hs = new float[lines.Length];
            int w = Math.Max(60, Width - PadX * 2 - 16);
            for (int i = 0; i < lines.Length; i++)
            {
                using var f = FontOf(lines[i].Kind);
                var sz = TextRenderer.MeasureText(lines[i].Text, f, new Size(w, 2000),
                    TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                _hs[i] = sz.Height;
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
            _btns = new RectangleF[DailyData.All.Length];
            for (int i = 0; i < DailyData.All.Length; i++)
            {
                var r = new RectangleF(PadX, y, w, BtnH);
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
                        new Rectangle((int)r.X + 22, (int)r.Y, (int)r.Width - 90, (int)r.Height),
                        on ? T.Text : Theme.Blend(T.Text, T.Bg, 0.10),
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                int n = DailyData.All[i].Lines.Length;
                using (var f = P5R.F(10.5f))
                    TextRenderer.DrawText(g, n + " 条", f,
                        new Rectangle((int)r.Right - 84, (int)r.Y, 62, (int)r.Height),
                        on ? Theme.Blend(T.Text, T.Bg, 0.18) : Theme.Blend(T.Text, T.Bg, 0.55),
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                using (var f = P5R.F(11f))
                    TextRenderer.DrawText(g, "▸", f,
                        new Rectangle((int)r.Right - 22, (int)r.Y, 16, (int)r.Height),
                        on ? T.Accent : Theme.Blend(T.Text, T.Bg, 0.62),
                        TextFormatFlags.Right | TextFormatFlags.VerticalCenter |
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                y += BtnH + BtnGap;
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
            EnsureLayout();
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

            float y = DetailTop + 4 - _scroll;
            int w = Math.Max(60, Width - PadX * 2 - 16);
            var lines = topic.Lines;
            for (int i = 0; i < lines.Length; i++)
            {
                float h = _hs[i];
                float gap = GapOf(lines[i].Kind);
                if (y + h + gap >= view.Top - 30 && y <= view.Bottom + 30)
                    DrawLine(g, lines[i], y, w, h);
                y += h + gap;
            }

            // ---- 来源
            y += 6;
            using (var f = P5R.F(9.5f))
                TextRenderer.DrawText(g, "来源 wiki.biligame.com/persona/" + topic.Source, f,
                    new Rectangle(PadX + 6, (int)y, w, 18),
                    Theme.Blend(T.Text, T.Bg, 0.62),
                    TextFormatFlags.Left | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
                    TextFormatFlags.EndEllipsis);
            // 注意：y 已经减过 _scroll，内容总高要把它加回来，否则越滚 MaxScroll 越小（滚不到底）
            _contentH = y + _scroll + 20 - (DetailTop + 4);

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

        private void DrawLine(Graphics g, DailyData.Line ln, float y, int w, float h)
        {
            switch (ln.Kind)
            {
                case DailyData.K.Head:
                    {
                        using var f = P5R.F(13.5f, FontStyle.Bold);
                        // 标题前一小段红条，和页面其它小节标题一致
                        P5R.Slab(g, new RectangleF(PadX, y + 3, 3.5f, 15), T.Accent);
                        TextRenderer.DrawText(g, ln.Text, f,
                            new Rectangle(PadX + 9, (int)y, w, (int)h + 2),
                            T.Text, TextFormatFlags.Left | TextFormatFlags.WordBreak |
                            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        break;
                    }
                case DailyData.K.Item:
                    {
                        using var f = P5R.F(13f, FontStyle.Bold);
                        TextRenderer.DrawText(g, ln.Text, f,
                            new Rectangle(PadX + 4, (int)y, w, (int)h + 2),
                            Theme.Blend(T.Text, T.Bg, 0.02),
                            TextFormatFlags.Left | TextFormatFlags.WordBreak |
                            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        break;
                    }
                default:
                    {
                        using var f = P5R.F(10.5f);
                        TextRenderer.DrawText(g, ln.Text, f,
                            new Rectangle(PadX + 14, (int)y, w - 10, (int)h + 2),
                            Theme.Blend(T.Text, T.Bg, 0.48),
                            TextFormatFlags.Left | TextFormatFlags.WordBreak |
                            TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
                        break;
                    }
            }
        }
    }
}
