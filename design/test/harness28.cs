// v28 달력 접기/펼치기 고정 끝(위/아래 자동) 하네스.
// 쓰는 법: harness28.exe <YYDeck exe 경로> <로그 파일>
// - 사용자 설정은 건드리지 않는다: design\test\data28\ 에 config.json(data\ 복사본, 필요하면 버튼을 늘린 것)과 테스트용 state.json을 만들어 쓴다.
// - 실제 키 입력·커서 이동 없이 리플렉션으로만 조작한다. 창은 핸들 생성 때 DWM 클로킹(안 보임)+클릭 통과로 두고 주 모니터 작업 영역 안에서 잰다.
using System;
using System.Collections.Generic;
using System.Drawing;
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
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out int v, int size);

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type deckT;
    static StreamWriter log;
    static int fails, passes;
    static string data, here;
    static Rectangle wa;

    static void L(string s) { log.WriteLine(s); log.Flush(); }
    static object Get(object o, string n) { return o.GetType().GetField(n, BF).GetValue(o); }
    static void Pump(int ms)
    {
        DateTime end = DateTime.Now.AddMilliseconds(ms);
        do { Application.DoEvents(); Thread.Sleep(5); } while (DateTime.Now < end);
    }
    static void Check(string name, bool ok, string detail)
    {
        if (ok) passes++; else fails++;
        L((ok ? "PASS " : "FAIL ") + name + "  " + detail);
    }
    static string R(Form f) { return "Top=" + f.Top + " Bottom=" + f.Bottom + " H=" + f.Height; }

    [STAThread]
    static int Main(string[] args)
    {
        string exe = Path.GetFullPath(args[0]);
        log = new StreamWriter(args[1], false, new UTF8Encoding(false));
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { L("EXCEPTION " + e.Exception); log.Close(); Environment.Exit(3); };
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { L("EXCEPTION " + e.ExceptionObject); log.Close(); Environment.Exit(3); };
        new Thread(delegate () { Thread.Sleep(180000); L("TIMEOUT"); log.Close(); Environment.Exit(9); }) { IsBackground = true }.Start();
        try { Run(exe); }
        catch (Exception ex) { L("EXCEPTION " + ex); fails++; }
        L("PASS " + passes + " / FAIL " + fails);
        L(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
        log.Close();
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }

    // config: 기본 복사본에 버튼을 extra개 더한 것. state: 달력 상태와 저장 위치.
    static Form NewForm(int extra, bool open, string view, Point? saved)
    {
        var js = new JavaScriptSerializer();
        var cfg = (Dictionary<string, object>)js.DeserializeObject(File.ReadAllText(Path.Combine(here, "data", "config.json")));
        var list = new List<object>((object[])cfg["buttons"]);
        for (int i = 0; i < extra; i++)
            list.Add(new Dictionary<string, object> { { "label", "T" + i }, { "actions", new object[] { new Dictionary<string, object> { { "type", "open" }, { "target", "notepad.exe" } } } } });
        cfg["buttons"] = list.ToArray();
        File.WriteAllText(Path.Combine(data, "config.json"), js.Serialize(cfg), new UTF8Encoding(false));
        string st = "{\"opacity\":100,\"topMost\":true,\"calendarOpen\":" + (open ? "true" : "false") + ",\"calendarView\":\"" + view + "\",\"theme\":\"default\",\"decor\":true"
            + (saved.HasValue ? ",\"x\":" + saved.Value.X + ",\"y\":" + saved.Value.Y : "") + "}";
        File.WriteAllText(Path.Combine(data, "state.json"), st, new UTF8Encoding(false));

        var form = (Form)Activator.CreateInstance(deckT, BF, null, new object[] { Path.Combine(data, "config.json") }, null);
        form.HandleCreated += delegate
        {
            int one = 1;
            DwmSetWindowAttribute(form.Handle, 13, ref one, 4); // DWMWA_CLOAK
            SetWindowLong(form.Handle, -20, GetWindowLong(form.Handle, -20) | 0x20); // WS_EX_TRANSPARENT(클릭 통과)
        };
        form.Show();
        Pump(150);
        int cloaked; DwmGetWindowAttribute(form.Handle, 14, out cloaked, 4);
        if (cloaked == 0) throw new Exception("클로킹 안 됨 — 화면에 보이므로 중단");
        return form;
    }
    static void MoveTo(Form f, int top)
    {
        SetWindowPos(f.Handle, IntPtr.Zero, wa.Left + 40, top, 0, 0, 0x0001 | 0x0004 | 0x0010); // NOSIZE|NOZORDER|NOACTIVATE
        Pump(30);
    }
    static void Toggle(Form f)
    {
        typeof(Control).GetMethod("OnClick", BF).Invoke(Get(f, "calendarButton"), new object[] { EventArgs.Empty });
        Pump(30);
    }
    // 달력 머리의 [주]/[월] 칸을 누른 것처럼(OnMouseDown에 좌표만 넘김)
    static void View(Form f, bool month)
    {
        object cal = Get(f, "calendar");
        cal.GetType().GetMethod("LayoutHits", BF).Invoke(cal, null);
        Rectangle r = ((Rectangle[])Get(cal, "hits"))[month ? 1 : 0];
        Point c = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
        cal.GetType().GetMethod("OnMouseDown", BF).Invoke(cal, new object[] { new MouseEventArgs(MouseButtons.Left, 1, c.X, c.Y, 0) });
        Pump(30);
    }
    static Point SavedXY()
    {
        var st = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(File.ReadAllText(Path.Combine(data, "state.json")));
        return new Point(Convert.ToInt32(st["x"]), Convert.ToInt32(st["y"]));
    }
    static void Close(Form f) { f.Close(); f.Dispose(); Pump(50); }

    static void Run(string exe)
    {
        here = Path.GetDirectoryName(Application.ExecutablePath);
        data = Path.Combine(here, "data28");
        Directory.CreateDirectory(data);
        if (File.Exists(Path.Combine(data, "schedule.json"))) File.Delete(Path.Combine(data, "schedule.json"));
        deckT = Assembly.LoadFrom(exe).GetType("DeckForm");
        wa = Screen.PrimaryScreen.WorkingArea;
        int mid = wa.Top + wa.Height / 2;
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));
        L("screens " + Screen.AllScreens.Length + "  primary WorkingArea " + wa + "  mid " + mid);

        // 기본 config(10개)로 높이 잼
        Form f = NewForm(0, true, "week", null);
        int hWeek = f.Height; Toggle(f); int hClosed = f.Height; Toggle(f); View(f, true); int hMonth = f.Height;
        L("heights: closed " + hClosed + "  week " + hWeek + "  month " + hMonth);
        Close(f);

        // (a) 위쪽 절반: 접기→펼치기 Top 불변
        f = NewForm(0, true, "week", null);
        MoveTo(f, wa.Top + 50); int t0 = f.Top;
        Toggle(f); string s1 = R(f); bool ok1 = f.Top == t0 && f.Height == hClosed;
        Toggle(f); string s2 = R(f); bool ok2 = f.Top == t0 && f.Height == hWeek;
        Check("(a) upper half collapse", ok1, "start Top=" + t0 + " -> " + s1);
        Check("(a) upper half expand", ok2, "-> " + s2);
        // (f) 저장값
        Point sv = SavedXY();
        Check("(f) state.json x,y after (a)", sv == f.Location, "saved " + sv + " Location " + f.Location);
        Close(f);

        // (b) 아래쪽 절반, Bottom = 작업 영역 Bottom: 접기→펼치기 Bottom 불변
        f = NewForm(0, true, "week", null);
        MoveTo(f, wa.Bottom - f.Height); int b0 = f.Bottom;
        Toggle(f); s1 = R(f); ok1 = f.Bottom == b0 && f.Height == hClosed;
        Check("(b) lower half collapse", ok1, "start Bottom=" + b0 + " -> " + s1);
        sv = SavedXY();
        Check("(f) state.json x,y after (b) collapse", sv == f.Location, "saved " + sv + " Location " + f.Location);
        Toggle(f); s2 = R(f); ok2 = f.Bottom == b0 && f.Height == hWeek;
        Check("(b) lower half expand", ok2, "-> " + s2);
        // 주/월 전환도 같은 규칙
        View(f, true); string s3 = R(f); bool ok3 = f.Bottom == b0 && f.Height == hMonth;
        View(f, false); string s4 = R(f); bool ok4 = f.Bottom == b0 && f.Height == hWeek;
        Check("(b) lower half week->month", ok3, "-> " + s3);
        Check("(b) lower half month->week", ok4, "-> " + s4);
        sv = SavedXY();
        Check("(f) state.json x,y after (b)", sv == f.Location, "saved " + sv + " Location " + f.Location);
        Close(f);

        // (c)(d) 넘치는 경우: 버튼을 늘려 접힌 높이 Hc가 wa.Height - 2*cal < Hc <= wa.Height - cal 이 되게 한다(cal = 월 달력 높이 증가분)
        int cal = hMonth - hClosed;
        f = NewForm(4, false, "month", null); int step = f.Height - hClosed; Close(f); // 한 줄(4개) 늘린 높이
        int target = wa.Height - cal - cal / 2;
        int extra = 4 * Math.Max(1, (int)Math.Ceiling((target - hClosed) / (double)step));
        f = NewForm(extra, false, "month", null);
        int hc = f.Height;
        L("overflow config: extra " + extra + " buttons, row step " + step + ", closed " + hc + ", cal(month) " + cal + ", target " + target);
        bool feasible = hc > wa.Height - 2 * cal && hc + cal <= wa.Height;
        Check("(c/d) overflow setup feasible", feasible, "Hc=" + hc + " He=" + (hc + cal) + " wa.Height=" + wa.Height);

        // (c) 아래쪽 절반(중심 = mid) 접힌 상태에서 펼치면 아래 끝 고정으로는 위로 넘침 → 작업 영역 위에 붙음
        MoveTo(f, mid - hc / 2); int top0 = f.Top, bot0 = f.Bottom;
        bool wouldOverflow = bot0 - (hc + cal) < wa.Top;
        Toggle(f); s1 = R(f);
        Check("(c) lower half expand overflow -> inside", wouldOverflow && f.Top == wa.Top && f.Bottom <= wa.Bottom,
            "start Top=" + top0 + " Bottom=" + bot0 + " (bottom-anchored Top would be " + (bot0 - hc - cal) + ") -> " + s1);
        Toggle(f);
        Check("(c) collapse again (now upper half) keeps Top", f.Top == wa.Top && f.Height == hc, "-> " + R(f));

        // (d) 위쪽 절반(중심 = mid-1) 접힌 상태에서 펼치면 위 끝 고정으로는 아래로 넘침 → 작업 영역 아래에 붙음
        MoveTo(f, mid - hc / 2 - 1); top0 = f.Top;
        bool center = top0 + hc / 2 < mid;
        wouldOverflow = top0 + hc + cal > wa.Bottom;
        Toggle(f); s1 = R(f);
        Check("(d) upper half expand overflow -> inside", center && wouldOverflow && f.Bottom == wa.Bottom && f.Top >= wa.Top,
            "start Top=" + top0 + " (top-anchored Bottom would be " + (top0 + hc + cal) + ") -> " + s1);
        Close(f);

        // (e) 접기/펼치기 10회 반복 후 위치 누적 이동 없음(위쪽·아래쪽 끝·아래쪽 중간)
        foreach (var pos in new[] { new { name = "upper", top = wa.Top + 50 }, new { name = "lower-edge", top = wa.Bottom - hWeek }, new { name = "lower-mid(Bottom-100)", top = wa.Bottom - hWeek - 100 } })
        {
            f = NewForm(0, true, "week", null);
            MoveTo(f, pos.top); Point p0 = f.Location;
            var seen = new HashSet<string>();
            for (int i = 0; i < 10; i++) { Toggle(f); seen.Add("c" + f.Top); Toggle(f); seen.Add("o" + f.Top); }
            Check("(e) 10x toggle " + pos.name, f.Location == p0 && seen.Count == 2, "start " + p0 + " end " + f.Location + " distinct positions " + seen.Count + "  " + R(f));
            sv = SavedXY();
            Check("(f) state.json x,y after (e) " + pos.name, sv == f.Location, "saved " + sv);
            Close(f);
        }

        // 시작 복원은 그대로: 아래쪽 절반 저장 위치에 펼친 상태로 시작하면 저장 위치에 뜬다
        Point savedPt = new Point(wa.Left + 40, wa.Bottom - hWeek);
        f = NewForm(0, true, "week", savedPt);
        Check("startup restore lower half (open)", f.Location == savedPt, "saved " + savedPt + " Location " + f.Location + " " + R(f));
        Close(f);
        savedPt = new Point(wa.Left + 40, wa.Bottom - hClosed);
        f = NewForm(0, false, "week", savedPt);
        Check("startup restore lower half (closed)", f.Location == savedPt, "saved " + savedPt + " Location " + f.Location + " " + R(f));
        Close(f);
    }
}
