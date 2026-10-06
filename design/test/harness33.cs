// v27 할 일을 다른 날로 옮기기(끌어다 놓기·우클릭 [다른 날로 옮기기]) 하네스.
// 쓰는 법: harness33.exe <YYDeck exe 경로> <로그 파일> [스크린샷 폴더]
// - 사용자 설정은 건드리지 않는다: design\test\data33\ 에 config.json(data\ 복사본), 테스트용 state.json(화면 밖, 주 보기, 달력 펼침), 테스트 일정 schedule.json을 매번 새로 쓴다.
// - 오늘은 2026-10-05(월) 10:00으로 고정(DeckForm.Now).
// - 실제 키 입력·커서 이동 없이 메시지 전송(SendMessage/PostMessage)·리플렉션·PerformClick으로만 조작한다. Esc는 DeckForm.EscDown을 바꿔 끼운다.
// - 창은 핸들 생성 때 DWM 클로킹(안 보임)+클릭 통과, 위치 화면 밖(-6000).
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
using System.Web.Script.Serialization;
using System.Windows.Forms;

static class H
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
    [DllImport("user32.dll")] static extern IntPtr GetCapture();
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WS_VISIBLE = 0x10000000;
    static readonly DateTime Today = new DateTime(2026, 10, 5);
    static StreamWriter log;
    static int fails, passes;
    static Type deckT, themeT;
    static Form form;
    static ListBox list;
    static Control calendar;
    static string data;
    static bool esc;

    static void L(string s) { log.WriteLine(s); log.Flush(); }
    static object Get(object o, string n)
    {
        Type t = o is Type ? (Type)o : o.GetType();
        FieldInfo f = t.GetField(n, BF);
        if (f != null) return f.GetValue(o is Type ? null : o);
        return t.GetProperty(n, BF).GetValue(o is Type ? null : o, null);
    }
    static void Set(object o, string n, object v)
    {
        Type t = o is Type ? (Type)o : o.GetType();
        FieldInfo f = t.GetField(n, BF);
        if (f != null) f.SetValue(o is Type ? null : o, v);
        else t.GetProperty(n, BF).SetValue(o is Type ? null : o, v, null);
    }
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
    static void Check(string name, bool ok, string detail)
    {
        if (ok) passes++; else fails++;
        L((ok ? "PASS " : "FAIL ") + name + "  " + detail);
    }

    [STAThread]
    static int Main(string[] args)
    {
        log = new StreamWriter(args[1], false, new UTF8Encoding(false));
        string shots = args.Length > 2 ? Path.GetFullPath(args[2]) : null;
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { L("EXCEPTION " + e.Exception); log.Close(); Environment.Exit(3); };
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { L("EXCEPTION " + e.ExceptionObject); log.Close(); Environment.Exit(3); };
        new Thread(delegate () { Thread.Sleep(180000); L("TIMEOUT"); log.Close(); Environment.Exit(9); }) { IsBackground = true }.Start();
        try { Run(Path.GetFullPath(args[0]), shots); }
        catch (Exception ex) { L("EXCEPTION " + ex); fails++; }
        L("PASS " + passes + " / FAIL " + fails);
        L(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
        log.Close();
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }

    // 오늘 10/05(월). 목록 순서(DisplayOrder): 점심 · 팀 점심 → 14:00 회의 자료 → 주간 보고(반복) → 메모 정리 → 보고서 초안(완료)
    const string Schedule = @"{""version"":2,""days"":{
""2026-10-05"":[{""text"":""14:00 회의 자료"",""done"":false},{""text"":""보고서 초안"",""done"":true},{""text"":""점심 · 팀 점심"",""done"":false},{""text"":""메모 정리"",""done"":false}],
""2026-10-09"":[{""text"":""금요일 일"",""done"":false}]},
""repeats"":[
{""id"":""r1"",""text"":""주간 보고"",""start"":""2026-09-28"",""rule"":""weekly"",""skip"":[],""done"":[]}]}";

    static string SchedPath { get { return Path.Combine(data, "schedule.json"); } }

    static void Reset()
    {
        File.WriteAllText(SchedPath, Schedule.Replace("\r", "").Replace("\n", ""), new UTF8Encoding(false));
        ((IList)Get(form, "repeats")).Clear(); // LoadSchedule은 반복을 덧붙이므로 먼저 비운다
        ((IList)Get(form, "holidays")).Clear();
        Call(form, "LoadSchedule");
        Set(calendar, "SelectedDate", Today);
        Call(form, "ShowSchedule");
        list.SelectedIndex = -1;
        Pump(40);
    }

    static void Run(string exe, string shots)
    {
        string here = Path.GetDirectoryName(Application.ExecutablePath);
        data = Path.Combine(here, "data33");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(here, "data", "config.json"), Path.Combine(data, "config.json"), true);
        File.WriteAllText(Path.Combine(data, "state.json"), "{\"opacity\":100,\"topMost\":true,\"calendarOpen\":true,\"calendarView\":\"week\",\"theme\":\"default\",\"decor\":true,\"brightness\":\"light\",\"x\":-6000,\"y\":100}", new UTF8Encoding(false));
        File.WriteAllText(SchedPath, Schedule.Replace("\r", "").Replace("\n", ""), new UTF8Encoding(false));

        var asm = Assembly.LoadFrom(exe);
        deckT = asm.GetType("DeckForm"); themeT = asm.GetType("Theme");
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));
        Set(deckT, "Now", (Func<DateTime>)delegate { return Today.AddHours(10); });
        Set(deckT, "AlertSound", false);
        Set(deckT, "EscDown", (Func<bool>)delegate { return esc; });

        form = (Form)Activator.CreateInstance(deckT, BF, null, new object[] { Path.Combine(data, "config.json") }, null);
        form.HandleCreated += delegate
        {
            int one = 1;
            DwmSetWindowAttribute(form.Handle, 13, ref one, 4); // DWMWA_CLOAK
            SetWindowLong(form.Handle, -20, GetWindowLong(form.Handle, -20) | 0x20); // WS_EX_TRANSPARENT
        };
        form.Show();
        Pump(200);
        int cloaked; DwmGetWindowAttribute(form.Handle, 14, out cloaked, 4);
        if (cloaked == 0) throw new Exception("클로킹 안 됨 — 화면에 보이므로 중단");
        list = (ListBox)Get(form, "scheduleList");
        calendar = (Control)Get(form, "calendar");
        Reset();
        L("rows: " + Rows());

        Clicks();
        Drag(false);
        Cancels();
        Repeats();
        Drag(true);
        Searching();
        Menu();
        if (shots != null) Screens(shots);
        form.Close();
    }

    // ---- 도우미 ----
    static string Rows()
    {
        var sb = new StringBuilder();
        foreach (object o in list.Items) sb.Append(Get(o, "text")).Append(Get(o, "repeat") != null ? " [R]" : "").Append((bool)Get(o, "done") ? " [done]" : "").Append(" ; ");
        return sb.ToString();
    }
    static int Row(string text) { for (int i = 0; i < list.Items.Count; i++) if ((string)Get(list.Items[i], "text") == text) return i; return -1; }
    static Point RowPoint(string text, int x) { return new Point(x, (Row(text) - list.TopIndex) * 28 + 14); }
    static IntPtr XY(Point p) { return (IntPtr)((p.Y << 16) | (p.X & 0xFFFF)); }
    static DateTime Sel() { return (DateTime)Get(calendar, "SelectedDate"); }
    static object Target() { return Get(calendar, "Target"); }
    static bool Dragging() { return (bool)Get(list, "Dragging"); }
    static string Card() { object c = Get(form, "scheduleCard"); return Get(c, "Title") + " | " + Get(c, "Sub"); }
    // 달력 날짜 칸 가운데(달력 좌표)
    static Point CellCenter(DateTime d)
    {
        DateTime first = (DateTime)Get(calendar, "FirstCell");
        Rectangle r = (Rectangle)Call(calendar, "Cell", (d - first).Days);
        return new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
    }
    static Point CalToList(Point p) { return list.PointToClient(calendar.PointToScreen(p)); }
    static Point FormToList(Point p) { return list.PointToClient(form.PointToScreen(p)); }

    static void Down(Point p) { SendMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(p)); }
    static void Move(Point p) { SendMessage(list.Handle, WM_MOUSEMOVE, (IntPtr)1, XY(p)); }
    static void Up(Point p) { SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(p)); Pump(80); }

    // 파일에서 다시 읽은 일정: 날짜 → "text|done" 목록, r1의 skip
    static Dictionary<string, object> FileRoot() { return (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(SchedPath, Encoding.UTF8)); }
    static string FileDay(string key)
    {
        var days = (Dictionary<string, object>)FileRoot()["days"];
        if (!days.ContainsKey(key)) return "";
        var sb = new StringBuilder();
        foreach (Dictionary<string, object> t in (object[])days[key]) sb.Append(t["text"]).Append('|').Append(t["done"]).Append(" ; ");
        return sb.ToString();
    }
    static string FileSkip()
    {
        var sb = new StringBuilder();
        foreach (Dictionary<string, object> r in (object[])FileRoot()["repeats"]) foreach (object s in (object[])r["skip"]) sb.Append(s).Append(' ');
        return sb.ToString().Trim();
    }
    static int Mark(DateTime d) { int m; ((Dictionary<DateTime, int>)Get(calendar, "Marks")).TryGetValue(d, out m); return m; }
    static string FileBytes() { return Convert.ToBase64String(File.ReadAllBytes(SchedPath)); }

    // ---- 임계값 미만: 클릭 동작 그대로 ----
    static void Clicks()
    {
        L("== 클릭(임계값 미만) ==");
        Size ds = SystemInformation.DragSize;
        L("DragSize " + ds);
        Reset();
        string file = FileBytes();
        Point p = RowPoint("메모 정리", 150);
        Down(p);
        Check("press on row -> Press set, not dragging, list captured", Get(list, "Press") != null && !Dragging() && GetCapture() == list.Handle, "press " + Get(list, "Press") + " capture " + (GetCapture() == list.Handle));
        Move(new Point(p.X + ds.Width / 2 - 1, p.Y + ds.Height / 2 - 1));
        Check("move inside DragSize -> not dragging", !Dragging(), "");
        Up(new Point(p.X + ds.Width / 2 - 1, p.Y + ds.Height / 2 - 1));
        Check("small move + release = click: row selected, nothing moved", list.SelectedIndex == Row("메모 정리") && FileBytes() == file && Get(list, "Press") == null,
            "sel " + list.SelectedIndex + " rows " + Rows());

        // 체크박스 칸 누름: 완료 바뀜, 끌기 아님(달력 위에서 놓아도 안 옮김)
        p = RowPoint("메모 정리", 12);
        Down(p);
        Check("checkbox press -> toggled, no Press", Get(list, "Press") == null && Rows().Contains("메모 정리 [done]"), Rows());
        Point cell = CalToList(CellCenter(Today.AddDays(2)));
        Move(cell);
        Check("checkbox press then move to calendar -> not dragging", !Dragging() && Target() == null, "");
        Up(cell);
        Check("checkbox press: nothing moved", FileDay("2026-10-07") == "" && FileDay("2026-10-05").Contains("메모 정리|True"), FileDay("2026-10-05"));

        // ✕ 칸 누름: 끌기 아님(평소대로 삭제)
        Reset();
        p = RowPoint("메모 정리", list.ClientSize.Width - 10);
        Down(p);
        Check("✕ press -> no Press", Get(list, "Press") == null, "");
        Move(cell);
        Check("✕ press then move to calendar -> not dragging", !Dragging() && Target() == null, "");
        Up(cell);
        Pump(80);
        Check("✕ press: deleted as before, not moved to 10/07", Row("메모 정리") < 0 && FileDay("2026-10-07") == "", Rows());

        // 더블클릭(수정)은 그대로
        Reset();
        p = RowPoint("메모 정리", 150);
        typeof(Control).GetMethod("OnMouseDoubleClick", BF).Invoke(list, new object[] { new MouseEventArgs(MouseButtons.Left, 2, p.X, p.Y, 0) });
        Pump(60);
        object editing = Get(form, "editing");
        Check("double click still edits", editing != null && (string)Get(editing, "text") == "메모 정리", "");
        Call(form, "CancelEdit");
        Pump(30);
    }

    // ---- 끌어다 놓기(주/월 보기) ----
    static void Drag(bool month)
    {
        string view = month ? "month" : "week";
        L("== 끌기 " + view + " ==");
        Reset();
        if ((bool)Get(calendar, "MonthView") != month)
        {
            Set(calendar, "MonthView", month);
            Call(form, "UpdateMarks"); Call(form, "ResizeAnchored"); Pump(60);
        }
        DateTime to = month ? new DateTime(2026, 10, 21) : Today.AddDays(3); // 월 보기는 다음 다음 주(주 보기에는 없는 칸)
        Check(view + ": target day has no mark before", Mark(to) == 0, "mark " + Mark(to));
        int top = list.TopIndex;
        Point p = RowPoint("메모 정리", 150);
        int selRow = Row("메모 정리");
        var styles = new List<bool>();
        object frozenSeen = false;
        var orig = (Action<Point>)Get(list, "DragMove");
        Set(list, "DragMove", (Action<Point>)delegate (Point s)
        {
            styles.Add((GetWindowLong(list.Handle, -16) & WS_VISIBLE) != 0);
            if ((bool)Get(list, "frozen")) frozenSeen = true;
            orig(s);
        });
        Down(p);
        Point mid = CalToList(new Point(CellCenter(Today).X, calendar.Height + 4)); // 달력과 할 일 카드 사이(달력 칸 밖)
        Move(new Point(p.X, p.Y - 20));
        Check(view + ": move beyond DragSize -> dragging", Dragging(), "");
        Move(mid);
        Check(view + ": over non-cell -> no target", Target() == null, "target " + Target());
        Point cell = CalToList(CellCenter(to));
        Move(cell);
        Pump(30);
        Check(view + ": over cell -> target highlight", Target() != null && (DateTime)Target() == to, "target " + Target());
        Check(view + ": cursor is move (SizeAll)", Cursor.Current == Cursors.SizeAll, "cursor " + Cursor.Current);
        bool visible = (GetWindowLong(list.Handle, -16) & WS_VISIBLE) != 0;
        Check(view + ": list not frozen while dragging (WS_VISIBLE kept, never frozen in DragMove)", visible && !styles.Contains(false) && !(bool)frozenSeen && !(bool)Get(list, "frozen"),
            "visible " + visible + " moves " + styles.Count + " frozenSeen " + frozenSeen);
        Check(view + ": list did not auto-scroll / reselect while dragging", list.TopIndex == top && list.SelectedIndex == selRow, "top " + list.TopIndex + " sel " + list.SelectedIndex);
        // 끄는 중에도 목록이 다시 그려지는지(그리기 꺼짐이면 WM_PAINT가 안 됨): Refresh가 바로 끝나고 예외 없음
        list.Refresh();
        Up(cell);
        Set(list, "DragMove", orig);
        Check(view + ": drop -> not dragging, target cleared, capture released", !Dragging() && Target() == null && GetCapture() != list.Handle, "");
        Check(view + ": moved to " + to.ToString("MM/dd") + " (memory + file)", Row("메모 정리") < 0 && FileDay(to.ToString("yyyy-MM-dd")) == "메모 정리|False ; " && !FileDay("2026-10-05").Contains("메모 정리"),
            "file to " + FileDay(to.ToString("yyyy-MM-dd")) + " rows " + Rows());
        Check(view + ": stays on original date", Sel() == Today && Card().StartsWith("10월 5일 월요일"), Card());
        Check(view + ": calendar mark updated immediately", Mark(to) != 0, "mark " + Mark(to));

        // 완료 항목 끌기: 완료 그대로
        p = RowPoint("보고서 초안", 150);
        Down(p);
        Move(new Point(p.X, p.Y - 20));
        cell = CalToList(CellCenter(to));
        Move(cell);
        Up(cell);
        Check(view + ": done item keeps done", FileDay(to.ToString("yyyy-MM-dd")).Contains("보고서 초안|True"), FileDay(to.ToString("yyyy-MM-dd")));
        if (month) { Set(calendar, "MonthView", false); Call(form, "UpdateMarks"); Call(form, "ResizeAnchored"); Pump(60); }
    }

    // ---- 취소: 달력 밖, Esc, 같은 날짜 ----
    static void Cancels()
    {
        L("== 끌기 취소 ==");
        Reset();
        string file = FileBytes();
        Point p = RowPoint("메모 정리", 150);
        // 달력 밖(덱 버튼 자리)에 놓기
        Control grid = (Control)Get(form, "grid");
        Point outside = FormToList(new Point(grid.Left + 20, grid.Top + 20));
        Down(p); Move(new Point(p.X, p.Y + 20)); Move(outside);
        Check("outside: dragging, no target", Dragging() && Target() == null, "");
        Up(outside);
        Check("drop outside calendar -> nothing changes", FileBytes() == file && Row("메모 정리") >= 0 && !Dragging(), Rows());
        // 목록 안에 놓기
        Down(p); Move(new Point(p.X, p.Y + 30)); Up(new Point(p.X, p.Y + 30));
        Check("drop inside list -> nothing changes", FileBytes() == file && Row("메모 정리") >= 0, "");
        // Esc
        Point cell = CalToList(CellCenter(Today.AddDays(1)));
        Down(p); Move(new Point(p.X, p.Y - 20)); Move(cell);
        Check("before Esc: target set", Target() != null, "");
        esc = true; Pump(150); esc = false;
        Check("Esc -> drag cancelled, target cleared, capture released", !Dragging() && Target() == null && GetCapture() != list.Handle && Get(list, "Press") == null, "dragging " + Dragging());
        Move(cell);
        Check("after Esc: moving again does not restart drag", !Dragging() && Target() == null, "");
        Up(cell);
        Check("after Esc: release on cell moves nothing", FileBytes() == file && Row("메모 정리") >= 0, Rows());
        // 같은 날짜
        cell = CalToList(CellCenter(Today));
        Down(p); Move(new Point(p.X, p.Y - 20)); Move(cell);
        Check("same date: highlighted", Target() != null && (DateTime)Target() == Today, "");
        Up(cell);
        Check("same date -> nothing happens (file untouched)", FileBytes() == file && Row("메모 정리") >= 0, "");
        // 과거 날짜(막지 않음)
        cell = CalToList(CellCenter(Today.AddDays(-1)));
        Down(p); Move(new Point(p.X, p.Y - 20)); Move(cell); Up(cell);
        Check("past date allowed (10/04)", FileDay("2026-10-04") == "메모 정리|False ; ", FileDay("2026-10-04"));
    }

    // ---- 반복 이번만 옮기기 ----
    static void Repeats()
    {
        L("== 반복 이번만 옮기기 ==");
        Reset();
        // 완료로 만든 뒤 끌기
        Point p = RowPoint("주간 보고", 12);
        Down(p); Up(p);
        Check("repeat checked done today", Rows().Contains("주간 보고 [R] [done]"), Rows());
        list.TopIndex = 1; Pump(30); // 완료 묶음(맨 아래 5번째 줄)이 보이게
        p = RowPoint("주간 보고", 150);
        Point cell = CalToList(CellCenter(Today.AddDays(2)));
        Down(p); Move(new Point(p.X, p.Y - 20)); Move(cell); Up(cell);
        Check("repeat: hidden on original date", Row("주간 보고") < 0, Rows());
        Check("repeat: skip has 10/05 (file)", FileSkip() == "2026-10-05", "skip " + FileSkip());
        Check("repeat: plain done item on 10/07 (file)", FileDay("2026-10-07") == "주간 보고|True ; ", FileDay("2026-10-07"));
        Set(calendar, "SelectedDate", Today.AddDays(2)); Pump(40);
        Check("repeat: 10/07 shows non-repeat item", Rows() == "주간 보고 [done] ; ", Rows());
        Set(calendar, "SelectedDate", Today.AddDays(7)); Pump(40);
        Check("repeat: next occurrence 10/12 still there", Rows().Contains("주간 보고 [R]"), Rows());
        Set(calendar, "SelectedDate", Today); Pump(40);
        // 미완료 반복은 미완료로
        Reset();
        p = RowPoint("주간 보고", 150);
        cell = CalToList(CellCenter(Today.AddDays(4)));
        Down(p); Move(new Point(p.X, p.Y - 20)); Move(cell); Up(cell);
        Check("repeat undone -> plain undone on 10/09 (after existing)", FileDay("2026-10-09") == "금요일 일|False ; 주간 보고|False ; ", FileDay("2026-10-09"));
        // [내일로 미루기]는 예전 그대로(미완료로, 반복은 skip + 다음 날)
        Reset();
        object done = list.Items[Row("보고서 초안")];
        Call(form, "PostponeTodo", done);
        Pump(40);
        Check("postpone unchanged: done item -> next day undone", FileDay("2026-10-06") == "보고서 초안|False ; " && Sel() == Today, FileDay("2026-10-06"));
    }

    static void Searching()
    {
        L("== 검색 중 ==");
        Reset();
        string file = FileBytes();
        Call(form, "StartSearch"); Pump(60);
        ((TextBox)Get(form, "scheduleInput")).Text = "메모"; Pump(60);
        Check("searching with result", (bool)Get(form, "searching") && list.Items.Count == 1, "items " + list.Items.Count);
        Point p = new Point(150, 14);
        Point cell = CalToList(CellCenter(Today.AddDays(1)));
        Down(p);
        Check("search: press on result -> no Press", Get(list, "Press") == null, "");
        Move(new Point(p.X, p.Y - 20)); Move(cell);
        Check("search: no drag, no target", !Dragging() && Target() == null, "");
        Up(cell);
        Check("search: nothing moved", FileBytes() == file, "");
        object todo = Get(list.Items[0], "todo");
        Call(form, "StartPick", todo); Pump(40);
        Check("search: StartPick does nothing", Get(form, "pickTodo") == null, "");
        Call(form, "EndSearch"); Pump(40);
    }

    static ToolStripItem TodoMenuItem(string text)
    {
        foreach (ToolStripItem it in ((ContextMenuStrip)Get(form, "todoMenu")).Items) if (it.Text == text) return it;
        return null;
    }
    static void MenuPick(string text)
    {
        Set(form, "menuTodo", list.Items[Row(text)]);
        TodoMenuItem("다른 날로 옮기기").PerformClick();
        Pump(80);
    }
    static void CalClick(Point p)
    {
        SendMessage(calendar.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(p));
        SendMessage(calendar.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(p));
        Pump(80);
    }
    static bool Picking() { return Get(form, "pickTodo") != null; }

    static void Menu()
    {
        L("== 우클릭 [다른 날로 옮기기] ==");
        Reset();
        var items = ((ContextMenuStrip)Get(form, "todoMenu")).Items;
        int iPost = -1, iMove = -1;
        for (int i = 0; i < items.Count; i++) { if (items[i].Text == "내일로 미루기") iPost = i; if (items[i].Text == "다른 날로 옮기기") iMove = i; }
        Check("menu: [다른 날로 옮기기] right after [내일로 미루기]", iPost >= 0 && iMove == iPost + 1, "post " + iPost + " move " + iMove);
        string normal = Card();
        MenuPick("메모 정리");
        object holidayHidden = Get(Get(form, "scheduleCard"), "HideHoliday");
        Check("pick mode: card shows hint, holiday hidden", Picking() && Card() == "10월 5일 월요일 | 옮길 날짜를 고르세요 · Esc 취소" && (bool)holidayHidden, Card());
        Check("pick mode: item selected", list.SelectedItem != null && (string)Get(list.SelectedItem, "text") == "메모 정리", "");
        CalClick(CellCenter(Today.AddDays(3)));
        Check("pick: date click -> moved to 10/08, mode ends, stays 10/05", !Picking() && FileDay("2026-10-08") == "메모 정리|False ; " && Sel() == Today && Row("메모 정리") < 0 && Card().StartsWith("10월 5일 월요일 | 할 일"),
            Card() + " | file " + FileDay("2026-10-08"));
        Check("pick: mark updated", Mark(Today.AddDays(3)) != 0, "");
        Check("pick: holiday shown again", !(bool)Get(Get(form, "scheduleCard"), "HideHoliday"), "");

        // Esc 취소
        Reset();
        string file = FileBytes();
        MenuPick("메모 정리");
        esc = true; Pump(150); esc = false;
        Check("pick: Esc cancels", !Picking() && FileBytes() == file && Card() == normal, Card());
        CalClick(CellCenter(Today.AddDays(1)));
        Check("after Esc: date click is normal selection", Sel() == Today.AddDays(1) && FileBytes() == file, "sel " + Sel().ToString("MM/dd"));
        Set(calendar, "SelectedDate", Today); Pump(40);

        // 목록 클릭 취소(메시지 루프로 보내 ClickFilter가 보게)
        MenuPick("메모 정리");
        Point p = RowPoint("14:00 회의 자료", 150);
        PostMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(p));
        PostMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(p));
        Pump(120);
        Check("pick: click on list cancels", !Picking() && FileBytes() == file && Card() == normal, Card());

        // 머리줄 ▶로 다음 주에 가서 고르기 → 옮긴 뒤 원래 날짜로
        MenuPick("보고서 초안");
        Call(calendar, "LayoutHits");
        Rectangle next = ((Rectangle[])Get(calendar, "hits"))[4];
        CalClick(new Point(next.X + 13, next.Y + 13));
        Check("pick: ▶ keeps mode, shows next week", Picking() && Sel() == Today.AddDays(7) && Card().EndsWith("옮길 날짜를 고르세요 · Esc 취소"), Card());
        CalClick(CellCenter(Today.AddDays(9)));
        Check("pick after ▶: moved to 10/14 (done kept), back on 10/05", !Picking() && FileDay("2026-10-14") == "보고서 초안|True ; " && Sel() == Today && Row("보고서 초안") < 0,
            "sel " + Sel().ToString("MM/dd") + " file " + FileDay("2026-10-14"));

        // 같은 날짜를 고르면 아무 일 없음
        Reset();
        file = FileBytes();
        MenuPick("메모 정리");
        CalClick(CellCenter(Today));
        Check("pick: same date -> nothing, mode ends", !Picking() && FileBytes() == file && Sel() == Today, "");

        // 반복 이번만(메뉴)
        MenuPick("주간 보고");
        CalClick(CellCenter(Today.AddDays(1)));
        Check("pick repeat: skip 10/05 + plain item 10/06", FileSkip() == "2026-10-05" && FileDay("2026-10-06") == "주간 보고|False ; " && Row("주간 보고") < 0, FileSkip() + " / " + FileDay("2026-10-06"));

        // 접힌 달력은 펼친다
        Reset();
        object item = list.Items[Row("메모 정리")];
        Set(form, "calendarOpen", false);
        ((Control)Get(form, "calendarPanel")).Visible = false;
        Pump(40);
        Check("folded: drop target none (calendar hidden)", Call(form, "DropDay", calendar.PointToScreen(CellCenter(Today.AddDays(1)))) == null, "");
        Set(form, "menuTodo", item);
        TodoMenuItem("다른 날로 옮기기").PerformClick();
        Pump(80);
        Check("pick: folded calendar opens", Picking() && (bool)Get(form, "calendarOpen") && calendar.Visible, "open " + Get(form, "calendarOpen"));
        CalClick(CellCenter(Today.AddDays(2)));
        Check("pick after unfold: moved", FileDay("2026-10-07") == "메모 정리|False ; ", FileDay("2026-10-07"));
        // 검색을 시작하면 고르기는 끝남
        Reset();
        MenuPick("메모 정리");
        Call(form, "StartSearch"); Pump(60);
        Check("StartSearch ends pick mode", !Picking() && (bool)Get(form, "searching"), "");
        Call(form, "EndSearch"); Pump(40);
    }

    static Bitmap PrintForm()
    {
        form.Refresh(); Pump(80);
        Print().Dispose(); Pump(80);
        return Print();
    }
    static Bitmap Print()
    {
        RECT r; GetWindowRect(form.Handle, out r);
        var b = new Bitmap(r.R - r.L, r.B - r.T, PixelFormat.Format32bppRgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            IntPtr dc = g.GetHdc();
            PrintWindow(form.Handle, dc, 2);
            g.ReleaseHdc(dc);
        }
        return b;
    }
    static void Save(string dir, string name)
    {
        using (Bitmap b = PrintForm())
        {
            Control panel = (Control)Get(form, "calendarPanel");
            Point o = form.PointToClient(panel.PointToScreen(Point.Empty));
            Control card = (Control)Get(form, "scheduleCard");
            Point c = form.PointToClient(card.PointToScreen(Point.Empty));
            var crop = new Rectangle(0, o.Y - 8, b.Width, c.Y + card.Height + 8 - (o.Y - 8));
            using (Bitmap x = b.Clone(crop, PixelFormat.Format32bppRgb)) x.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
            L("shot " + name + " crop " + crop + " | " + Card());
        }
    }

    // 끄는 중 대상 날짜 강조(주 보기: 선택일 아닌 칸, 월 보기), 날짜 고르기 모드 × 라이트·다크
    static void Screens(string dir)
    {
        Directory.CreateDirectory(dir);
        foreach (string br in new[] { "light", "dark" })
        {
            Call(form, "SetThemeChoice", "default");
            Call(form, "SetBrightness", br);
            Reset();
            Pump(80);
            foreach (bool month in new[] { false, true })
            {
                if (month) { Set(calendar, "MonthView", true); Call(form, "UpdateMarks"); Call(form, "ResizeAnchored"); Pump(80); }
                Point p = RowPoint("메모 정리", 150);
                Point cell = CalToList(CellCenter(month ? new DateTime(2026, 10, 15) : Today.AddDays(3)));
                Down(p); Move(new Point(p.X, p.Y - 20)); Move(cell); Pump(40);
                L("  drag state: top " + list.TopIndex + " press " + Get(list, "Press") + " dragging " + Dragging() + " target " + Target() + " p " + p + " cell " + cell);
                Save(dir, "drag-" + (month ? "month-" : "week-") + br);
                esc = true; Pump(150); esc = false;
                Up(cell);
                if (month) { Set(calendar, "MonthView", false); Call(form, "UpdateMarks"); Call(form, "ResizeAnchored"); Pump(80); }
            }
            MenuPick("메모 정리");
            Save(dir, "pick-" + br);
            esc = true; Pump(150); esc = false;
        }
        Call(form, "SetBrightness", "light");
    }
}
