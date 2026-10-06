// v27 회의 일정 붙여넣기: 한글 수사 시각(두시, 두 시 반, 오후 세시 …) 파서 하네스.
// 쓰는 법: harness30.exe <YYDeck exe 경로> <로그 파일> [<비교할 이전 exe 경로>] [<스크린샷 png 경로>]
// - MeetingParser.Parse를 리플렉션으로 직접 불러 표로 검증한다(오늘 = 2026-10-05 월).
// - 이전 exe를 주면 숫자 시각 회귀 케이스의 결과(날짜·시간·제목·장소)가 이전과 같은지 비교한다.
// - 스크린샷 경로를 주면 붙여넣기 창(빈 글)을 화면 밖에 띄워 PrintWindow로 찍고 제목·안내 글 없음도 확인한다.
// - 사용자 설정은 건드리지 않는다: design\test\data30\ 에 config.json(data\ 복사본)과 테스트용 state.json(화면 밖 위치)을 쓴다.
using System;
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
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr hdc, int flags);

    const BindingFlags BF = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly DateTime Today = new DateTime(2026, 10, 5);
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

    // 결과 한 줄: "10/06 14:00 | 제목 | 장소"
    static string Parse(Type parser, string text)
    {
        object m = parser.GetMethod("Parse", BF).Invoke(null, new object[] { text, Today, Today });
        var d = (DateTime)Get(m, "Date");
        var t = (string)Get(m, "Time");
        return d.ToString("MM'/'dd") + " " + (t ?? "-") + " | " + Get(m, "Title") + " | " + Get(m, "Place");
    }
    static string TimeOnly(string r) { return r.Substring(6, r.IndexOf(" |") - 6); }

    [STAThread]
    static int Main(string[] args)
    {
        log = new StreamWriter(args[1], false, new UTF8Encoding(false));
        Application.EnableVisualStyles();
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e) { L("EXCEPTION " + e.Exception); log.Close(); Environment.Exit(3); };
        new Thread(delegate () { Thread.Sleep(60000); L("TIMEOUT"); log.Close(); Environment.Exit(9); }) { IsBackground = true }.Start();
        try { Run(Path.GetFullPath(args[0]), args.Length > 2 && args[2] != "-" ? Path.GetFullPath(args[2]) : null, args.Length > 3 ? Path.GetFullPath(args[3]) : null); }
        catch (Exception ex) { L("EXCEPTION " + ex); fails++; }
        L("PASS " + passes + " / FAIL " + fails);
        L(fails == 0 ? "RESULT PASS" : "RESULT FAIL " + fails);
        log.Close();
        Environment.Exit(fails == 0 ? 0 : 1);
        return 0;
    }

    static void Run(string exe, string oldExe, string shot)
    {
        Assembly asm = Assembly.LoadFrom(exe);
        Type parser = asm.GetType("MeetingParser");
        L("exe " + exe + "  " + File.GetLastWriteTime(exe));

        // 1) 한글 수사: 입력 → 기대 시간(null = 시간 없음), 기대 장소(null = 보지 않음)
        string[][] kor = {
            new[] { "내일 두시 회의", "14:00", null },
            new[] { "두 시 반에 봬요", "14:30", null },
            new[] { "오후 두시", "14:00", null },
            new[] { "오후두시", "14:00", null },
            new[] { "오전 열한시", "11:00", null },
            new[] { "열두시 점심", "12:00", null },
            new[] { "열시 30분", "10:30", null },
            new[] { "아홉시까지", "09:00", null },
            new[] { "저녁 일곱시", "19:00", null },
            new[] { "세시쯤 회의실", "15:00", null },
            new[] { "다섯시", "17:00", null },
            new[] { "한시에 봐요", "13:00", null },
            new[] { "여섯 시 반부터", "18:30", null },
            new[] { "오전 열두시", "00:00", null },
            new[] { "낮 열두시", "12:00", null },
            new[] { "밤 열시", "22:00", null },
            new[] { "여덟시 정각", "08:00", null },
            new[] { "네시 이후", "16:00", null },
            new[] { "두시가 좋아요", "14:00", null },
            new[] { "두시도 괜찮아요", "14:00", null },
            new[] { "3시가 좋아요", "15:00", null },
            new[] { "한 시간 회의", null, null },
            new[] { "두시간 걸려요", null, null },
            new[] { "세 시간 회의", null, null },
            new[] { "네시간", null, null },
            new[] { "한시적 운영", null, null },
            new[] { "세시봉", null, null },
            new[] { "네 시작할게요", null, null },
            new[] { "모두 시청", null, null },
            new[] { "아흔두시", null, null },
            new[] { "두시 15:00 회의", "14:00", null },
            new[] { "15:00 두시 회의", "15:00", null },
            new[] { "홍길동 (오후 1:23) : 내일 두시에 3층 회의실에서 주간회의 하시죠", "14:00", "3층 회의실" },
        };
        L("== 한글 수사 ==");
        foreach (string[] c in kor)
        {
            string r = Parse(parser, c[0]);
            string time = TimeOnly(r);
            bool ok = time == (c[1] ?? "-");
            if (c[2] != null) ok &= r.EndsWith("| " + c[2]);
            Check("kor", ok, c[0] + "  →  " + r + "   (기대 " + (c[1] ?? "시간 없음") + (c[2] != null ? ", 장소 " + c[2] : "") + ")");
        }
        // 메신저 형식은 날짜(내일)도 확인
        Check("messenger date = 내일", Parse(parser, kor[kor.Length - 1][0]).StartsWith("10/06 "), "");

        // 2) 숫자 시각 회귀: 이전 exe와 결과 전체 비교
        string[] num = {
            "14:00 회의", "2시 반", "오후 3시", "3시", "3시 30분", "2:30", "09:00 회의", "12시 점심", "오전 12시", "밤 9시", "낮 2시",
            "2시간 회의", "3시회의", "3시 반 회의", "오전 10시 30분 주간회의 7층 대회의실",
            "[회의 참석 요청 알림] 2026-10-02(금) 14:00~15:00 MPIS 회의 702-1호",
            "10/2 오후 2시 회의 603호", "홍길동 (18:04:05) : 내일 3시 7층 대회의실에서 봬요",
            "홍길동 (오후 1:23) : 다음주 화요일 10시 반 회의", "10월 7일 (수) 오후 4시 신규 프로젝트 킥오프 (8층 소회의실)",
            "네 알겠습니다 3시에 봬요", "네 시작합니다 3시", "모두 시작 4시", "한시적 운영 2시",
        };
        L("== 숫자 시각 회귀 ==");
        Type oldParser = oldExe == null ? null : Assembly.LoadFile(oldExe).GetType("MeetingParser");
        if (oldParser == null) L("(이전 exe 없음: 결과만 기록)");
        foreach (string c in num)
        {
            string r = Parse(parser, c);
            if (oldParser == null) { L("     " + c + "  →  " + r); continue; }
            string o = Parse(oldParser, c);
            Check("same", r == o, c + "  →  " + r + (r == o ? "" : "   (이전 " + o + ")"));
        }
        // 의도한 변경: [반] 뒤에 조사(반에)가 붙어도 30분
        foreach (string c in new[] { "2시 반에 봬요", "3시 반까지" })
            L("     " + c + "  →  " + Parse(parser, c) + (oldParser != null ? "   (이전 " + Parse(oldParser, c) + ")" : ""));

        if (shot != null) Screenshot(asm, shot);
    }

    static void Screenshot(Assembly asm, string shot)
    {
        string here = Path.GetDirectoryName(Application.ExecutablePath);
        string data = Path.Combine(here, "data30");
        Directory.CreateDirectory(data);
        File.Copy(Path.Combine(here, "data", "config.json"), Path.Combine(data, "config.json"), true);
        if (File.Exists(Path.Combine(data, "schedule.json"))) File.Delete(Path.Combine(data, "schedule.json"));
        File.WriteAllText(Path.Combine(data, "state.json"), "{\"opacity\":100,\"topMost\":false,\"calendarOpen\":true,\"calendarView\":\"week\",\"theme\":\"default\",\"decor\":true,\"x\":-6000,\"y\":100}", new UTF8Encoding(false));
        var form = (Form)Activator.CreateInstance(asm.GetType("DeckForm"), BF, null, new object[] { Path.Combine(data, "config.json") }, null);
        form.HandleCreated += delegate
        {
            int one = 1;
            DwmSetWindowAttribute(form.Handle, 13, ref one, 4); // DWMWA_CLOAK
            SetWindowLong(form.Handle, -20, GetWindowLong(form.Handle, -20) | 0x20);
        };
        form.Show();
        Pump(200);
        string tipText = ((ToolTip)Get(form, "tip")).GetToolTip((Control)Get(form, "pasteButton"));
        Check("paste button tooltip", tipText == "회의 일정 붙여넣기", "\"" + tipText + "\"");

        Func<DateTime, bool> noHoliday = delegate { return false; };
        var paste = (Form)Activator.CreateInstance(asm.GetType("PasteForm"), BF, null, new object[] { "", Today, Today, noHoliday }, null);
        Check("paste dialog title", paste.Text == "회의 일정 붙여넣기", "\"" + paste.Text + "\"");
        Check("no Cue member", asm.GetType("CueTextBox").GetField("Cue", BF) == null, "");
        paste.StartPosition = FormStartPosition.Manual;
        paste.Location = new Point(-6000, 400);
        paste.Show();
        Pump(400);
        using (var bmp = new Bitmap(paste.Width, paste.Height, PixelFormat.Format32bppArgb))
        {
            using (Graphics g = Graphics.FromImage(bmp))
            {
                IntPtr hdc = g.GetHdc();
                PrintWindow(paste.Handle, hdc, 2); // PW_RENDERFULLCONTENT
                g.ReleaseHdc(hdc);
            }
            Directory.CreateDirectory(Path.GetDirectoryName(shot));
            bmp.Save(shot, ImageFormat.Png);
        }
        L("screenshot " + shot);
        paste.Close();
        form.Close();
    }
}
