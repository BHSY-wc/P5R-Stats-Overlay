using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace P5ROverlay
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Log.Init(AppContext.BaseDirectory);

            // 高 DPI 感知必须在创建任何窗口之前设置：否则系统会把 96dpi 渲染的整窗位图拉伸，
            // 字就像"截图放大"一样糊。csproj 里的 ApplicationHighDpiMode 只在用
            // ApplicationConfiguration.Initialize() 时生效，这里是手写 Main，必须自己调。
            try { Application.SetHighDpiMode(HighDpiMode.PerMonitorV2); } catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // 自绘代码出问题时不能静默退出：把异常写进 log，方便定位
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => Log.W("[UI异常] " + e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) => Log.W("[致命异常] " + e.ExceptionObject);

            if (args.Any(a => a.Equals("--test", StringComparison.OrdinalIgnoreCase)))
            {
                RunTest();
                return;
            }

            // 无游戏时开一个带演示数据的窗口，方便外部脚本点按钮做交互自检
            if (args.Any(a => a.Equals("--demo", StringComparison.OrdinalIgnoreCase)))
            {
                var d = new OverlayForm();
                d.Location = new System.Drawing.Point(40, 40);
                d.Show();
                Pump(1500);
                if (!d.HasData) { d.DebugDemoData(); Pump(200); }
                d.DebugSetup(OverlayForm.PAGE_CAL, true);
                Application.Run(d);
                return;
            }

            if (args.Any(a => a.Equals("--uitest", StringComparison.OrdinalIgnoreCase)))
            {
                RunUiTest(AppContext.BaseDirectory);
                Application.Exit();
                return;
            }

            // 读取自检：不开窗口，验证「面板比存档先打开」时能不能自动补定位
            if (args.Any(a => a.Equals("--readtest", StringComparison.OrdinalIgnoreCase)))
            {
                RunReadTest(AppContext.BaseDirectory);
                return;
            }

            if (args.Any(a => a.Equals("--shot", StringComparison.OrdinalIgnoreCase)))
            {
                RunShot(AppContext.BaseDirectory);
                return;
            }

            // 增长动画自检：喂一次「点数上涨」，按时间轴逐帧截图
            if (args.Any(a => a.Equals("--animshot", StringComparison.OrdinalIgnoreCase)))
            {
                RunAnimShot(AppContext.BaseDirectory);
                return;
            }

            // 小键盘导航自检：不依赖真实按键，直接调 Nav 接口，逐页截光标/弹层
            if (args.Any(a => a.Equals("--navshot", StringComparison.OrdinalIgnoreCase)))
            {
                RunNavShots(AppContext.BaseDirectory);
                return;
            }

            // 能力表自检：逐个 Coop 打开详情，核对 Rank 条目是否齐全
            if (args.Any(a => a.Equals("--coopshot", StringComparison.OrdinalIgnoreCase)))
            {
                RunCoopShot(AppContext.BaseDirectory);
                return;
            }

            if (args.Any(a => a.Equals("--navhold", StringComparison.OrdinalIgnoreCase)))
            {
                RunNavHold(AppContext.BaseDirectory);
                return;
            }

            // 日常页自检：模拟键盘上下 / 确认 / 返回，确认状态机走得通
            if (args.Any(a => a.Equals("--daily", StringComparison.OrdinalIgnoreCase)))
            {
                RunDailyTest(AppContext.BaseDirectory);
                return;
            }

            // 「卡」自检：把需求表和 wiki 的最大获得量挨个对一遍，列出会挂「卡」的档位
            if (args.Any(a => a.Equals("--gatedump", StringComparison.OrdinalIgnoreCase)))
            {
                RunGateDump(AppContext.BaseDirectory);
                return;
            }

            if (args.Any(a => a.Equals("--grab", StringComparison.OrdinalIgnoreCase)))
            {
                RunGrab(AppContext.BaseDirectory);
                return;
            }

            Application.Run(new OverlayForm());
        }

        /// <summary>命令行自检：不启动界面，只验证内存/存档读取与阈值计算。结果写到 selftest.txt。</summary>
        private static void RunTest()
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== P5R 面板自检 ===");

            using (var reader = new GameReader())
            {
                if (reader.Attach(out string note))
                {
                    var snap = reader.Poll();
                    if (snap != null)
                    {
                        sb.AppendLine($"内存：{string.Join(" / ", snap.Stats)}");
                        foreach (var c in snap.Coops)
                        {
                            var info = GameTables.Coops[c.Id];
                            var need = GameTables.Requirement(c.Id, c.Rank);
                            sb.AppendLine($"  {info.Name,-12}{info.Arcana,-8}R{c.Rank}  {c.Points}" +
                                          (need.Need.HasValue ? $"/{need.Need}" : $"  {need.Extra}"));
                        }
                    }
                }
                else
                {
                    sb.AppendLine("内存：" + note);
                }
            }

            var save = SaveReader.LoadNewest(out string sn);
            if (save != null)
            {
                sb.AppendLine($"存档：{save.Source}  {string.Join(" / ", save.Stats)}  Coop {save.Coops.Count}");
            }
            else
            {
                sb.AppendLine("存档：" + sn);
            }

            try
            {
                File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "selftest.txt"),
                    sb.ToString(), System.Text.Encoding.UTF8);
            }
            catch { }
        }

        /// <summary>
        /// 读取自检：附加游戏 → 读一帧 → 清空 Coop/日期地址（模拟「面板先于存档打开」）→
        /// 再读一帧，看是否自动补定位回来。结果写 readtest.txt。
        /// </summary>
        private static void RunReadTest(string dir)
        {
            var sb = new System.Text.StringBuilder();
            using var r = new GameReader();
            sb.AppendLine(r.Attach(out string note) ? "附加成功，PID " + r.Pid : "附加失败：" + note);

            string Fmt(Snapshot x) => x == null
                ? "null"
                : $"五维 [{string.Join(",", x.Stats)}]　Coop {x.Coops.Count} 条　" +
                  $"日期 {(x.GameDayIdx > 0 ? x.GameDayIdx + "（tz " + x.TimeZone + "）" : "无")}";

            sb.AppendLine("第一帧　　　：" + Fmt(r.Poll()));

            r.DebugForgetAux();                 // 清成未定位
            var again = r.Poll();
            sb.AppendLine("清空地址后　：" + Fmt(again));
            sb.AppendLine("补定位　　　：" + (again != null && again.Coops.Count > 0 && again.GameDayIdx > 0 ? "成功" : "失败"));

            try { File.WriteAllText(Path.Combine(dir, "readtest.txt"), sb.ToString(), System.Text.Encoding.UTF8); }
            catch { }
            Log.W("读取自检完成");
        }

        /// <summary>交互自检：不开真鼠标，直接把点击喂给日历页，看状态切换对不对。</summary>
        private static void RunUiTest(string dir)
        {
            var sb = new System.Text.StringBuilder();
            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(1200);
            if (!f.HasData) { f.DebugDemoData(); Pump(300); }
            f.DebugSetup(OverlayForm.PAGE_CAL, true);
            Pump(500);

            void Step(string what, string key)
            {
                string r = f.DebugCalendarPress(key);
                sb.AppendLine($"{what,-22} -> {r}");
                Pump(120);
            }

            Step("初始（月视图）", "state");
            Step("点「今」", "today");
            Step("点「‹」前一天", "prev");
            Step("点「›」两天", "next");
            Step("点「›」", "next");
            Step("点日期标题", "title");
            Step("选 10 号", "dpday10");
            Step("再开选日→下月", "title");
            Step("选日浮层→下月", "dpnext");
            Step("选 5 号", "dpday5");
            Step("点「月历」返回", "back");
            Step("月历点第 6 格", "cell5");
            Step("弹层点面板外", "outside");
            Step("月历再点「今」", "today");
            Step("日视图点「月历」", "back");

            // 10 秒心跳：游戏里过日子 → 日历自己跟上（不点「今」也要跟）
            sb.AppendLine();
            sb.AppendLine("== 日历 10 秒心跳 ==");
            f.DebugStopWorker();        // 否则数据线程会把手喂进来的日期冲掉
            f.DebugDemoData();          // 回到确定的起点：2016-06-21（dayIdx 81）
            Pump(200);
            void Tick(string what, int day, int tz)
            {
                string r = f.DebugDateTick(day, tz);
                sb.AppendLine($"{what,-22} -> {r}");
                Pump(150);
            }
            Tick("心跳·同一天", 81, 5);              // 什么都不该变
            Tick("心跳·次日(本月内)", 82, 5);        // 月视图跟到 06-22
            Tick("心跳·跨月到 07-01", 91, 3);        // 月视图跟到 2016-07
            Step("手动翻回上个月", "prev");           // follow 变 false
            Tick("心跳·跨月(已暂停跟随)", 100, 5);   // 视图不动，只更新「今天」
            Step("点「今」回今天", "today");          // 进入 07-10 的日视图，并恢复跟随
            Tick("心跳·日视图+1 天", 101, 5);        // 日视图本身跟到 07-11

            // 好感弹层的「能力 / 礼物」页签：走真实命中判定
            sb.AppendLine();
            f.DebugCoopDetail(7, 6, 0);
            Pump(300);
            sb.AppendLine($"打开好感弹层(能力页)     -> {f.DebugClickTab("state")}");
            string r1 = f.DebugClickTab("gift");  sb.AppendLine($"点「礼物」页签          -> {r1}");
            string r2 = f.DebugClickTab("ab");    sb.AppendLine($"点「能力」页签          -> {r2}");
            string r3 = f.DebugClickTab("gift");  sb.AppendLine($"再点「礼物」页签        -> {r3}");

            try
            {
                File.WriteAllText(Path.Combine(dir, "uitest.txt"),
                    sb.ToString(), System.Text.Encoding.UTF8);
            }
            catch { }
            Log.W("交互自检完成");
            f.DebugExit();
        }

        /// <summary>自检截图：把四个页面各拍一张，存到 exe 同目录 shots\。</summary>
        /// <summary>
        /// 能力表自检：按 Coop ID 逐个打开行会详情的「能力」页，截图核对每个 Rank 的条目。
        /// </summary>
        private static void RunCoopShot(string dir)
        {
            string outDir = Path.Combine(dir, "shots_coop");
            try { Directory.CreateDirectory(outDir); } catch { }

            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(1500);
            f.DebugStopWorker();

            var list = new (int cid, string name, int rank)[]
            {
                (1,  "伊戈尔",   10),
                (5,  "喜多川祐介", 10),
                (6,  "佐仓惣治郎", 10),
                (8,  "坂本龙司",  10),
                (9,  "明智吾郎", 10),
                (10, "佐仓双叶", 10),
                (14, "武见妙",   10),
                (17, "织田信也", 10),
                (18, "东乡一二三", 10),
                (21, "新岛冴",   10),
                (33, "芳泽霞",   10),
                (35, "丸喜拓人", 10),
            };
            foreach (var it in list)
            {
                f.DebugCoopDetail(it.cid, it.rank, 0);
                Pump(300);
                f.ShotTo(Path.Combine(outDir, $"C{it.cid}_{it.name}.png"));

                // 再滚到底，Max / 最后一级的条目才能进画面
                f.DebugCoopScroll(3000);
                Pump(200);
                f.ShotTo(Path.Combine(outDir, $"C{it.cid}_{it.name}_底.png"));
            }

            // 新增的「作息 / 景点」两页：挑有代表性的（有景点无信息、有信息无景点、都空）
            var extra = new (int cid, string name, int tab)[]
            {
                (14, "武见妙", 1), (14, "武见妙", 2), (14, "武见妙", 3),
                (8,  "坂本龙司", 2),
                (10, "佐仓双叶", 3),
                (7,  "高卷杏", 3),
                (21, "新岛冴", 2),
            };
            foreach (var it in extra)
            {
                f.DebugCoopDetail(it.cid, 10, it.tab);
                Pump(300);
                f.ShotTo(Path.Combine(outDir, $"T{it.tab}_{it.name}.png"));
            }

            // 最窄窗口：两列页签 + 标题 + 副标题最容易挤，单独留一张
            f.Size = new System.Drawing.Size(432, 560);
            Pump(300);
            f.DebugCoopDetail(14, 10, 3);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "T3_最小宽度.png"));
            f.DebugCoopDetail(14, 10, 2);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "T2_最小宽度.png"));
            f.DebugDemoData();
            Pump(200);
            f.Close();
        }

        /// <summary>
        /// 长按自检：合成小键盘 8 的按下 / 抬起，分别按住 150ms 与 800ms，
        /// 看导航被触发几次（短按 1 次；长按从 350ms 后每 70ms 一次）。
        /// </summary>
        private static void RunNavHold(string dir)
        {
            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(1500);
            if (!f.HasData) { f.DebugDemoData(); Pump(300); }
            f.DebugStopWorker();
            f.DebugSetup(OverlayForm.PAGE_COOP, true);      // 停在好感页，弹层不用开

            var sb = new System.Text.StringBuilder();
            const byte VK_NUMPAD8 = 0x68;
            foreach (int hold in new[] { 150, 800 })
            {
                Pump(300);
                OverlayForm.NavFires = 0; OverlayForm.NavTimerFires = 0; OverlayForm.NavHotkeyFires = 0;
                Win32.keybd_event(VK_NUMPAD8, 0, 0, IntPtr.Zero);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < hold) Pump(10);      // Pump 自带 30ms 间隔，按真实时间算
                Win32.keybd_event(VK_NUMPAD8, 0, Win32.KEYEVENTF_KEYUP, IntPtr.Zero);
                Pump(250);
                sb.AppendLine($"按住 {hold,3}ms → 导航 {OverlayForm.NavFires} 次" +
                              $"（热键 {OverlayForm.NavHotkeyFires} / 定时器 {OverlayForm.NavTimerFires}）");
            }
            try { File.WriteAllText(Path.Combine(dir, "navhold.txt"), sb.ToString()); } catch { }
            f.Close();
        }

        /// <summary>
        /// 小键盘导航自检：不模拟真实按键，直接调 Nav 接口，逐页截「光标 / 弹层 / 浮层」。
        /// 键位：0 上 / 1 下 / 2 左 / 3 右 / 4 确认 / 5 返回。
        /// </summary>
        private static void RunNavShots(string dir)
        {
            string outDir = Path.Combine(dir, "shots_nav");
            try { Directory.CreateDirectory(outDir); } catch { }

            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(2000);
            if (!f.HasData) { f.DebugDemoData(); Pump(300); }

            void Nav(params int[] keys)
            {
                foreach (int k in keys) f.DebugNav(k);
                Pump(260);
            }
            void Shot(string name) => f.ShotTo(Path.Combine(outDir, name + ".png"));

            // ---- 五维：光标 → 确认 → 弹层里按左应无反应
            f.DebugSetup(OverlayForm.PAGE_STAT, true);
            Nav(1, 1);
            Shot("N1_五维_光标");
            Nav(4);
            Shot("N2_五维_详情");
            Nav(2);
            Shot("N3_五维_详情_按左无反应");
            Nav(5);

            // ---- 好感：光标 → 能力表 → 右键切礼物页
            f.DebugSetup(OverlayForm.PAGE_COOP, true);
            Nav(1, 1, 1);
            Shot("N4_好感_光标");
            Nav(4);
            Shot("N5_好感_能力表");
            Nav(3);
            Shot("N6_好感_礼物页");
            Nav(5);

            // ---- 关键：光标 → 能力表
            f.DebugSetup(OverlayForm.PAGE_KEY, true);
            Nav(1, 1);
            Shot("N7_关键_光标");
            Nav(4);
            Shot("N8_关键_能力表");
            Nav(5);

            // 滑到最后的汉堡组：这几行没有能力表，按确认应当毫无反应
            for (int i = 0; i < 30; i++) f.DebugNav(1);
            Pump(200);
            Shot("N8b_关键_汉堡行");
            Nav(4);
            Shot("N8c_关键_汉堡行按确认无反应");

            // ---- 日历：按钮行 → 网格 → 日详情 → 选月浮层
            f.DebugStopWorker();
            f.DebugSetup(OverlayForm.PAGE_CAL, true);
            f.DebugCalendar(0, 6, 21);
            f.DebugSetFollow(true);
            f.DebugSetStatus("内存实时 · 每 5s · " + DateTime.Now.ToString("HH:mm:ss"));
            Pump(500);
            Shot("N9_日历_按钮行");

            Nav(3, 3, 3);        // 右右右 → 光标停在「今」
            Shot("N10_日历_选中今");
            Nav(1);              // 下 → 进日期网格
            Nav(3, 3, 1);        // 右右下 → 6/30
            Shot("N11_日历_选中日期");
            Nav(4);              // 确认 → 日详情
            Shot("N12_日历_日详情");

            Nav(5);              // 关日详情
            Nav(0, 0, 0, 0, 0);  // 一路往上，第一行再按上回按钮行
            Nav(2, 2);           // 光标移到年月标题
            Nav(4);              // 打开选月浮层
            Nav(3, 1);           // 右、下
            Shot("N13_日历_选月浮层");
            Nav(5);

            f.DebugSetup(OverlayForm.PAGE_STAT, true);
            Pump(400);
            Shot("N14_收尾");

            f.DebugStopWorker();
            f.Close();
        }

        /// <summary>增长动画自检：喂一次「点数上涨」，按时间轴逐帧截图。</summary>
        private static void RunAnimShot(string dir)
        {
            string outDir = Path.Combine(dir, "shots");
            try { Directory.CreateDirectory(outDir); } catch { }

            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(1200);
            f.DebugStopWorker();               // 先关数据线程：否则 5s 一刷会把演示数据冲成真实数值
            f.DebugDemoData();
            Pump(600);

            void Frame(string name, int ms)
            {
                Pump(ms);
                f.ShotTo(Path.Combine(outDir, name + ".png"));
            }

            // ---- 五维：知识 90 → 108（同一等级内扫条）
            f.DebugSetup(OverlayForm.PAGE_STAT, true);
            Pump(900);                          // 等入场动画播完，画面静止再喂
            f.DebugStatGrow(0, 18);
            f.DebugFreezeStatGrow(0, 0.10f);
            Frame("A1_五维_增长_起", 60);
            f.DebugFreezeStatGrow(0, 0.45f);
            Frame("A2_五维_增长_中", 60);
            f.DebugFreezeStatGrow(0, 0.80f);
            Frame("A3_五维_增长_偏后", 60);
            f.DebugClearGrow();
            Frame("A4_五维_增长_播完", 400);

            // 另一项也涨，看两个不同的条各自扫
            f.DebugStatGrow(3, 7);
            f.DebugFreezeStatGrow(3, 0.55f);
            Frame("A5_五维_增长_另一行", 60);

            // ---- 好感：喜多川祐介 +6（同一 Rank 内涨好感）
            f.DebugSetup(OverlayForm.PAGE_COOP, true);
            Pump(900);
            f.DebugCoopGrow(5, 6);
            f.DebugFreezeCoopGrow(5, 0.10f);
            Frame("B1_好感_增长_起", 60);
            f.DebugFreezeCoopGrow(5, 0.50f);
            Frame("B2_好感_增长_中", 60);
            f.DebugFreezeCoopGrow(5, 0.90f);
            Frame("B3_好感_增长_偏后", 60);
            f.DebugClearGrow();
            Frame("B4_好感_增长_播完", 400);

            // 从 0 点开始涨：整段都是黄的
            f.DebugCoopGrow(8, 5);
            f.DebugFreezeCoopGrow(8, 0.45f);
            Frame("B5_好感_增长_另一行", 60);
            f.DebugClearGrow();

            // 最小宽度：条变短、右侧还有状态文字，看「+N」会不会顶出去
            f.Size = new System.Drawing.Size(432, 520);
            Pump(400);
            f.DebugCoopGrow(9, 8);
            f.DebugFreezeCoopGrow(9, 0.5f);
            Frame("B6_好感_增长_最小宽度", 80);
            f.DebugClearGrow();

            f.DebugSetup(OverlayForm.PAGE_STAT, true);
            f.Size = new System.Drawing.Size(432, 520);
            Pump(400);
            f.DebugStatGrow(2, 9);
            f.DebugFreezeStatGrow(2, 0.5f);
            Frame("A6_五维_增长_最小宽度", 80);
            f.DebugClearGrow();
            f.Close();
        }

        /// <summary>
        /// 日常页自检：开出窗口，不碰真鼠标，用内部导航走一遍「列表 → 详情 → 返回」，
        /// 顺便把每个分类的行数打出来，确认数据和状态机都对得上。
        /// </summary>
        private static void RunDailyTest(string dir)
        {
            var sb = new System.Text.StringBuilder();
            sb.AppendLine("=== 日常页自检 ===");
            foreach (var t in DailyData.All)
            {
                int secs = 0, tabs = 0;
                foreach (var c in t.Chapters)
                    foreach (var s in c.Secs) { secs++; tabs += s.Tables.Length; }
                sb.AppendLine($"  {t.Name,-6} 章节 {t.Chapters.Length,2} 小节 {secs,2} 表 {tabs,2} " +
                              $"数据行 {DailyData.CountRows(t),3}  来源 {t.Source}");
            }

            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(600);
            f.DebugSetup(OverlayForm.PAGE_DAILY, true);
            Pump(300);

            sb.AppendLine("初始  " + f.DebugDailyState());
            f.DebugNav(1);                       // 下
            f.DebugNav(1);                       // 下
            sb.AppendLine("下两格 " + f.DebugDailyState());
            f.DebugNav(4);                       // 确认
            Pump(200);
            sb.AppendLine("确认  " + f.DebugDailyState());
            f.DebugNav(1);                       // 详情里下滚
            Pump(100);
            sb.AppendLine("滚动  " + f.DebugDailyState());
            f.DebugNav(5);                       // 返回
            Pump(200);
            sb.AppendLine("返回  " + f.DebugDailyState());
            f.Close();

            string path = Path.Combine(dir, "dailytest.txt");
            try { File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false)); } catch { }
            Console.WriteLine(sb.ToString());
        }

        /// <summary>
        /// 「卡」判定自检：不开窗口，逐档打印「本级门槛 / 上一档活动最多能拿」，
        /// 挂「卡」的档位一眼能数出来。口径：把你带到这一级的那次活动（rank-1 → rank）拿满，
        /// 仍够不到这一级开下一次活动的门槛。
        /// </summary>
        private static void RunGateDump(string dir)
        {
            var sb = new System.Text.StringBuilder();
            int stuckCount = 0, known = 0;
            foreach (var kv in GameTables.Coops)
            {
                int cid = kv.Key;
                for (int r = 1; r <= 9; r++)
                {
                    int prev = CoopGate.NextMax(cid, r - 1);   // r = 1 时必然是 0
                    var need = GameTables.Requirement(cid, r);
                    bool stuck = CoopGate.Stuck(cid, r, need.Need);
                    if (prev > 0 && need.Need.HasValue) known++;
                    if (stuck) stuckCount++;
                    sb.AppendLine($"{cid}\t{kv.Value.Name}\tR{r}\t门槛={NeedText(cid, r)}\t" +
                                  $"上一档最多={(prev > 0 ? prev.ToString() : "?")}\t{(stuck ? "卡" : "")}");
                }
            }
            sb.AppendLine($"可比档位 {known} 个，其中挂「卡」{stuckCount} 个");
            string path = Path.Combine(dir, "gatedump.txt");
            try { File.WriteAllText(path, sb.ToString(), new System.Text.UTF8Encoding(false)); } catch { }
            Console.WriteLine(sb.ToString());
        }

        private static string NeedText(int cid, int rank)
        {
            var need = GameTables.Requirement(cid, rank);
            if (need.Need.HasValue) return need.Need.Value.ToString();
            return string.IsNullOrEmpty(need.Extra) ? "-" : need.Extra;
        }

        private static void RunShot(string dir)
        {
            string outDir = Path.Combine(dir, "shots");
            try { Directory.CreateDirectory(outDir); } catch { }

            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(2200);                        // 等第一轮数据
            if (!f.HasData)                    // 游戏没开：灌演示数据，保证截图能看出排版
            {
                f.DebugDemoData();
                Pump(300);
            }

            var pages = new[] { (OverlayForm.PAGE_STAT, "1_五维"), (OverlayForm.PAGE_COOP, "2_好感"),
                                (OverlayForm.PAGE_KEY, "3_关键"), (OverlayForm.PAGE_DAILY, "2p_日常"),
                                (OverlayForm.PAGE_LOG, "4_日志"), (OverlayForm.PAGE_SET, "5_设置") };
            foreach (var (page, name) in pages)
            {
                f.DebugSetup(page, true);
                f.Location = new System.Drawing.Point(40, 40);
                Pump(700);
                f.ShotTo(Path.Combine(outDir, name + ".png"));
            }

            // 好感页滚到底：已满级的金块 + 塔罗名 + 「已满级」状态都要经得起看
            f.DebugSetup(OverlayForm.PAGE_COOP, true);
            f.DebugCoopPageScroll(9999);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2k_好感_已满级.png"));

            // 最窄窗口下的同一条：塔罗名 + MAX + 已满级 三样挤在一行，最容易裁字
            f.Size = new System.Drawing.Size(432, 660);
            Pump(400);
            f.DebugCoopPageScroll(9999);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2l_好感_已满级_最小宽度.png"));
            f.Size = new System.Drawing.Size(600, 660);
            Pump(300);

            // 键盘一路向上：光标停在第一行时，上面的「♪ 换算」提示条不能被列表顶掉
            Console.WriteLine("[selftest] 上移前 " + f.DebugNavState());
            for (int i = 0; i < 40; i++) f.DebugNav(0);
            Console.WriteLine("[selftest] 上移后 " + f.DebugNavState());
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2m_好感_上移到底.png"));

            // 「卡」徽章：下一次怎么选都升不了级的角色，右下角红牌要看得清、又不压进度条
            f.DebugStopWorker();               // 停掉 5s 扫描，否则演示数据下一拍就被真存档刷掉
            f.DebugCardDemo();
            f.DebugSetup(OverlayForm.PAGE_COOP, true);
            f.DebugCoopPageScroll(0);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2n_好感_卡.png"));

            // 最窄窗口：右侧要同时塞下 0/42、进度条、「卡」，最容易叠在一起
            f.Size = new System.Drawing.Size(432, 660);
            Pump(400);
            f.DebugCoopPageScroll(0);
            Pump(200);
            f.ShotTo(Path.Combine(outDir, "2o_好感_卡_最小宽度.png"));
            f.Size = new System.Drawing.Size(600, 660);
            Pump(300);
            f.DebugDemoData();                 // 后面的日历/日志只认演示数据，换回来
            Pump(300);

            // 日志超出一屏：自绘滚动条应出现在右侧，并且已经滚到底
            f.DebugSetup(OverlayForm.PAGE_LOG, true);
            f.DebugFillLog(60);
            Pump(300);
            var ls = f.DebugLogScroll();
            Console.WriteLine($"[selftest] 日志 offset={ls.Offset} contentH={ls.ContentH} viewH={ls.ViewH}");
            f.ShotTo(Path.Combine(outDir, "4b_日志_滚动.png"));

            // 设置页拉高：快捷键 + 小键盘导航两块要一起入镜，别被折叠在滚动条下面
            f.DebugSetup(OverlayForm.PAGE_SET, true);
            f.Size = new System.Drawing.Size(600, 800);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "5b_设置_快捷键.png"));

            // 滚到中段：确认内容跟着上移、滑块滑到中间（自绘滚动条的位置换算）
            f.Size = new System.Drawing.Size(600, 660);
            f.DebugScrollSettings(0);
            Pump(150);
            int rolled = f.DebugWheelSettings();
            Console.WriteLine("[selftest] 滚轮一格后 offset = " + rolled);
            f.DebugScrollSettings(320);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "5d_设置_滚动.png"));
            f.DebugScrollSettings(0);

            // 最小宽度：动画两行（滑块 + 秒数、8 色块 + 自定义）最容易挤，单独留一张
            f.Size = new System.Drawing.Size(432, 660);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "5c_设置_最小宽度.png"));

            // 日常页：七个分类各截一张，确认表格排版（列宽 / 折行 / 分组带）
            f.DebugSetup(OverlayForm.PAGE_DAILY, true);
            f.DebugDailyOpen(-1);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2n_日常_列表.png"));
            f.DebugDailyOpen(0);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2q_日常_书籍.png"));
            f.DebugDailyOpen(1);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2v_日常_游戏.png"));
            f.DebugDailyOpen(2);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2w_日常_DVD.png"));
            f.DebugDailyOpen(3);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2r_日常_以物易物.png"));
            f.DebugDailyOpen(4);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2x_日常_限定商品.png"));
            f.DebugDailyOpen(4, 420);                  // 往下滚，看 春/夏/怪盗团人气时 分组带
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2x2_日常_限定商品_春.png"));
            f.DebugDailyOpen(5);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2y_日常_填字游戏.png"));
            f.DebugDailyOpen(6);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2u_日常_锻炼.png"));
            f.DebugDailyOpen(7);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2z_日常_印象空间解锁.png"));
            f.DebugDailyOpen(8);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2m_日常_印象空间支线.png"));
            f.DebugDailyOpen(8, 560);                  // 往下滚：看分级 / 多行触发条件 / 认知者们之路
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2m2_日常_印象空间支线_下半.png"));

            // 长列表滚到底：确认 MaxScroll 跟着内容走、最后一条能完整看见
            f.DebugDailyOpen(0);
            Pump(200);
            for (int i = 0; i < 90; i++) f.DebugNav(1);
            Pump(300);
            f.ShotTo(Path.Combine(outDir, "2t_日常_书籍_滚动到底.png"));
            Console.WriteLine("[selftest] 日常 " + f.DebugDailyState());

            f.DebugDailyOpen(-1);
            Pump(200);

            // 最小宽度：右侧「N 条」和箭头最容易压到分类名
            f.Size = new System.Drawing.Size(432, 520);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2s_日常_最小宽度.png"));
            f.DebugDailyOpen(3);                       // 最宽的六列表格，最小宽度下也得能看
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2s2_日常_以物易物_最小宽度.png"));
            f.DebugDailyOpen(8);                       // 五列 + 长触发条件，最小宽度最吃紧
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2s3_日常_印象空间支线_最小宽度.png"));
            f.DebugDailyOpen(7);                       // 七列表格，最小宽度最挤
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2s4_日常_印象空间解锁_最小宽度.png"));
            f.DebugDailyOpen(-1);
            Pump(200);
            f.Size = new System.Drawing.Size(600, 660);
            Pump(300);

            // 日历三种形态：月视图（格子自动换行）/ 日详情弹层 / 整页日视图
            // 先停掉数据线程和 10 秒心跳：否则真游戏的日期/状态行会把手喂的日期和文案冲掉
            f.DebugStopWorker();
            f.DebugSetup(OverlayForm.PAGE_CAL, true);
            f.DebugCalendar(0, 6, 21);
            f.DebugSetFollow(true);            // DebugCalendar 会关掉跟随，截图要拍跟随态
            f.DebugSetStatus("内存实时 · 每 5s · " + DateTime.Now.ToString("HH:mm:ss"));
            f.Location = new System.Drawing.Point(40, 40);
            Pump(700);
            f.ShotTo(Path.Combine(outDir, "3_日历_月.png"));

            f.DebugCalendar(2, 6, 21);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "3b_日历_日详情.png"));

            f.DebugCalendar(1, 6, 21);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "3c_日历_日视图.png"));

            f.DebugCalendar(2, 6, 23);        // 一天 7 条，看大字下会不会溢出
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3d_日历_日详情_多条.png"));

            f.DebugCalendar(1, 6, 23);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3e_日历_日视图_多条.png"));

            // 周期事件：挑一个周日 + 每月含 2 的日子 + 以物易物兑换期内，三组都能看到东西
            f.DebugCalendar(1, 10, 2);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3j_日历_日视图_周期事件.png"));
            f.DebugCalendar(2, 10, 2);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3k_日历_日详情_周期事件.png"));

            // 手动翻走 + 游戏已经过日子：顶部要写清「已暂停跟随（游戏 6/21）」
            f.DebugStopWorker();               // 游戏在跑时也要拍出确定画面
            f.DebugSetup(OverlayForm.PAGE_CAL, true);
            f.DebugCalendar(0, 6, 1);          // 先回到月视图
            f.DebugDateTick(81, 5);            // 游戏内 2016-06-21
            f.DebugCalendarPress("prev");      // 翻到 5 月 → 暂停跟随
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "3g_日历_暂停跟随.png"));

            // 攻略弹层：五维门槛（2 倍字）/ 好感能力表（1.5 倍字）
            f.DebugDetail(0, 3);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "1b_五维_解锁项.png"));

            f.DebugDetail(1, 2);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2b_好感_能力表.png"));

            f.DebugDetail(1, 8);      // 长描述，看 1.5 倍字下折行是否正常
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2c_好感_能力表_长文本.png"));

            // 礼物页：看「能力 / 礼物」两页签、+50 徽章、字级是否与能力页一致
            f.DebugCoopDetail(7, 6, 1);      // 高卷杏，六件礼物
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2d_好感_礼物.png"));

            f.DebugCoopDetail(17, 8, 1);     // 织田信也，七件礼物 + 长店名
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2e_好感_礼物_多件.png"));

            f.DebugCoopDetail(7, 6, 0);      // 切回能力页，确认页签状态跟着变
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2f_好感_切回能力页.png"));

            f.DebugCoopDetail(2, 4, 1);      // 摩尔加纳：没有礼物记录，看空态文案
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "2g_好感_礼物_空态.png"));

            // 最小尺寸下页签会不会把标题挤没（DebugCoopDetail 会复原尺寸，所以先开再缩）
            f.DebugCoopDetail(12, 5, 1);
            f.Size = new System.Drawing.Size(432, 470);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2h_好感_礼物_最小宽度.png"));

            // 恋爱线标记：武见妙（三个前置条件 + Rank 8 的确认项都看得到）
            f.DebugCoopDetail(14, 8, 0);
            f.Size = new System.Drawing.Size(600, 760);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2i_好感_恋爱标记.png"));

            // 恋爱线标记：大宅一子（三段式确认），拉高看 Rank 8 那条
            f.DebugCoopDetail(16, 9, 0);
            f.Size = new System.Drawing.Size(600, 760);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "2j_好感_恋爱标记_大宅一子.png"));

            // 关键页：滚到下半部分看分组切换
            f.DebugSetup(OverlayForm.PAGE_KEY, true);
            f.DebugKeyScroll(520);
            f.Location = new System.Drawing.Point(40, 40);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3a_关键_滚动.png"));

            // 关键页：滚到「交涉 · 金钱」整组，检查太阳的死线与武见妙的打折行
            f.DebugSetup(OverlayForm.PAGE_KEY, true);
            f.DebugKeyScroll(760);
            f.Location = new System.Drawing.Point(40, 40);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3a2_关键_交涉.png"));

            // 关键页：滚到底看「挑战 · 汉堡」组的五维徽章
            f.DebugSetup(OverlayForm.PAGE_KEY, true);
            f.DebugKeyScroll(int.MaxValue);
            f.Location = new System.Drawing.Point(40, 40);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3h_关键_汉堡.png"));

            // 关键页：最小宽度下标题 / 截止标签 / R 徽章会不会打架
            f.DebugSetup(OverlayForm.PAGE_KEY, true);
            f.DebugKeyScroll(0);
            f.Size = new System.Drawing.Size(432, 520);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "3b_关键_最小宽度.png"));

            // 关键页：最小宽度 + 滚到底，看三枚五维徽章会不会吃掉描述
            f.DebugSetup(OverlayForm.PAGE_KEY, true);
            f.Size = new System.Drawing.Size(432, 520);
            f.DebugKeyScroll(int.MaxValue);
            Pump(400);
            f.ShotTo(Path.Combine(outDir, "3i_关键_汉堡_最小宽度.png"));

            // 选日浮层：看月份文字有没有被 ‹ › 按钮压住
            f.DebugSetup(OverlayForm.PAGE_CAL, true);
            f.DebugCalendar(3, 6, 21);
            f.Location = new System.Drawing.Point(40, 40);
            Pump(500);
            f.ShotTo(Path.Combine(outDir, "3f_日历_选日.png"));

            f.DebugSetup(OverlayForm.PAGE_STAT, false);
            f.Location = new System.Drawing.Point(40, 40);
            Pump(600);
            f.ShotTo(Path.Combine(outDir, "0_收起.png"));

            Log.W("自检截图完成 → " + outDir);
            f.DebugExit();
            Application.Exit();
        }

        /// <summary>画质对照实验：同一帧分别用 100% 不透明 / 90% 不透明 / 强挂 LAYERED 抓桌面真实像素。</summary>
        private static void RunGrab(string dir)
        {
            var f = new OverlayForm();
            f.Location = new System.Drawing.Point(40, 40);
            f.Show();
            Pump(1800);

            f.DebugForceTheme(System.Drawing.Color.FromArgb(18, 22, 28),
                              System.Drawing.Color.FromArgb(226, 233, 242),
                              System.Drawing.Color.FromArgb(240, 196, 96));
            f.DebugSetup(OverlayForm.PAGE_LOG, true);                 // 设置页文字最多，最能看出是否发虚
            f.Location = new System.Drawing.Point(40, 40);
            Pump(900);

            f.DebugSetOpacity(1.0);
            Pump(400);
            f.ShotScreenTo(Path.Combine(dir, "_grab_a_op100.png"));

            f.DebugSetOpacity(0.90);
            Pump(400);
            f.ShotScreenTo(Path.Combine(dir, "_grab_b_op090.png"));

            f.DebugSetOpacity(1.0);
            f.DebugAddLayered();                   // 模拟「鼠标穿透」态
            Pump(400);
            f.ShotScreenTo(Path.Combine(dir, "_grab_c_layered.png"));

            Log.W("画质对照完成 → " + dir);
            f.DebugExit();
            Application.Exit();
        }

        private static void Pump(int ms)
        {
            int step = 30;
            for (int t = 0; t < ms; t += step)
            {
                Application.DoEvents();
                Thread.Sleep(step);
            }
        }

    }
}
