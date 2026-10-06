// v27 트레이 최소화/복원 하네스(전역 단축키 Ctrl+Alt+D 제거 뒤).
// 쓰는 법: harness29.exe <YYDeck exe 경로> <로그 파일>
// - 사용자 설정은 건드리지 않는다: design\test\data29\ 에 config.json(data\ 복사본)과 테스트용 state.json(화면 밖 위치)을 만들어 쓴다.
// - 실제 키 입력·커서 이동 없이 리플렉션으로만 조작한다. 창은 핸들 생성 때 DWM 클로킹(안 보임)+클릭 통과.
using System;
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

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static StreamWriter log;
    static int fails, passes;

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

    [STAThread]
    static int Main(string[] args)
    {
        string exe = Path.GetFullPath(args[0]);
        log = new StreamWriter(args[1], false, new UTF8Encoding(false));
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { L("EXCEPTION " + e.Exception); log.Close(); Environment.Exit(3); };
        AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e) { L("EXCEPTION " + e.ExceptionObject); log.Close(); Environment.Exit(3); };
        new Thread(delegate () { Thread.Sleep(60000); L("TIMEOUT"); log.Close(); Environment.Exit(9); }) { IsBackground = true }.Start();
        try { Run(exe); }
        catch (Exception ex) { L("EXCEPTION " + ex); fails++; }
        L("PASS " + passes + " / FAIL " + fails);
        L(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
        log.Close();
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }

    static string State(Form f, NotifyIcon tray) { return "Visible=" + f.Visible + " tray.Visible=" + tray.Visible; }

    static void Run(string exe)
    {
        string here = Path.GetDirectoryName(Application.ExecutablePath);
        string data = Path.Combine(here, "data29");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(here, "data", "config.json"), Path.Combine(data, "config.json"), true);
        if (File.Exists(Path.Combine(data, "schedule.json"))) File.Delete(Path.Combine(data, "schedule.json"));
        File.WriteAllText(Path.Combine(data, "state.json"), "{\"opacity\":100,\"topMost\":true,\"calendarOpen\":true,\"calendarView\":\"week\",\"theme\":\"default\",\"decor\":true,\"x\":-6000,\"y\":100}", new UTF8Encoding(false));
        Type deckT = Assembly.LoadFrom(exe).GetType("DeckForm");
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));

        // 단축키 잔재가 없는지(멤버 이름으로)
        Check("no hotkey members", deckT.GetField("hotkeyOk", BF) == null && deckT.GetMethod("ToggleDeck", BF) == null && deckT.GetProperty("MinimizeText", BF) == null
            && deckT.GetMethod("RegisterHotKey", BF) == null && deckT.GetField("WM_HOTKEY", BF) == null, "");

        var form = (Form)Activator.CreateInstance(deckT, BF, null, new object[] { Path.Combine(data, "config.json") }, null);
        form.HandleCreated += delegate
        {
            int one = 1;
            DwmSetWindowAttribute(form.Handle, 13, ref one, 4); // DWMWA_CLOAK
            SetWindowLong(form.Handle, -20, GetWindowLong(form.Handle, -20) | 0x20); // WS_EX_TRANSPARENT(클릭 통과)
        };
        form.Show();
        Pump(200);
        int cloaked; DwmGetWindowAttribute(form.Handle, 14, out cloaked, 4);
        if (cloaked == 0) throw new Exception("클로킹 안 됨 — 화면에 보이므로 중단");
        var tray = (NotifyIcon)Get(form, "tray");
        Check("start: window visible, tray hidden (no balloon flash)", form.Visible && !tray.Visible, State(form, tray));
        Pump(300);
        Check("start +0.5s: tray still hidden", !tray.Visible, State(form, tray));

        // [–] 툴팁
        string tipText = ((ToolTip)Get(form, "tip")).GetToolTip((Control)Get(form, "minimizeButton"));
        Check("[–] tooltip", tipText == "트레이로 최소화", "\"" + tipText + "\"");

        // [–] 클릭 → 트레이로
        typeof(Control).GetMethod("OnClick", BF).Invoke(Get(form, "minimizeButton"), new object[] { EventArgs.Empty });
        Pump(100);
        Check("[–] click -> hidden to tray", !form.Visible && tray.Visible, State(form, tray));

        // 트레이 메뉴 [열기] → 복원
        var trayMenu = (ContextMenuStrip)Get(form, "trayMenu");
        ToolStripItem open = null;
        foreach (ToolStripItem it in trayMenu.Items) if (it.Text == "열기") open = it;
        Check("tray menu has [열기]", open != null, "");
        open.PerformClick();
        Pump(100);
        Check("tray [열기] -> restored", form.Visible && !tray.Visible, State(form, tray));
        DwmGetWindowAttribute(form.Handle, 14, out cloaked, 4);
        if (cloaked == 0) throw new Exception("복원 뒤 클로킹 풀림 — 중단");

        // 우클릭 메뉴 [트레이로 최소화] → 트레이로, ShowDeck(두 번째 실행·트레이 두 번 클릭 경로) → 복원
        var menu = (ContextMenuStrip)Get(form, "menu");
        ToolStripItem hide = null;
        foreach (ToolStripItem it in menu.Items) if (it.Text == "트레이로 최소화") hide = it;
        Check("context menu item text", hide != null, hide == null ? "not found" : "\"" + hide.Text + "\"");
        hide.PerformClick();
        Pump(100);
        Check("menu [트레이로 최소화] -> hidden to tray", !form.Visible && tray.Visible, State(form, tray));
        deckT.GetMethod("ShowDeck", BF).Invoke(form, null);
        Pump(100);
        Check("ShowDeck -> restored", form.Visible && !tray.Visible, State(form, tray));

        form.Close(); form.Dispose(); Pump(50);
    }
}
