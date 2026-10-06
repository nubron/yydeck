// v27 저수준 마우스 훅(WH_MOUSE_LL)을 [고정] 꺼짐일 때만 거는지 + 기본 메뉴 하네스.
// 쓰는 법: harness32.exe <YYDeck exe 경로> <로그 파일>
// - 사용자 설정은 건드리지 않는다: design\test\data32\ 에 config.json(data\ 복사본)과 테스트용 state.json(화면 밖 위치)을 매번 새로 쓴다.
// - 실제 키 입력·커서 이동 없이 리플렉션·OnClick 호출로만 조작한다. 창은 핸들 생성 때 DWM 클로킹(안 보임)+클릭 통과.
// - 풀린 훅 핸들은 이 하네스가 UnhookWindowsHookEx를 다시 불러 false(이미 해제됨)인지로 확인한다.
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
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process, uint flags);
    [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static StreamWriter log;
    static int fails, passes;
    static string data;

    static void L(string s) { log.WriteLine(s); log.Flush(); }
    static FieldInfo F(object o, string n) { return o.GetType().GetField(n, BF); }
    static object Get(object o, string n) { return F(o, n).GetValue(o); }
    static IntPtr Hook(Form f) { return (IntPtr)Get(f, "mouseHook"); }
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
    static bool Freed(IntPtr h) { return h != IntPtr.Zero && !UnhookWindowsHookEx(h); } // 이미 해제된 핸들이면 false가 돌아온다
    static uint UserObjects() { return GetGuiResources(GetCurrentProcess(), 1); } // GR_USEROBJECTS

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

    static Form Open(Type deckT, bool topMost)
    {
        File.WriteAllText(Path.Combine(data, "state.json"), "{\"opacity\":100,\"topMost\":" + (topMost ? "true" : "false") + ",\"calendarOpen\":false,\"calendarView\":\"week\",\"theme\":\"default\",\"decor\":true,\"x\":-6000,\"y\":100}", new UTF8Encoding(false));
        var form = (Form)Activator.CreateInstance(deckT, BF, null, new object[] { Path.Combine(data, "config.json") }, null);
        form.HandleCreated += delegate
        {
            int one = 1;
            DwmSetWindowAttribute(form.Handle, 13, ref one, 4); // DWMWA_CLOAK
            SetWindowLong(form.Handle, -20, GetWindowLong(form.Handle, -20) | 0x20); // WS_EX_TRANSPARENT(클릭 통과)
        };
        form.Show();
        Pump(300);
        return form;
    }

    // 제목줄 [자물쇠] 클릭과 같은 경로(Click 이벤트)
    static void ClickLock(Form f)
    {
        var b = (Control)Get(f, "topMostButton");
        typeof(Control).GetMethod("OnClick", BF).Invoke(b, new object[] { EventArgs.Empty });
        Pump(20);
    }

    static void Run(string exe)
    {
        string here = Path.GetDirectoryName(Application.ExecutablePath);
        data = Path.Combine(here, "data32");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(here, "data", "config.json"), Path.Combine(data, "config.json"), true);
        if (File.Exists(Path.Combine(data, "schedule.json"))) File.Delete(Path.Combine(data, "schedule.json"));
        Type deckT = Assembly.LoadFrom(exe).GetType("DeckForm");
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));
        Check("UpdateMouseHook exists", deckT.GetMethod("UpdateMouseHook", BF) != null, "");

        // (a) 고정 켬으로 시작 → 훅 없음
        Form f = Open(deckT, true);
        Check("(a) start topMost=on -> mouseHook 0", f.TopMost && Hook(f) == IntPtr.Zero, "TopMost=" + f.TopMost + " hook=" + Hook(f));

        // (f) 기본 메뉴: [설정 다시 불러오기] 없음, [설정 파일 열기] 있음(창 메뉴와 버튼 메뉴 둘 다)
        foreach (string name in new[] { "menu", "buttonMenu" })
        {
            var m = (ContextMenuStrip)Get(f, name);
            bool reload = false, open = false;
            foreach (ToolStripItem it in m.Items) { if (it.Text == "설정 다시 불러오기") reload = true; if (it.Text == "설정 파일 열기") open = true; }
            Check("(f) " + name + ": no reload, has open", !reload && open, "reload=" + reload + " open=" + open);
        }

        // (c) 켬 → 끔 → 켬 20회
        uint before = UserObjects();
        int bad = 0, notFreed = 0;
        for (int i = 0; i < 20; i++)
        {
            ClickLock(f); // 끔
            IntPtr h = Hook(f);
            if (f.TopMost || h == IntPtr.Zero) { bad++; L("  loop " + i + " off: TopMost=" + f.TopMost + " hook=" + h); }
            SetTopMostTwice(f, false, h, ref bad, i); // 이미 꺼진 상태에서 다시 꺼도 새로 걸지 않음
            ClickLock(f); // 켬
            if (!f.TopMost || Hook(f) != IntPtr.Zero) { bad++; L("  loop " + i + " on: TopMost=" + f.TopMost + " hook=" + Hook(f)); }
            if (!Freed(h)) notFreed++;
        }
        uint after = UserObjects();
        Check("(c) 20x on->off->on state matches", bad == 0, "mismatches " + bad);
        Check("(c) every released hook handle already freed", notFreed == 0, "not freed " + notFreed);
        Check("(c) USER objects not growing", after <= before + 2, "before " + before + " after " + after);

        // (d) 설치 실패 모의: 콜백을 null로 두면 SetWindowsHookEx가 0을 돌려준다 → 예외 없이 훅 0, 고정은 꺼짐
        FieldInfo procF = F(f, "mouseProc");
        object proc = procF.GetValue(f);
        procF.SetValue(f, null);
        Exception ex = null;
        try { ClickLock(f); } catch (Exception e) { ex = e; }
        Check("(d) install failure: no exception, topMost off, hook 0", ex == null && !f.TopMost && Hook(f) == IntPtr.Zero, "ex=" + (ex == null ? "-" : ex.GetType().Name) + " TopMost=" + f.TopMost + " hook=" + Hook(f));
        Check("(d) app keeps running", f.Visible && !f.IsDisposed, "Visible=" + f.Visible);
        procF.SetValue(f, proc);
        ClickLock(f); // 켬
        ClickLock(f); // 다시 끔 → 재시도
        Check("(d) retry on next off -> hook installed", !f.TopMost && Hook(f) != IntPtr.Zero, "TopMost=" + f.TopMost + " hook=" + Hook(f));

        // (e) 종료 시 해제(끔 상태로 닫기)
        IntPtr last = Hook(f);
        f.Close();
        Pump(100);
        Check("(e) close (off) -> field 0, handle freed", Hook(f) == IntPtr.Zero && Freed(last), "hook=" + Hook(f) + " last=" + last);

        // (b) 고정 끔으로 시작 → 훅 있음, 닫으면 해제
        Form g = Open(deckT, false);
        IntPtr gh = Hook(g);
        Check("(b) start topMost=off -> mouseHook != 0", !g.TopMost && gh != IntPtr.Zero, "TopMost=" + g.TopMost + " hook=" + gh);
        g.Close();
        Pump(100);
        Check("(e) close (started off) -> field 0, handle freed", Hook(g) == IntPtr.Zero && Freed(gh), "hook=" + Hook(g));
    }

    static void SetTopMostTwice(Form f, bool on, IntPtr h, ref int bad, int i)
    {
        f.GetType().GetMethod("SetTopMost", BF).Invoke(f, new object[] { on });
        if (Hook(f) != h) { bad++; L("  loop " + i + " repeat off: hook changed " + h + " -> " + Hook(f)); }
    }
}
