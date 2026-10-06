// v27 밝기 수동 선택 하네스.
// 쓰는 법: harness27.exe <YYDeck exe 경로> <로그 파일> [스크린샷 폴더]
// - 사용자 설정은 건드리지 않는다: design\test\data27\ 에 config.json 복사본과 테스트용 state.json을 만들어 쓴다.
// - Windows 설정 대신 DEX_THEME 환경변수(이 프로세스 안에서만)로 시스템 밝기를 흉내 낸다. 레지스트리는 건드리지 않는다.
// - 실제 키 입력·커서 이동 없이 리플렉션·PerformClick으로만 조작한다. 창은 화면 밖(-6000)+DWM 클로킹.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

static class H
{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static Type deckT, themeT;
    static StreamWriter log;
    static int fails, passes;
    static string data, root;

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
    }
    static void Check(string name, bool ok, string detail)
    {
        if (ok) passes++; else fails++;
        L((ok ? "PASS " : "FAIL ") + name + "  " + detail);
    }
    static bool CurDark() { return (bool)themeT.GetField("Dark").GetValue(Get(themeT, "Cur")); }

    [STAThread]
    static int Main(string[] args)
    {
        string exe = Path.GetFullPath(args[0]);
        log = new StreamWriter(args[1], false, new UTF8Encoding(false));
        string shots = args.Length > 2 ? Path.GetFullPath(args[2]) : null;
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { L("EXCEPTION " + e.Exception); log.Close(); Environment.Exit(3); };
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { L("EXCEPTION " + e.ExceptionObject); log.Close(); Environment.Exit(3); };
        new Thread(delegate () { Thread.Sleep(180000); L("TIMEOUT"); log.Close(); Environment.Exit(9); }) { IsBackground = true }.Start();
        try { Run(exe, shots); }
        catch (Exception ex) { L("EXCEPTION " + ex); fails++; }
        L("PASS " + passes + " / FAIL " + fails);
        L(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
        log.Close();
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }

    static Form NewForm(string stateJson)
    {
        string st = Path.Combine(data, "state.json");
        if (stateJson == null) { if (File.Exists(st)) File.Delete(st); }
        else File.WriteAllText(st, stateJson, new UTF8Encoding(false));
        var form = (Form)Activator.CreateInstance(deckT, BF, null, new object[] { Path.Combine(data, "config.json") }, null);
        int one = 1;
        form.Shown += delegate { DwmSetWindowAttribute(form.Handle, 13, ref one, 4); };
        form.Show();
        SetWindowPos(form.Handle, IntPtr.Zero, -6000, 100, 0, 0, 0x0001 | 0x0004 | 0x0010);
        Pump(150);
        return form;
    }

    static string StateBrightness()
    {
        string json = File.ReadAllText(Path.Combine(data, "state.json"));
        int i = json.IndexOf("\"brightness\":");
        if (i < 0) return "(none)";
        int a = json.IndexOf('"', i + 13), b = json.IndexOf('"', a + 1);
        return json.Substring(a + 1, b - a - 1);
    }

    // 테마 하위 메뉴 항목들(기본 메뉴를 여는 Opening까지 돌려 ✓를 맞춘 뒤)
    static ToolStripMenuItem ThemeMenu(Form form)
    {
        var menu = (ContextMenuStrip)Get(form, "menu");
        typeof(ToolStripDropDown).GetMethod("OnOpening", BF).Invoke(menu, new object[] { new CancelEventArgs() });
        foreach (ToolStripItem it in menu.Items) if (it.Text == "테마") return (ToolStripMenuItem)it;
        throw new Exception("테마 메뉴 없음");
    }
    static ToolStripMenuItem Item(ToolStripMenuItem theme, string text)
    {
        foreach (ToolStripItem it in theme.DropDownItems) if (it.Text == text) return (ToolStripMenuItem)it;
        throw new Exception("항목 없음: " + text);
    }
    static string Checks(ToolStripMenuItem theme)
    {
        var sb = new StringBuilder();
        foreach (ToolStripItem it in theme.DropDownItems)
            sb.Append(it is ToolStripSeparator ? "─" : ((ToolStripMenuItem)it).Checked ? "[✓" + it.Text + "]" : it.Text).Append(" / ");
        return sb.ToString();
    }

    static void Run(string exe, string shots)
    {
        string here = Path.GetDirectoryName(Application.ExecutablePath);
        root = Path.GetFullPath(Path.Combine(here, @"..\.."));
        data = Path.Combine(here, "data27");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(here, "data", "config.json"), Path.Combine(data, "config.json"), true);
        if (File.Exists(Path.Combine(data, "schedule.json"))) File.Delete(Path.Combine(data, "schedule.json"));

        var asm = Assembly.LoadFrom(exe);
        deckT = asm.GetType("DeckForm"); themeT = asm.GetType("Theme");
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));

        // 1) 시작 시 state의 brightness 값별 Theme.Cur.Dark (시스템은 DEX_THEME로 흉내)
        string baseSt = "{\"opacity\":100,\"topMost\":true,\"calendarOpen\":true,\"calendarView\":\"week\",\"theme\":\"default\",\"decor\":true";
        foreach (string sys in new[] { "dark", "light" })
        {
            Environment.SetEnvironmentVariable("DEX_THEME", sys);
            bool sysDark = sys == "dark";
            var cases = new[] {
                new { name = "system", json = baseSt + ",\"brightness\":\"system\"}", expect = sysDark, field = "system" },
                new { name = "light", json = baseSt + ",\"brightness\":\"light\"}", expect = false, field = "light" },
                new { name = "dark", json = baseSt + ",\"brightness\":\"dark\"}", expect = true, field = "dark" },
                new { name = "missing key", json = baseSt + "}", expect = sysDark, field = "system" },
                new { name = "bad value \"DARK\"", json = baseSt + ",\"brightness\":\"DARK\"}", expect = sysDark, field = "system" },
                new { name = "bad value 1", json = baseSt + ",\"brightness\":1}", expect = sysDark, field = "system" },
                new { name = "no state.json", json = (string)null, expect = sysDark, field = "system" },
                new { name = "broken state.json", json = "{not json", expect = sysDark, field = "system" } };
            foreach (var c in cases)
            {
                Form f = NewForm(c.json);
                bool d = CurDark(); string field = (string)Get(f, "brightness");
                Check("start sys=" + sys + " brightness " + c.name, d == c.expect && field == c.field, "Dark=" + d + " (expect " + c.expect + ") field=" + field);
                f.Hide();
            }
        }

        // 2) 메뉴 클릭으로 전환 → state.json 저장, ✓ 위치, Windows 변경 반응
        Environment.SetEnvironmentVariable("DEX_THEME", "light");
        Form form = NewForm(baseSt + "}");
        ToolStripMenuItem theme = ThemeMenu(form);
        L("menu: " + Checks(theme));
        Check("menu initial ✓", Item(theme, "Windows 따라가기").Checked && !Item(theme, "밝게").Checked && !Item(theme, "어둡게").Checked && Item(theme, "기본").Checked && Item(theme, "장식 표시").Checked, Checks(theme));
        var order = new List<string>();
        foreach (ToolStripItem it in theme.DropDownItems) order.Add(it is ToolStripSeparator ? "─" : it.Text);
        string expectOrder = "계절 자동|─|봄|여름|가을|겨울|─|기본|─|Windows 따라가기|밝게|어둡게|─|장식 표시";
        Check("menu order", string.Join("|", order.ToArray()) == expectOrder, string.Join("|", order.ToArray()));

        foreach (var step in new[] { new { text = "어둡게", key = "dark", dark = true }, new { text = "밝게", key = "light", dark = false }, new { text = "Windows 따라가기", key = "system", dark = false } })
        {
            Item(theme, step.text).PerformClick();
            Pump(50);
            theme = ThemeMenu(form);
            bool onlyThis = true;
            foreach (string t in new[] { "Windows 따라가기", "밝게", "어둡게" }) if (Item(theme, t).Checked != (t == step.text)) onlyThis = false;
            Check("click " + step.text, StateBrightness() == step.key && CurDark() == step.dark && onlyThis && Item(theme, "기본").Checked,
                "state=" + StateBrightness() + " Dark=" + CurDark() + " menu " + Checks(theme));
        }

        // Windows 설정 변경 흉내: 따라가기면 바뀌고, 고정이면 그대로
        var ev = new UserPreferenceChangedEventArgs(UserPreferenceCategory.General);
        Environment.SetEnvironmentVariable("DEX_THEME", "dark");
        Call(form, "OnUserPreferenceChanged", null, ev); Pump(30);
        Check("system: Windows→dark follows", CurDark(), "Dark=" + CurDark());
        Item(theme, "밝게").PerformClick(); Pump(30);
        Call(form, "OnUserPreferenceChanged", null, ev); Pump(30);
        Check("light fixed: Windows dark ignored", !CurDark(), "Dark=" + CurDark());
        Environment.SetEnvironmentVariable("DEX_THEME", "light");
        Item(theme, "어둡게").PerformClick(); Pump(30);
        Call(form, "OnUserPreferenceChanged", null, ev); Pump(30);
        Check("dark fixed: Windows light ignored", CurDark(), "Dark=" + CurDark());
        // 날짜가 바뀌어 다시 칠할 때도 고정 유지(RefreshDay → ApplyTheme(IsDark()))
        Set(form, "appliedSeason", -5);
        Item(theme, "계절 자동").PerformClick(); Pump(30);
        Check("dark fixed: theme change keeps dark", CurDark(), "Dark=" + CurDark());
        // 다른 키는 그대로 저장되는지
        string json = File.ReadAllText(Path.Combine(data, "state.json"));
        Check("state keeps other keys", json.Contains("\"theme\":\"auto\"") && json.Contains("\"decor\":true") && json.Contains("\"brightness\":\"dark\""), json);

        if (shots != null) Screens(form, shots);
    }

    static void Screens(Form form, string dir)
    {
        Directory.CreateDirectory(dir);
        ToolStripMenuItem theme = ThemeMenu(form);
        foreach (string th in new[] { "기본", "여름" })
            foreach (string b in new[] { "밝게", "어둡게" })
            {
                Item(theme, th).PerformClick();
                Item(theme, b).PerformClick();
                form.Refresh(); Pump(120);
                Print(form.Handle).Dispose(); Pump(120); // 화면 밖 창의 첫 PrintWindow는 자식 창이 검게 나올 때가 있어 한 번 버린다
                string file = Path.Combine(dir, (th == "기본" ? "default" : "summer") + "-" + (b == "밝게" ? "light" : "dark") + ".png");
                using (Bitmap bmp = Print(form.Handle)) bmp.Save(file, ImageFormat.Png);
                L("shot " + Path.GetFileName(file) + " Dark=" + CurDark());
            }
        // 테마 하위 메뉴(여름·어둡게 상태에서 ✓): 화면에 띄우지 않고 DrawToBitmap
        theme = ThemeMenu(form);
        var drop = theme.DropDown;
        typeof(ToolStripDropDown).GetMethod("OnOpening", BF).Invoke(drop, new object[] { new CancelEventArgs() });
        drop.PerformLayout();
        Size sz = drop.GetPreferredSize(Size.Empty);
        drop.Size = sz;
        using (var bmp = new Bitmap(sz.Width, sz.Height))
        {
            drop.DrawToBitmap(bmp, new Rectangle(Point.Empty, sz));
            bmp.Save(Path.Combine(dir, "theme-menu.png"), ImageFormat.Png);
        }
        L("shot theme-menu.png " + sz + " " + Checks(theme));
    }
    static Bitmap Print(IntPtr hwnd)
    {
        RECT r; GetWindowRect(hwnd, out r);
        var b = new Bitmap(r.R - r.L, r.B - r.T, PixelFormat.Format32bppRgb);
        using (Graphics g = Graphics.FromImage(b))
        {
            IntPtr dc = g.GetHdc();
            PrintWindow(hwnd, dc, 2);
            g.ReleaseHdc(dc);
        }
        return b;
    }
}
