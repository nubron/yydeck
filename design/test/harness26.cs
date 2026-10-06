// v26 할 일 목록 그리기 회귀 하네스(그림 고정·여름 그림 잘림·호버 깜빡임).
// 쓰는 법: harness26.exe <YYDeck exe 경로> <로그 파일> [스크린샷 폴더]
// - 사용자 설정은 건드리지 않는다: design\test\data\ 에 config.json/state.json 복사본을 두고 그 경로로 DeckForm을 만든다.
// - 실제 키 입력·커서 이동 없이 메시지 전송·리플렉션으로만 조작한다. 창은 DWM 클로킹(안 보임)+클릭 통과로 두고, 클로킹이 안 되면 화면 밖(-6000).
// - 화면 픽셀은 목록 창 DC에서 BitBlt로 읽는다(다시 그리게 하지 않음). 스크린샷은 PrintWindow(PW_RENDERFULLCONTENT).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;

static class H
{
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetWindowDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("gdi32.dll")] static extern int GetClipBox(IntPtr dc, out RECT r);
    [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr h, IntPtr rc, IntPtr rgn, uint flags);
    [DllImport("user32.dll")] static extern bool SystemParametersInfo(int act, int p, out int v, int w);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Assembly asm;
    static Type deckT, todoT, decorT;
    static Form form;
    static ListBox list;
    static StreamWriter log;
    static Mon mon;
    static int fails;

    static void L(string s) { log.WriteLine(s); log.Flush(); }
    static object Get(object o, string n) { return (o is Type ? (Type)o : o.GetType()).GetField(n, BF).GetValue(o is Type ? null : o); }
    static void Set(object o, string n, object v) { (o is Type ? (Type)o : o.GetType()).GetField(n, BF).SetValue(o is Type ? null : o, v); }
    static object Call(object o, string n, params object[] a)
    {
        Type t = o is Type ? (Type)o : o.GetType();
        foreach (MethodInfo m in t.GetMethods(BF)) if (m.Name == n && m.GetParameters().Length == a.Length) return m.Invoke(o is Type ? null : o, a);
        throw new MissingMethodException(t.Name + "." + n);
    }
    static void Pump(int ms)
    {
        DateTime end = DateTime.Now.AddMilliseconds(ms);
        do { Application.DoEvents(); Thread.Sleep(5); } while (DateTime.Now < end);
        Application.DoEvents();
    }

    [STAThread]
    static int Main(string[] args)
    {
        string exe = Path.GetFullPath(args[0]);
        log = new StreamWriter(args[1], false, new UTF8Encoding(false));
        string shots = args.Length > 2 ? args[2] : null;
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { L("EXCEPTION " + e.Exception); log.Close(); Environment.Exit(3); };
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { L("EXCEPTION " + e.ExceptionObject); log.Close(); Environment.Exit(3); };
        new Thread(delegate () { Thread.Sleep(240000); L("TIMEOUT"); log.Close(); Environment.Exit(9); }) { IsBackground = true }.Start();
        try { Run(exe, shots); }
        catch (Exception ex) { L("EXCEPTION " + ex); fails++; }
        L("paint/print messages to list during captures: " + printPaints + (printPaints == 0 ? " (captures did not repaint)" : " CAPTURE REPAINTS"));
        L(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
        log.Close();
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }

    static void Run(string exe, string shots)
    {
        string here = Path.GetDirectoryName(Application.ExecutablePath), root = Path.GetFullPath(Path.Combine(here, @"..\.."));
        string data = Path.Combine(here, "data");
        Directory.CreateDirectory(data);
        foreach (string f in new[] { "config.json", "state.json" })
            if (!File.Exists(Path.Combine(data, f))) File.Copy(Path.Combine(root, f), Path.Combine(data, f));
        if (File.Exists(Path.Combine(data, "schedule.json"))) File.Delete(Path.Combine(data, "schedule.json"));

        asm = Assembly.LoadFrom(exe);
        deckT = asm.GetType("DeckForm"); todoT = asm.GetType("Todo"); decorT = asm.GetType("Decor");
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));
        int smooth; SystemParametersInfo(0x1006, 0, out smooth, 0); // SPI_GETLISTBOXSMOOTHSCROLLING
        L("SPI_GETLISTBOXSMOOTHSCROLLING = " + smooth);

        form = (Form)Activator.CreateInstance(deckT, BF, null, new object[] { Path.Combine(data, "config.json") }, null);
        form.Show();
        Pump(200);
        SetWindowPos(form.Handle, IntPtr.Zero, -6000, 100, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE|NOZORDER|NOACTIVATE
        Pump(100);
        // 측정용: 클로킹이 확인되면 화면 안(주 모니터 왼쪽 위)으로 옮긴다. 확인 안 되면 화면 밖 그대로(픽셀 검사는 실패로 나온다)
        int one = 1, cloaked = 0;
        DwmSetWindowAttribute(form.Handle, 13, ref one, 4); // DWMWA_CLOAK
        DwmGetWindowAttribute(form.Handle, 14, out cloaked, 4); // DWMWA_CLOAKED
        SetWindowLong(form.Handle, -20, GetWindowLong(form.Handle, -20) | 0x20); // WS_EX_TRANSPARENT(클릭 통과)
        L("cloaked " + cloaked);
        if (cloaked != 0) { SetWindowPos(form.Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0004 | 0x0010); Pump(100); }
        list = (ListBox)Get(form, "scheduleList");
        L("list client " + list.ClientSize + " itemHeight " + list.ItemHeight + " PictureAt " + PicAt());
        mon = new Mon();
        mon.AssignHandle(list.Handle);

        PictureEdges();
        Theme("summer", false, new DateTime(2026, 7, 15));
        Fill(9);
        ScrollPaths("summer-light");
        Theme("winter", true, new DateTime(2026, 1, 15));
        Fill(9);
        ScrollPaths("ski-dark");
        HoverTest("summer-light", "summer", false, new DateTime(2026, 7, 15));
        HoverTest("default-light", "default", false, new DateTime(2026, 7, 15));
        if (shots != null) Screens(shots);
        mon.ReleaseHandle();
    }

    static Point PicAt() { return (Point)list.GetType().GetProperty("PictureAt").GetValue(list, null); }
    static Bitmap Pic() { return (Bitmap)Get(list, "Picture"); }

    // 목록 그림 비트맵의 가장자리(0행·83행·0열·83열)에 칠해진 픽셀 수. 0이 아니면 그 쪽이 비트맵 경계에서 잘렸을 수 있다.
    static void PictureEdges()
    {
        string[] names = { "", "spring", "summer", "autumn", "xmas", "ski" };
        for (int kind = 1; kind <= 5; kind++)
            foreach (bool dark in new[] { false, true })
            {
                Set(decorT, "Kind", kind); Set(decorT, "Dark", dark);
                using (var b = (Bitmap)Call(decorT, "ListPicture"))
                {
                    int top = 0, bottom = 0, left = 0, right = 0, minY = 99, maxY = -1, minX = 99, maxX = -1;
                    for (int y = 0; y < b.Height; y++)
                        for (int x = 0; x < b.Width; x++)
                            if (b.GetPixel(x, y).A > 24)
                            {
                                if (y == 0) top++; if (y == b.Height - 1) bottom++; if (x == 0) left++; if (x == b.Width - 1) right++;
                                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y); minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                            }
                    L(string.Format("picture {0,-6} {1,-5} {2}x{3} ink x {4}..{5} y {6}..{7}  edge px top {8} bottom {9} left {10} right {11}",
                        names[kind], dark ? "dark" : "light", b.Width, b.Height, minX, maxX, minY, maxY, top, bottom, left, right));
                }
            }
    }

    static void Theme(string choice, bool dark, DateTime day)
    {
        Set(deckT, "Now", (Func<DateTime>)delegate { return day.AddHours(10); });
        Set(form, "themeChoice", choice);
        Set(form, "decorOn", true);
        Call(form, "ApplyTheme", dark);
        form.Refresh();
        Pump(50);
        Point at = PicAt(); Bitmap p = Pic();
        L("theme " + choice + (dark ? " dark " : " light ") + day.ToString("MM-dd") + "  picture " + (p == null ? "none" : p.Size + " at " + at +
            " bottom " + (at.Y + p.Height) + " / client " + list.ClientSize.Height + (at.Y + p.Height <= list.ClientSize.Height && at.Y >= 0 ? " fits" : " CUT")));
    }

    static readonly string[] Texts = { "보고서 초안", "점심 · 팀 점심", "메일 회신", "주간 회의 준비", "자료 검토", "저녁 · 운동", "견적서 확인", "출장 정리", "일정 공유", "회의록" };
    static void Fill(int n)
    {
        var sched = (IDictionary)Get(form, "schedule");
        string key = (string)Call(form, "SelectedKey");
        var items = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(todoT));
        for (int i = 0; i < n; i++)
        {
            object t = Activator.CreateInstance(todoT);
            todoT.GetField("text").SetValue(t, Texts[i % Texts.Length]);
            items.Add(t);
        }
        sched[key] = items;
        Call(form, "ShowSchedule");
        list.SelectedIndex = -1;
        list.Refresh();
        Pump(50);
    }

    // ---- 화면 읽기 ----
    // 목록 클라이언트 픽셀: 창 DC에서 BitBlt(다시 그리게 하지 않음). 화면 밖 창은 읽히지 않아서 측정하는 동안만
    // 창을 DWM 클로킹(DWMWA_CLOAK, 사용자에게 안 보임) + 클릭 통과 상태로 화면 안에 둔다. PrintWindow는 다시 그려 버려 측정에 못 쓴다.
    public static int printPaints;
    static int[] GrabClient(out int w, out int h)
    {
        w = list.ClientSize.Width; h = list.ClientSize.Height;
        return Blt(GetDC(list.Handle), w, h);
    }
    static int[] GrabWindow()
    {
        RECT r; GetWindowRect(list.Handle, out r);
        return Blt(GetWindowDC(list.Handle), r.R - r.L, r.B - r.T);
    }
    static int[] Blt(IntPtr src, int w, int h)
    {
        mon.printing = true;
        try
        {
            using (var b = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                using (Graphics g = Graphics.FromImage(b))
                {
                    IntPtr dst = g.GetHdc();
                    BitBlt(dst, 0, 0, w, h, src, 0, 0, 0x00CC0020);
                    g.ReleaseHdc(dst);
                }
                return Pixels(b);
            }
        }
        finally { ReleaseDC(list.Handle, src); mon.printing = false; }
    }
    static int[] Pixels(Bitmap b)
    {
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        var px = new int[b.Width * b.Height];
        Marshal.Copy(d.Scan0, px, 0, px.Length);
        b.UnlockBits(d);
        for (int i = 0; i < px.Length; i++) px[i] &= 0xFFFFFF;
        return px;
    }

    // ---- 그림 고정 검사: 그림 사각형 안에서 기준(맨 위·선택 없음)과 다른 픽셀 수. 선택·호버 행은 그림을 덮으므로 뺀다 ----
    static int[] refPic; static int refW;
    static void TakeRef()
    {
        int w, h;
        list.TopIndex = 0; list.SelectedIndex = -1; Set(form, "hoverRow", -1);
        list.Refresh(); Pump(30);
        refPic = GrabClient(out w, out h); refW = w;
        int distinct = new HashSet<int>(refPic).Count;
        L("  ref capture " + w + "x" + h + " distinct colors " + distinct + (distinct < 3 ? "  CAPTURE BROKEN" : ""));
        if (distinct < 3) fails++;
    }
    static int oldSelRow = -1; // 동작 전 화면에서 선택 칠이 있던 줄(화면 줄 번호). 다시 그리기 전에는 옛 선택이 남아 있어도 정상
    static int PicDiff(string where)
    {
        int w, h;
        int[] now = GrabClient(out w, out h);
        if (w != refW) return -1;
        Point at = PicAt(); Bitmap p = Pic();
        int top = list.TopIndex, sel = list.SelectedIndex, hover = (int)Get(form, "hoverRow"), n = 0;
        for (int y = Math.Max(0, at.Y); y < Math.Min(h, at.Y + p.Height); y++)
        {
            int row = top + y / list.ItemHeight;
            if (row == sel || row == hover || (where != "settled" && y / list.ItemHeight == oldSelRow)) continue;
            for (int x = Math.Max(0, at.X); x < Math.Min(w, at.X + p.Width); x++)
                if (now[y * w + x] != refPic[y * w + x]) n++;
        }
        return n;
    }
    // 지금 화면(스크롤 막대 포함)이 전체를 새로 그린 결과와 같은지(남은 찌꺼기 픽셀 수)
    static int Stale()
    {
        int[] a = GrabWindow();
        RedrawWindow(list.Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0400 | 0x0100 | 0x0080);
        int[] b = GrabWindow();
        int n = 0;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) n++;
        return n;
    }

    // 한 동작: 메시지 처리 중 WM_PAINT가 올 때마다(부드러운 스크롤의 중간 화면), 메시지가 돌아온 직후, 메시지 루프를 돈 뒤 그림이 기준과 같은지 본다.
    static void Step(string name, Action act)
    {
        int top0 = list.TopIndex;
        oldSelRow = list.SelectedIndex < 0 ? -1 : list.SelectedIndex - top0;
        mon.Begin();
        act();
        int after = PicDiff("after");
        mon.End();
        Pump(150);
        int settled = PicDiff("settled"), stale = Stale();
        bool ok = mon.MaxDiff == 0 && after == 0 && settled == 0 && stale == 0;
        if (!ok) fails++;
        L(string.Format("  {0,-34} top {1}->{2} sel {3,2}  nestedPaint {4,2} (bad {5,2}, max diff {6,5})  afterReturn diff {7,5}  settled diff {8,5}  stale {9,5}  {10}",
            name, top0, list.TopIndex, list.SelectedIndex, mon.Paints, mon.BadPaints, mon.MaxDiff, after, settled, stale, ok ? "OK" : "FAIL"));
        if (!ok) L("      messages: " + mon.Seq);
    }

    static IntPtr LP(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
    static IntPtr ScreenLP(int x, int y) { Point p = list.PointToScreen(new Point(x, y)); return (IntPtr)(((p.Y & 0xFFFF) << 16) | (p.X & 0xFFFF)); }
    static void Wheel(int delta) { SendMessage(list.Handle, 0x20A, (IntPtr)(delta << 16), ScreenLP(60, 40)); }
    static void VScroll(int code, int pos) { SendMessage(list.Handle, 0x115, (IntPtr)((pos << 16) | code), IntPtr.Zero); }
    static void Key(int vk) { SendMessage(list.Handle, 0x100, (IntPtr)vk, (IntPtr)1); SendMessage(list.Handle, 0x101, (IntPtr)vk, (IntPtr)unchecked((int)0xC0000001)); }

    static void ScrollPaths(string name)
    {
        TakeRef();
        L("scroll paths " + name + " (items " + list.Items.Count + ")");
        Step("wheel down", delegate { Wheel(-120); });
        Step("wheel down", delegate { Wheel(-120); });
        Step("wheel up", delegate { Wheel(120); });
        Step("vscroll SB_TOP", delegate { VScroll(6, 0); });
        Step("vscroll SB_LINEDOWN", delegate { VScroll(1, 0); });
        Step("vscroll SB_PAGEDOWN", delegate { VScroll(3, 0); });
        Step("vscroll SB_LINEUP", delegate { VScroll(0, 0); });
        for (int p = 0; p <= 5; p++) { int q = p; Step("vscroll SB_THUMBTRACK " + q, delegate { VScroll(5, q); }); }
        Step("vscroll SB_THUMBPOSITION 2", delegate { VScroll(4, 2); });
        Step("vscroll SB_ENDSCROLL", delegate { VScroll(8, 0); });
        Step("vscroll SB_BOTTOM", delegate { VScroll(7, 0); });
        Step("TopIndex = 1", delegate { list.TopIndex = 1; });
        Step("key HOME", delegate { Key(0x24); });
        for (int i = 0; i < 6; i++) Step("key DOWN", delegate { Key(0x28); });
        Step("key END", delegate { Key(0x23); });
        Step("key PRIOR", delegate { Key(0x21); });
        Step("SelectedIndex = -1", delegate { list.SelectedIndex = -1; });
        Step("SelectTodo(last) (수정 저장 후)", delegate { list.TopIndex = 0; Call(form, "SelectTodo", list.Items[list.Items.Count - 1]); });
        Step("add item (AddSchedule)", delegate
        {
            ((TextBox)Get(form, "scheduleInput")).Text = "추가 항목";
            Call(form, "AddSchedule");
        });
        Step("SelectTodo(added)", delegate { Call(form, "SelectTodo", list.Items[list.Items.Count - 1]); });
        Step("SelectedIndex = -1", delegate { list.SelectedIndex = -1; });
        Step("checkbox click at bottom (Toggle)", delegate
        {
            VScroll(7, 0);
            SendMessage(list.Handle, 0x201, (IntPtr)1, LP(12, 28 + 14));
            SendMessage(list.Handle, 0x202, IntPtr.Zero, LP(12, 28 + 14));
        });
        Step("drag below list (auto scroll)", delegate
        {
            list.TopIndex = 0;
            SendMessage(list.Handle, 0x201, (IntPtr)1, LP(120, 3 * 28 + 10));
            for (int i = 0; i < 6; i++) { SendMessage(list.Handle, 0x200, (IntPtr)1, LP(120, list.ClientSize.Height + 30)); Pump(60); }
            SendMessage(list.Handle, 0x202, IntPtr.Zero, LP(120, list.ClientSize.Height + 30));
        });
        Step("SelectedIndex = -1", delegate { list.SelectedIndex = -1; });
        // 원래 상태로(항목 9개)
        Fill(9);
    }

    // ---- 호버 깜빡임: 줄을 다시 그리기 직전(반사된 WM_DRAWITEM이 목록에 도착한 순간) 화면의 그 줄이 이전 모습 그대로인지 ----
    static void HoverTest(string name, string choice, bool dark, DateTime day)
    {
        Theme(choice, dark, day);
        Fill(9);
        list.TopIndex = 0; list.SelectedIndex = -1; Set(form, "hoverRow", -1);
        list.Refresh(); Pump(50);
        L("hover " + name);
        HoverStep("move onto row 1", LP(100, 28 + 14), 0x200);
        HoverStep("move onto [x] of row 1", LP(list.ClientSize.Width - 12, 28 + 14), 0x200);
        HoverStep("move onto row 2", LP(100, 56 + 14), 0x200);
        HoverStep("mouse leave", IntPtr.Zero, 0x2A3);
    }
    static void HoverStep(string name, IntPtr lp, int msg)
    {
        int w, h;
        mon.prev = GrabClient(out w, out h); mon.prevW = w;
        mon.BeginHover();
        SendMessage(list.Handle, msg, IntPtr.Zero, lp);
        Pump(80);
        mon.End();
        bool ok = mon.RowCleared == 0;
        if (!ok) fails++;
        L(string.Format("  {0,-26} hoverRow {1,2}  WM_ERASEBKGND {2} (clip {3})  rows erased {4}  rows drawn {5}  rows seen blank before redraw {6}  {7}",
            name, Get(form, "hoverRow"), mon.Erases, mon.EraseClip, mon.ErasedPx, mon.Draws, mon.RowCleared, ok ? "OK" : "FAIL"));
    }

    // ---- 스크린샷 ----
    static void Screens(string dir)
    {
        Directory.CreateDirectory(dir);
        var themes = new[] {
            new { key = "spring", choice = "spring", day = new DateTime(2026, 4, 15) },
            new { key = "summer", choice = "summer", day = new DateTime(2026, 7, 15) },
            new { key = "autumn", choice = "autumn", day = new DateTime(2026, 10, 15) },
            new { key = "winter-xmas", choice = "winter", day = new DateTime(2026, 12, 15) },
            new { key = "winter-ski", choice = "winter", day = new DateTime(2027, 1, 15) } };
        var crops = new List<Bitmap>();
        var labels = new List<string>();
        foreach (var t in themes)
            foreach (bool dark in new[] { false, true })
            {
                Theme(t.choice, dark, t.day);
                Fill(9);
                Set(form, "hoverRow", -1);
                string[] states = { "top", "mid", "bottom" };
                for (int s = 0; s < 3; s++)
                {
                    if (s == 0) VScroll(6, 0);
                    if (s == 1) { VScroll(6, 0); Wheel(-120); if (list.TopIndex == 0) VScroll(1, 0); }
                    if (s == 2) VScroll(7, 0);
                    VScroll(8, 0);
                    Pump(80);
                    string file = Path.Combine(dir, t.key + "-" + (dark ? "dark" : "light") + "-" + states[s] + ".png");
                    using (Bitmap win = Print(form.Handle))
                    {
                        win.Save(file, ImageFormat.Png);
                        // 목록 상자(listFrame) 부분만 잘라 대조표에 쓴다
                        Control frame = list.Parent;
                        Point p = form.PointToClient(frame.PointToScreen(Point.Empty));
                        RECT wr; GetWindowRect(form.Handle, out wr);
                        Point c0 = form.PointToScreen(Point.Empty);
                        p.Offset(c0.X - wr.L, c0.Y - wr.T);
                        var crop = win.Clone(new Rectangle(p.X - 8, p.Y - 8, frame.Width + 16, frame.Height + 16), win.PixelFormat);
                        crops.Add(crop);
                        labels.Add(t.key + " " + (dark ? "dark" : "light") + " " + states[s] + " (top " + list.TopIndex + ")");
                    }
                    L("shot " + Path.GetFileName(file) + " TopIndex " + list.TopIndex);
                }
            }
        // 대조표: 테마마다 한 줄(맨 위 / 중간 / 맨 아래), 2배
        int cw = crops[0].Width * 2, ch = crops[0].Height * 2, lh = 18;
        using (var sheet = new Bitmap(cw * 3 + 40, (ch + lh + 10) * (crops.Count / 3) + 10))
        using (Graphics g = Graphics.FromImage(sheet))
        using (var font = new Font("Malgun Gothic", 9f))
        {
            g.Clear(Color.FromArgb(128, 128, 128));
            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
            g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
            for (int i = 0; i < crops.Count; i++)
            {
                int x = 10 + (i % 3) * (cw + 10), y = 10 + (i / 3) * (ch + lh + 10);
                g.DrawString(labels[i], font, Brushes.White, x, y);
                g.DrawImage(crops[i], new Rectangle(x, y + lh, cw, ch));
            }
            sheet.Save(Path.Combine(dir, "sheet-list-scroll.png"), ImageFormat.Png);
        }
        foreach (Bitmap b in crops) b.Dispose();
    }
    static Bitmap Print(IntPtr hwnd)
    {
        RECT r; GetWindowRect(hwnd, out r);
        var b = new Bitmap(r.R - r.L, r.B - r.T, PixelFormat.Format32bppRgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            IntPtr dc = g.GetHdc();
            PrintWindow(hwnd, dc, 2); // PW_RENDERFULLCONTENT
            g.ReleaseHdc(dc);
        }
        return b;
    }

    // ---- 목록 창 메시지 엿보기(TodoList보다 먼저 받는다) ----
    class Mon : NativeWindow
    {
        bool on, hover;
        public bool printing;
        public int Paints, BadPaints, MaxDiff, Erases, Draws, RowCleared, ErasedPx;
        public string EraseClip = "-";
        public int[] prev; public int prevW;
        public StringBuilder Seq = new StringBuilder();
        public void Begin() { on = true; hover = false; Paints = BadPaints = MaxDiff = 0; Seq.Length = 0; }
        public void BeginHover() { on = true; hover = true; Erases = Draws = RowCleared = ErasedPx = 0; EraseClip = "-"; }
        public void End() { on = false; }
        protected override void WndProc(ref Message m)
        {
            if (printing && (m.Msg == 0x0F || m.Msg == 0x317 || m.Msg == 0x318 || m.Msg == 0x202B)) printPaints++;
            if (printing) { base.WndProc(ref m); return; }
            if (on && !hover && m.Msg != 0x18E && m.Msg != 0x188 && m.Msg != 0x18B && m.Msg != 0x84 && m.Msg != 0x20) Seq.Append(m.Msg.ToString("X")).Append(' ');
            if (on && !hover && m.Msg == 0x0F) // WM_PAINT: 칠하기 직전 화면(스크롤로 밀린 상태가 보이는지)
            {
                Paints++;
                int d = PicDiff("paint");
                if (d != 0) { BadPaints++; MaxDiff = Math.Max(MaxDiff, d); }
            }
            if (on && hover && m.Msg == 0x202B) // 반사된 WM_DRAWITEM: 이 줄을 그리기 직전
            {
                Draws++;
                int off = IntPtr.Size == 8 ? 40 : 28; // DRAWITEMSTRUCT.rcItem
                var rc = Rectangle.FromLTRB(Marshal.ReadInt32(m.LParam, off), Marshal.ReadInt32(m.LParam, off + 4), Marshal.ReadInt32(m.LParam, off + 8), Marshal.ReadInt32(m.LParam, off + 12));
                if (Changed(prev, rc) > 0) RowCleared++;
            }
            int[] before = null;
            if (on && hover && m.Msg == 0x14)
            {
                Erases++;
                RECT r; GetClipBox(m.WParam, out r);
                EraseClip = r.L + "," + r.T + "-" + r.R + "," + r.B;
                int w, h; before = GrabClient(out w, out h);
            }
            base.WndProc(ref m);
            if (before != null) ErasedPx += Changed(before, new Rectangle(0, 0, list.ClientSize.Width, (list.Items.Count - list.TopIndex) * list.ItemHeight)); // 바탕 지우기가 행 픽셀을 바꿨는지
        }
        // 사각형(행) 안에서 기준 화면과 달라진 픽셀 수. 다시 그리기 전이므로 0이어야 깜빡임이 없다
        int Changed(int[] basis, Rectangle rc)
        {
            int w, h;
            int[] now = GrabClient(out w, out h);
            if (w != prevW) return -1;
            rc.Intersect(new Rectangle(0, 0, w, h));
            int n = 0;
            for (int y = rc.Top; y < rc.Bottom; y++)
                for (int x = rc.Left; x < rc.Right; x++) if (now[y * w + x] != basis[y * w + x]) n++;
            return n;
        }
    }
}
