// v27 일정 검색 하네스.
// 쓰는 법: harness31.exe <YYDeck exe 경로> <로그 파일> [스크린샷 폴더]
// - 사용자 설정은 건드리지 않는다: design\test\data31\ 에 config.json(data\ 복사본), 테스트용 state.json(화면 밖, 달력 접힘), 테스트 일정 schedule.json을 매번 새로 쓴다.
// - 오늘은 2026-10-04(일) 10:00으로 고정(DeckForm.Now).
// - 실제 키 입력·커서 이동 없이 메시지 전송(SendMessage/PostMessage)·리플렉션·PerformClick으로만 조작한다.
//   Ctrl+F는 이 스레드의 키보드 상태(SetKeyboardState, 스레드 안에서만)로 Ctrl을 눌린 것으로 두고 WM_KEYDOWN 'F'를 메시지 루프로 보낸다.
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
    [DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] s);
    [DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] s);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    const int WM_KEYDOWN = 0x100, WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203, WM_RBUTTONDOWN = 0x204, WM_RBUTTONUP = 0x205;
    static readonly DateTime Today = new DateTime(2026, 10, 4);
    static StreamWriter log;
    static int fails, passes;
    static Type deckT, themeT;
    static Form form;
    static ListBox list;
    static TextBox input;
    static string data;

    static void L(string s) { log.WriteLine(s); log.Flush(); }
    static object Get(object o, string n)
    {
        Type t = o is Type ? (Type)o : o.GetType();
        FieldInfo f = t.GetField(n, BF);
        if (f != null) return f.GetValue(o is Type ? null : o);
        return t.GetProperty(n, BF).GetValue(o is Type ? null : o, null);
    }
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

    // 테스트 일정(오늘 10/04 일). 10/05는 휴일(그날 반복 숨김, 일반 항목은 보임).
    const string Schedule = @"{""version"":2,""days"":{
""2026-09-10"":[{""text"":""주간 회의 정리"",""done"":false}],
""2026-09-28"":[{""text"":""10:00 분기 회의"",""done"":false}],
""2026-10-02"":[{""text"":""14:00 회의 준비 자료 공유"",""done"":true}],
""2026-10-04"":[{""text"":""점심 · 팀 점심"",""done"":false},{""text"":""14:00 회의 자료 정리"",""done"":false},{""text"":""보고서 초안"",""done"":true}],
""2026-10-05"":[{""text"":""09:00 팀 회의"",""done"":false}],
""2026-10-08"":[{""text"":""14:00 MPIS 회의 (702-1호)"",""done"":false}],
""2026-10-20"":[{""text"":""워크샵 준비"",""done"":false}]},
""repeats"":[
{""id"":""r1"",""text"":""08:30 B/O 주간회의 613-1호"",""start"":""2026-09-30"",""rule"":""weekly"",""skip"":[],""done"":[]},
{""id"":""r2"",""text"":""팀장 회의"",""start"":""2026-09-07"",""rule"":""weekly"",""until"":""2026-09-21"",""skip"":[],""done"":[]},
{""id"":""r3"",""text"":""임원 회의"",""start"":""2026-10-05"",""rule"":""weekly"",""skip"":[],""done"":[]}],
""holidays"":[""2026-10-05""]}";

    static void Run(string exe, string shots)
    {
        string here = Path.GetDirectoryName(Application.ExecutablePath);
        data = Path.Combine(here, "data31");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(here, "data", "config.json"), Path.Combine(data, "config.json"), true);
        File.WriteAllText(Path.Combine(data, "state.json"), "{\"opacity\":100,\"topMost\":true,\"calendarOpen\":false,\"calendarView\":\"week\",\"theme\":\"default\",\"decor\":true,\"brightness\":\"light\",\"x\":-6000,\"y\":100}", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(data, "schedule.json"), Schedule.Replace("\r", "").Replace("\n", ""), new UTF8Encoding(false));
        byte[] schedBefore = File.ReadAllBytes(Path.Combine(data, "schedule.json"));

        var asm = Assembly.LoadFrom(exe);
        deckT = asm.GetType("DeckForm"); themeT = asm.GetType("Theme");
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));
        Set(deckT, "Now", (Func<DateTime>)delegate { return Today.AddHours(10); });
        Set(deckT, "AlertSound", false);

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
        input = (TextBox)Get(form, "scheduleInput");
        object calendar = Get(form, "calendar");
        calendar.GetType().GetProperty("SelectedDate").SetValue(calendar, Today, null);
        Pump(50);

        Entry();
        Results();
        Spacing();
        Ranges();
        Navigate();
        Blocked();
        NoResults();
        CalendarClick();

        Check("schedule.json unchanged by search", Convert.ToBase64String(File.ReadAllBytes(Path.Combine(data, "schedule.json"))) == Convert.ToBase64String(schedBefore), "");
        if (shots != null) Screens(shots);
        form.Close();
    }

    static bool Searching() { return (bool)Get(form, "searching"); }
    static string CardTitle() { object c = Get(form, "scheduleCard"); return Get(c, "Title") + " | " + Get(c, "Sub"); }
    static string Rows()
    {
        var sb = new StringBuilder();
        foreach (object o in list.Items)
        {
            object todo = Get(o, "todo");
            bool past = (bool)Get(o, "past"), split = (bool)Get(o, "split");
            sb.Append(((DateTime)Get(o, "day")).ToString("MM'/'dd")).Append(' ').Append(Get(todo, "text"))
              .Append(Get(todo, "repeat") != null ? " [R]" : "").Append((bool)Get(todo, "done") ? " [done]" : "")
              .Append(past ? " [past]" : "").Append(split ? " [split]" : "").Append(" ; ");
        }
        return sb.ToString();
    }
    static void Key(Keys k) { SendMessage(input.Handle, WM_KEYDOWN, (IntPtr)(int)k, IntPtr.Zero); Pump(60); }
    static void Type(string s) { input.Text = s; Pump(60); }
    static IntPtr XY(int x, int y) { return (IntPtr)((y << 16) | (x & 0xFFFF)); }
    static void CtrlF()
    {
        var ks = new byte[256];
        GetKeyboardState(ks);
        ks[0x11] = 0x80; ks[0xA2] = 0x80; // VK_CONTROL, VK_LCONTROL
        SetKeyboardState(ks);
        PostMessage(input.Handle, WM_KEYDOWN, (IntPtr)0x46, IntPtr.Zero); // 'F'
        Pump(100);
        ks[0x11] = 0; ks[0xA2] = 0;
        SetKeyboardState(ks);
        Pump(60);
    }
    static ToolStripItem MenuItem(string text)
    {
        foreach (ToolStripItem it in ((ContextMenuStrip)Get(form, "menu")).Items) if (it.Text == text) return it;
        return null;
    }
    static string Buttons()
    {
        var sb = new StringBuilder();
        foreach (string n in new[] { "lunchButton", "pasteButton", "repeatButton", "addButton" }) sb.Append(n).Append('=').Append(((Control)Get(form, n)).Enabled).Append(' ');
        return sb.ToString();
    }
    static bool ButtonsEnabled(bool on)
    {
        foreach (string n in new[] { "lunchButton", "pasteButton", "repeatButton", "addButton" }) if (((Control)Get(form, n)).Enabled != on) return false;
        return true;
    }
    static string Normal()
    {
        return CardTitle() + " | items " + list.Items.Count + " | " + Buttons() + "| searchBox " + Get(Get(form, "inputFrame"), "Search") + " hideHoliday " + Get(Get(form, "scheduleCard"), "HideHoliday")
            + " | hint " + (Get(list, "Hint") ?? "null") + " | input '" + input.Text + "' bounds " + input.Bounds;
    }

    // 진입·종료와 원래 상태 복원
    static void Entry()
    {
        L("== 진입·종료 ==");
        string normal = Normal();
        Rectangle inputBounds = input.Bounds;
        L("normal: " + normal);
        Check("menu has [일정 검색]", MenuItem("일정 검색") != null, "");

        // 수정 중·점심·골라 둔 반복을 만든 뒤 메뉴로 진입 → 모두 취소
        object first = list.Items[1];
        Call(form, "BeginEdit", first);
        Call(form, "SetMeal", 1);
        Call(form, "SetNewRepeat", "daily", null);
        Pump(50);
        L("before entry: editing=" + (Get(form, "editing") != null) + " meal=" + Get(form, "meal") + " newRule=" + Get(form, "newRule") + " input '" + input.Text + "'");
        MenuItem("일정 검색").PerformClick();
        Pump(150);
        Check("menu entry -> searching", Searching(), CardTitle());
        Check("entry cancels edit/meal/repeat", Get(form, "editing") == null && (int)Get(form, "meal") == 0 && Get(form, "newRule") == null && input.Text == "",
            "editing=" + (Get(form, "editing") != null) + " meal=" + Get(form, "meal") + " newRule=" + Get(form, "newRule") + " input '" + input.Text + "'");
        Check("entry opens folded calendar", (bool)Get(form, "calendarOpen") && ((Control)Get(form, "calendarPanel")).Visible, "calendarOpen=" + Get(form, "calendarOpen"));
        Check("entry: card title 일정 검색 · 모든 날짜", CardTitle() == "일정 검색 | 모든 날짜", CardTitle());
        Check("entry: empty hint", list.Items.Count == 0 && (string)Get(list, "Hint") == "찾을 글자를 입력하세요" && (string)Get(list, "HintSub") == "Enter 그 날짜로 이동 · Esc 닫기",
            "items " + list.Items.Count + " hint " + Get(list, "Hint") + " / " + Get(list, "HintSub"));
        Check("entry: input line buttons off", ButtonsEnabled(false), Buttons());
        Check("entry: search box look, holiday hidden", (bool)Get(Get(form, "inputFrame"), "Search") && (bool)Get(Get(form, "scheduleCard"), "HideHoliday"), "");
        Check("entry: input leaves room for magnifier and ✕", input.Left == 25 && input.Right == ((Control)Get(form, "inputFrame")).Width - 22, "bounds " + input.Bounds);

        // Esc → 종료, 원래 모습
        Key(Keys.Escape);
        Check("Esc -> search ends", !Searching(), "");
        Check("Esc -> normal restored", Normal() == normal, Normal());

        // Ctrl+F(메시지 루프) → 진입
        CtrlF();
        Check("Ctrl+F -> searching", Searching(), CardTitle());
        // 검색 중 다시 Ctrl+F → 검색어 전체 선택
        Type("회의");
        input.Select(input.TextLength, 0);
        CtrlF();
        Check("Ctrl+F again -> select all", Searching() && input.SelectionStart == 0 && input.SelectionLength == input.TextLength,
            "sel " + input.SelectionStart + "+" + input.SelectionLength + " of " + input.TextLength);

        // 검색칸 ✕(입력칸 테두리 오른쪽) 누름 → 종료
        Control frame = (Control)Get(form, "inputFrame");
        SendMessage(frame.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(frame.Width - 11, 14));
        SendMessage(frame.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(frame.Width - 11, 14));
        Pump(80);
        Check("✕ -> search ends", !Searching(), "");
        Check("✕ -> normal restored", Normal() == normal, Normal());
        Check("✕ -> input bounds back", input.Bounds == inputBounds, input.Bounds.ToString());
    }

    static void Results()
    {
        L("== 결과 '회의' ==");
        Call(form, "StartSearch"); Pump(60);
        Type("회의");
        string rows = Rows();
        L("rows: " + rows);
        string expect =
            "10/04 14:00 회의 자료 정리 ; " +
            "10/05 09:00 팀 회의 ; " +
            "10/07 08:30 B/O 주간회의 613-1호 [R] ; " +
            "10/08 14:00 MPIS 회의 (702-1호) ; " +
            "10/12 임원 회의 [R] ; " +
            "10/02 14:00 회의 준비 자료 공유 [done] [past] [split] ; " +
            "09/28 10:00 분기 회의 [past] ; " +
            "09/21 팀장 회의 [R] [past] ; " +
            "09/10 주간 회의 정리 [past] ; ";
        Check("order: future near-first, split, past recent-first", rows == expect, "\n     expect " + expect);
        Check("repeat one line each (r1, r2, r3)", Count(rows, "[R]") == 3, "");
        Check("holiday-hidden repeat moves to next visible date (임원 회의 10/12)", rows.Contains("10/12 임원 회의 [R]"), "");
        Check("ended repeat on past side at last date (팀장 회의 09/21)", rows.Contains("09/21 팀장 회의 [R] [past]"), "");
        Check("done included (strike)", rows.Contains("[done]"), "");
        Check("first result selected", list.SelectedIndex == 0, "sel " + list.SelectedIndex);
        Check("card sub N개", CardTitle() == "일정 검색 | 9개", CardTitle());
        Check("hint hidden with results", Get(list, "Hint") == null, "");
        Check("5+ results scroll (WS_VSCROLL)", (GetWindowLong(list.Handle, -16) & 0x200000) != 0, "");
        Check("list height unchanged (4 rows)", list.ClientSize.Height == 112, "h " + list.ClientSize.Height);

        // 오늘 배지 "오늘"(accent)과 다음 줄 날짜 배지(text-2): 화면 픽셀로
        using (Bitmap b = PrintForm())
        {
            Point o = form.PointToClient(list.PointToScreen(Point.Empty));
            Color accent = (Color)themeT.GetField("Accent").GetValue(Get(themeT, "Cur"));
            int row0 = Near(b, new Rectangle(o.X + 6, o.Y + 6, 54, 16), accent), row1 = Near(b, new Rectangle(o.X + 6, o.Y + 28 + 6, 54, 16), accent);
            Check("today badge drawn in accent, others not", row0 > 8 && row1 == 0, "accent px row0 " + row0 + " row1 " + row1);
        }
    }

    static void Spacing()
    {
        L("== 띄어쓰기·대소문자 ==");
        Type("주간 회의");
        string a = Rows();
        Type("주간회의");
        string b = Rows();
        L("'주간 회의': " + a);
        L("'주간회의': " + b);
        Check("'주간 회의' finds 주간회의 and 주간 회의", a.Contains("B/O 주간회의") && a.Contains("주간 회의 정리") && list.Items.Count == 2, "");
        Check("'주간회의' finds both too", b == a, "");
        Type("mpis");
        Check("lower 'mpis' finds MPIS", list.Items.Count == 1 && Rows().Contains("MPIS"), Rows());
        Type("Mp Is");
        Check("'Mp Is' finds MPIS", list.Items.Count == 1 && Rows().Contains("MPIS"), Rows());
        Type("b/o");
        Check("'b/o' finds repeat B/O", list.Items.Count == 1 && Rows().Contains("[R]"), Rows());
        Type("   ");
        Check("spaces only = empty search", list.Items.Count == 0 && CardTitle() == "일정 검색 | 모든 날짜", CardTitle());
    }

    static string R(string text, string q)
    {
        var sb = new StringBuilder();
        foreach (int[] m in (List<int[]>)Call(deckT, "MatchRanges", text, q))
            sb.Append('[').Append(text.Substring(m[0], m[1])).Append('@').Append(m[0]).Append(']');
        return sb.ToString();
    }
    static void Ranges()
    {
        L("== 강조 범위(원문 위치) ==");
        var cases = new[] {
            new[] { "08:30 B/O 주간회의 613-1호", "주간 회의", "[주간회의@10]" },
            new[] { "주간 회의 정리", "주간회의", "[주간 회의@0]" },
            new[] { "주간  회의", "간회", "[간  회@1]" },
            new[] { "A  b C", "bc", "[b C@3]" },
            new[] { "회의 회 의", "회의", "[회의@0][회 의@3]" },
            new[] { "14:00 MPIS 회의", "mpis", "[MPIS@6]" },
            new[] { "점심 · 팀 점심", "점심", "[점심@0][점심@7]" },
            new[] { "없음", "회의", "" },
        };
        foreach (var c in cases)
        {
            string got = R(c[0], c[1]);
            Check("range '" + c[0] + "' / '" + c[1] + "'", got == c[2], got + " (expect " + c[2] + ")");
        }
    }

    static void Navigate()
    {
        L("== 선택 이동·Enter·클릭 ==");
        Type("회의");
        Key(Keys.Down);
        Check("↓ -> 1", list.SelectedIndex == 1 && Searching(), "sel " + list.SelectedIndex);
        for (int i = 0; i < 12; i++) Key(Keys.Down);
        Check("↓ clamps at last, scrolled into view", list.SelectedIndex == list.Items.Count - 1 && list.TopIndex >= list.Items.Count - 4, "sel " + list.SelectedIndex + " top " + list.TopIndex);
        Key(Keys.Up);
        Check("↑ -> previous", list.SelectedIndex == list.Items.Count - 2, "sel " + list.SelectedIndex);
        for (int i = 0; i < 12; i++) Key(Keys.Up);
        Check("↑ clamps at 0, scrolled to top", list.SelectedIndex == 0 && list.TopIndex == 0, "sel " + list.SelectedIndex + " top " + list.TopIndex);

        // 한 번 클릭: 선택만(검색 유지)
        SendMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(150, 28 * 2 + 14));
        SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(150, 28 * 2 + 14));
        Pump(80);
        Check("single click selects only", list.SelectedIndex == 2 && Searching(), "sel " + list.SelectedIndex + " searching " + Searching());

        // Enter → MPIS 10/08로 이동·선택·검색 종료
        Type("MPIS");
        Key(Keys.Enter);
        object calendar = Get(form, "calendar");
        DateTime sel = (DateTime)calendar.GetType().GetProperty("SelectedDate").GetValue(calendar, null);
        object item = list.SelectedItem;
        Check("Enter -> go to 10/08, select MPIS, search ends", !Searching() && sel == new DateTime(2026, 10, 8) && item != null && ((string)Get(item, "text")).Contains("MPIS"),
            "date " + sel.ToString("MM'/'dd") + " selected " + (item == null ? "none" : Get(item, "text")) + " | " + CardTitle());
        Check("after Enter: input empty, buttons on", input.Text == "" && ButtonsEnabled(true) && !(bool)Get(Get(form, "inputFrame"), "Search"), Buttons());

        // 반복 줄 Enter → 다음 날짜(10/07), 그 반복 선택
        Call(form, "StartSearch"); Pump(60);
        Type("b/o");
        Key(Keys.Enter);
        sel = (DateTime)calendar.GetType().GetProperty("SelectedDate").GetValue(calendar, null);
        item = list.SelectedItem;
        Check("Enter on repeat -> next date 10/07, repeat selected", !Searching() && sel == new DateTime(2026, 10, 7) && item != null && Get(item, "repeat") != null,
            "date " + sel.ToString("MM'/'dd") + " selected " + (item == null ? "none" : Get(item, "text")));

        // 더블클릭 → 지난 줄(09/28 분기 회의)로
        Call(form, "StartSearch"); Pump(60);
        Type("분기");
        SendMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(150, 14));
        SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(150, 14));
        // ListBox는 WM_LBUTTONUP에서 캡처·WindowFromPoint를 보고 더블클릭을 올리므로(화면 밖 창은 안 됨) 이벤트를 직접 올린다
        typeof(Control).GetMethod("OnMouseDoubleClick", BF).Invoke(list, new object[] { new MouseEventArgs(MouseButtons.Left, 2, 150, 14, 0) });
        Pump(100);
        sel = (DateTime)calendar.GetType().GetProperty("SelectedDate").GetValue(calendar, null);
        item = list.SelectedItem;
        Check("double click -> go to 09/28, selected, no edit", !Searching() && sel == new DateTime(2026, 9, 28) && item != null && ((string)Get(item, "text")).Contains("분기")
            && Get(form, "editing") == null, "date " + sel.ToString("MM'/'dd") + " selected " + (item == null ? "none" : item.GetType().Name) + " editing " + (Get(form, "editing") != null));
        calendar.GetType().GetProperty("SelectedDate").SetValue(calendar, Today, null);
        Pump(50);
    }

    static void Blocked()
    {
        L("== 검색 중 막힌 것 ==");
        Call(form, "StartSearch"); Pump(60);
        Type("회의");
        // 체크박스 자리 클릭(완료 줄 10/02)
        int doneRow = -1;
        for (int i = 0; i < list.Items.Count; i++) if ((bool)Get(Get(list.Items[i], "todo"), "done")) doneRow = i;
        list.TopIndex = Math.Max(0, doneRow - 1); Pump(50);
        int y = (doneRow - list.TopIndex) * 28 + 14;
        SendMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(12, y));
        SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(12, y));
        Pump(80);
        object doneTodo = Get(list.Items[doneRow], "todo");
        Check("no check toggle while searching", (bool)Get(doneTodo, "done") && Searching(), "done " + Get(doneTodo, "done"));
        // 오른쪽 끝 ✕ 자리 클릭
        int before = list.Items.Count;
        SendMessage(list.Handle, WM_MOUSEMOVE, IntPtr.Zero, XY(list.ClientSize.Width - 10, 14));
        Pump(40);
        Check("no hover ✕ while searching", (int)Get(form, "hoverRow") == -1, "hoverRow " + Get(form, "hoverRow"));
        SendMessage(list.Handle, WM_LBUTTONDOWN, (IntPtr)1, XY(list.ClientSize.Width - 10, 14));
        SendMessage(list.Handle, WM_LBUTTONUP, IntPtr.Zero, XY(list.ClientSize.Width - 10, 14));
        Pump(120);
        Call(form, "ShowSearch"); Pump(40);
        Check("no delete by row ✕ area", list.Items.Count == before && Searching(), "items " + list.Items.Count);
        // Delete
        input.Text = ""; Type("회의"); list.SelectedIndex = 0;
        bool del = (bool)Call(form, "DeleteSelected");
        Pump(120);
        Call(form, "ShowSearch"); Pump(40);
        Check("Delete does not delete a result", !del && list.Items.Count == before, "DeleteSelected=" + del + " items " + list.Items.Count);
        // 항목 우클릭 → 할 일 메뉴가 아니라 기본 메뉴
        SendMessage(list.Handle, WM_RBUTTONDOWN, (IntPtr)2, XY(150, 14));
        Pump(40);
        Check("right click on result -> no todo menu", list.ContextMenuStrip == Get(form, "menu"), "menu " + (list.ContextMenuStrip == Get(form, "todoMenu") ? "todoMenu" : "menu"));
        SendMessage(list.Handle, WM_RBUTTONUP, (IntPtr)0, XY(150, 14)); // 메뉴가 뜨면 닫는다
        Pump(60);
        ((ContextMenuStrip)Get(form, "menu")).Close();
        // 입력줄 버튼 꺼짐(꺼진 창은 마우스 입력을 받지 않는다)
        Check("input line buttons off", ButtonsEnabled(false), Buttons());
        Key(Keys.Escape);
    }

    static void NoResults()
    {
        L("== 결과 없음 ==");
        Call(form, "StartSearch"); Pump(60);
        Type("워크숍");
        Check("no results: 0개 + hint", list.Items.Count == 0 && CardTitle() == "일정 검색 | 0개" && (string)Get(list, "Hint") == "‘워크숍’이 들어간 일정이 없습니다"
            && (string)Get(list, "HintSub") == "완료·지난 일정까지 모두 찾았습니다", CardTitle() + " | " + Get(list, "Hint") + " / " + Get(list, "HintSub"));
        Type("없는회의");
        Check("josa 가: '없는회의'", (string)Get(list, "Hint") == "‘없는회의’가 들어간 일정이 없습니다", "" + Get(list, "Hint"));
        Key(Keys.Escape);
    }

    static void CalendarClick()
    {
        L("== 달력 날짜 클릭 ==");
        Call(form, "StartSearch"); Pump(60);
        Type("회의");
        object calendar = Get(form, "calendar");
        calendar.GetType().GetProperty("SelectedDate").SetValue(calendar, new DateTime(2026, 10, 8), null); // 날짜 칸 클릭과 같은 DateChanged 경로
        Pump(60);
        Check("calendar date click ends search and shows that day", !Searching() && CardTitle().StartsWith("10월 8일 목요일") && list.Items.Count == 1, CardTitle() + " items " + list.Items.Count);
        calendar.GetType().GetProperty("SelectedDate").SetValue(calendar, Today, null);
        Pump(50);
    }

    static int Count(string s, string sub) { int n = 0; for (int i = s.IndexOf(sub); i >= 0; i = s.IndexOf(sub, i + 1)) n++; return n; }
    static int Near(Bitmap b, Rectangle r, Color c)
    {
        int n = 0;
        for (int y = r.Top; y < r.Bottom; y++)
            for (int x = r.Left; x < r.Right; x++)
            {
                Color p = b.GetPixel(x, y);
                if (Math.Abs(p.R - c.R) + Math.Abs(p.G - c.G) + Math.Abs(p.B - c.B) < 90) n++;
            }
        return n;
    }

    static Bitmap PrintForm()
    {
        form.Refresh(); Pump(80);
        Print().Dispose(); Pump(80); // 화면 밖 창의 첫 PrintWindow는 자식 창이 검게 나올 때가 있어 한 번 버린다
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

    // 기본 라이트·다크, 여름 라이트(장식) × 진입·결과·결과 없음. 할 일 카드 + 바깥 8px(354×215, 시안 한 칸과 같은 크기)와 창 전체.
    static void Screens(string dir)
    {
        Directory.CreateDirectory(dir);
        var themes = new[] { new[] { "default", "light" }, new[] { "default", "dark" }, new[] { "summer", "light" } };
        foreach (var th in themes)
        {
            Call(form, "SetThemeChoice", th[0]);
            Call(form, "SetBrightness", th[1]);
            Pump(80);
            foreach (string state in new[] { "normal", "entry", "result", "none" })
            {
                if (state == "normal") Call(form, "EndSearch");
                else { Call(form, "StartSearch"); Type(state == "entry" ? "" : state == "result" ? "회의" : "워크숍"); }
                if (state == "result" && th[0] == "summer") { list.TopIndex = list.Items.Count - 4; Pump(60); }
                Pump(80);
                using (Bitmap b = PrintForm())
                {
                    Control card = (Control)Get(form, "scheduleCard");
                    Point o = form.PointToClient(card.PointToScreen(Point.Empty));
                    var crop = new Rectangle(o.X - 8, o.Y - 8, card.Width + 16, card.Height + 16);
                    string name = th[0] + "-" + th[1] + "-" + state;
                    using (Bitmap c = b.Clone(crop, PixelFormat.Format32bppRgb)) c.Save(Path.Combine(dir, name + ".png"), ImageFormat.Png);
                    if (state == "result") b.Save(Path.Combine(dir, name + "-window.png"), ImageFormat.Png);
                    L("shot " + name + " crop " + crop + " | " + CardTitle() + " | top " + list.TopIndex);
                }
            }
            Call(form, "EndSearch");
        }
    }
}
