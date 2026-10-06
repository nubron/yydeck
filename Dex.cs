using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

class DeckForm : Form
{
    const int WS_EX_NOACTIVATE = 0x08000000, WS_EX_TOOLWINDOW = 0x80, WS_EX_APPWINDOW = 0x40000, WS_MINIMIZEBOX = 0x20000;
    const int WM_SYSCOMMAND = 0x112, SC_MINIMIZE = 0xF020, SC_RESTORE = 0xF120, WM_ACTIVATE = 0x6, WA_ACTIVE = 1, WM_SIZE = 0x5, SIZE_MINIMIZED = 1, WM_SETICON = 0x80;
    const int WM_NCHITTEST = 0x84, WM_NCLBUTTONDBLCLK = 0xA3, WM_NCRBUTTONUP = 0xA5, WM_MOUSEACTIVATE = 0x21, HTCLIENT = 1, HTCAPTION = 2;
    const int pad = 8, gap = 6, minWidth = 354;
    const int TitleTop = 6, TitleHeight = TitleTop + 28 + pad; // 한 줄 제목줄: 위 6 + 버튼 28 + 아래 8 (끌어서 창 이동)
    internal const string AppName = "YY DECK";
    const int CheckWidth = 28; // 할 일 행 왼쪽의 체크박스 칸 너비
    const int SliderWidth = 60; // 제목줄 투명도 슬라이더(숫자 표시 없음)

    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10;
    static readonly IntPtr HWND_TOPMOST = (IntPtr)(-1), HWND_NOTOPMOST = (IntPtr)(-2);
    delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEventProc proc, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
    delegate IntPtr MouseHookProc(int code, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, MouseHookProc proc, IntPtr module, uint tid);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr hook);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point p);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hWnd, uint cmd);
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder name, int size);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
    const int WM_EXITSIZEMOVE = 0x232;
    // 두 번째 실행이 숨겨진 첫 창을 보이게 할 때 HWND_BROADCAST로 보내는 메시지(숨겨진 창은 MainWindowHandle로 못 찾음)
    static readonly int ShowMessage = RegisterWindowMessage("YYDeck_Show");
    // Windows 시작 시 자동 실행: HKCU\<RunKey>의 값 YYDeck = "<exe 전체 경로>". 테스트에서는 다른 키로 바꾼다.
    internal static string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "YYDeck";

    readonly string configPath;
    readonly string statePath;
    readonly string schedulePath;
    Dictionary<string, object> config;
    List<object> current;
    readonly Stack<List<object>> history = new Stack<List<object>>();
    readonly ContextMenuStrip menu = new ContextMenuStrip(), buttonMenu = new ContextMenuStrip(), todoMenu = new ContextMenuStrip();
    readonly ToolStripMenuItem exitItem, buttonExitItem, moveUpItem, moveDownItem;
    Dictionary<string, object> menuTarget; // 버튼 메뉴를 띄운 버튼
    Todo menuTodo; // 할 일 메뉴를 띄운 항목
    Todo editing; // 더블클릭으로 수정 중인 항목(없으면 null)
    int hoverRow = -1; // 마우스가 올라간 목록 줄(없으면 -1). 그 줄 오른쪽 끝에 [✕]를 그린다
    bool hoverDelete; // 마우스가 그 [✕] 위에 있으면 true(danger 색)
    bool searching; // 일정 검색 중(Ctrl+F·우클릭 [일정 검색]): 입력칸이 검색칸, 목록은 모든 날짜의 일치 항목(Hit)
    // 할 일을 다른 날로 옮기기: 끌어다 놓는 항목(dragTodo), 우클릭 [다른 날로 옮기기]의 날짜 고르기 중인 항목(pickTodo, 없으면 null)과 그때 보던 날짜
    Todo dragTodo, pickTodo;
    DateTime pickFrom;
    // 끌기·날짜 고르기 중에만 돌며 Esc를 본다(창이 활성이 아니어도 되게 GetAsyncKeyState). 테스트에서 EscDown을 바꿔 끼운다.
    readonly System.Windows.Forms.Timer escTimer = new System.Windows.Forms.Timer { Interval = 50 };
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    internal static Func<bool> EscDown = delegate { return (GetAsyncKeyState(0x1B) & 0x8000) != 0; };
    static readonly object PlusSlot = new object(); // [+] 칸 자리

    // 버튼은 grid 안에만 만들어서, 폴더 이동 때 제목줄과 달력이 지워지지 않게 한다.
    readonly Panel grid = new Panel();
    readonly Panel calendarPanel = new Panel();
    readonly CalendarView calendar = new CalendarView();
    readonly Box scheduleCard = new Box(Box.Card), listFrame = new Box(Box.List), inputFrame = new Box(Box.Input);
    readonly TodoList scheduleList = new TodoList();
    readonly TextBox scheduleInput = new TextBox();
    readonly DeckButton calendarButton, topMostButton, minimizeButton, closeButton, addButton, lunchButton;
    readonly DeckButton pasteButton; // 입력줄 [↻] 왼쪽: 복사한 회의 일정(메일 알림·메신저)을 해석해서 확인 창을 띄운다
    // [할일] 순환 버튼: 0 할일(기본), 1 점심, 2 저녁. 누를 때마다 다음 상태. 추가·수정 시작·Esc·날짜 바꿈이면 기본으로.
    int meal;
    static readonly string[] MealNames = { "할일", "점심", "저녁" };
    // 입력줄의 [↻]: 새로 추가할 할 일의 반복 규칙(null = 반복 없음)과 종료일(null = 없음). 추가하면 반복 없음으로 돌아간다.
    readonly DeckButton repeatButton;
    readonly ContextMenuStrip repeatMenu = new ContextMenuStrip();
    readonly ToolStripMenuItem[] newRuleItems = new ToolStripMenuItem[6]; // [반복 없음] + Rules
    readonly ToolStripMenuItem newUntilItem, newNoUntilItem;
    string newRule, newUntil;
    // 수정 중 [↻]에서 고른 규칙·종료일(보류). editPending이면 [저장]·Enter 때 text와 함께 적용하고, Esc·날짜 바꿈이면 버린다.
    string editRule, editUntil;
    bool editPending;
    // 할 일 메뉴에서 반복 항목일 때만 보이는 [반복 변경 ▸] [종료일 설정…] [종료일 없음], 일반 항목일 때만 보이는 [반복으로 바꾸기 ▸]
    readonly ToolStripMenuItem changeRuleItem, untilItem, noUntilItem, convertItem;
    readonly ToolStripSeparator repeatSeparator = new ToolStripSeparator();
    readonly Slider opacityBar = new Slider();
    readonly ToolTip tip = new ToolTip(), deckTip = new ToolTip(); // 제목줄·입력줄 버튼 / 덱 버튼(Render마다 다시 붙임)
    bool calendarOpen;
    bool dwmFrame; // Win11 DWM이 둥근 모서리와 테두리를 그리면 true, 아니면 직접 1px 테두리를 그린다

    Dictionary<string, List<Todo>> schedule = new Dictionary<string, List<Todo>>();
    List<Repeat> repeats = new List<Repeat>();
    readonly List<string> holidays = new List<string>(); // 휴일로 체크한 날짜(yyyy-MM-dd). 그날은 반복 일정을 숨기고 회의 알림을 하지 않는다
    bool scheduleBroken;
    bool scheduleV1; // 불러온 파일이 예전 형식(맨 위가 날짜 키)이면 true. 처음 v2로 덮어쓰기 전에 .v1.bak으로 복사해 둔다
    IntPtr previousWindow; // 입력칸을 누르기 전에 활성이던 창
    // 테스트용: DEX_DATE=yyyy-MM-dd가 있으면 날짜만 그날로 바꾼다(시각은 지금). 계절 테마 확인용
    static readonly string ForcedDate = Environment.GetEnvironmentVariable("DEX_DATE");
    internal static Func<DateTime> Now = delegate
    {
        DateTime d;
        if (ForcedDate != null && DateTime.TryParseExact(ForcedDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d + DateTime.Now.TimeOfDay;
        return DateTime.Now;
    }; // 테스트에서 시각을 바꿔 넣을 수 있게 한다
    // 테마: state.json의 "theme"(auto 계절 자동 | spring | summer | autumn | winter | default 기본)과 "decor"(장식 표시)
    internal static readonly string[] ThemeKeys = { "auto", null, "spring", "summer", "autumn", "winter", null, "default" };
    static readonly string[] ThemeNames = { "계절 자동", null, "봄", "여름", "가을", "겨울", null, "기본" };
    string themeChoice = "auto";
    // 밝기: state.json의 "brightness"(system Windows 따라가기 | light 밝게 | dark 어둡게). 모든 테마에 적용
    internal static readonly string[] BrightnessKeys = { "system", "light", "dark" };
    static readonly string[] BrightnessNames = { "Windows 따라가기", "밝게", "어둡게" };
    string brightness = "system";
    bool decorOn = true;
    int appliedSeason = -2, appliedDecor = -1; // ApplyTheme이 마지막으로 고른 계절(-1 기본)과 장식(Decor.Kind)
    readonly List<ToolStripDropDownMenu> themeDrops = new List<ToolStripDropDownMenu>();
    readonly System.Windows.Forms.Timer dayTimer = new System.Windows.Forms.Timer();
    // 회의 알림: 30초마다 오늘의 "H:mm ..." 미완료 항목을 보고 시작 AlertLead분 전부터 시작 전까지 한 번 띄운다.
    const int AlertLead = 20;
    readonly System.Windows.Forms.Timer alertTimer = new System.Windows.Forms.Timer { Interval = 30000 };
    readonly HashSet<string> alerted = new HashSet<string>(); // 이미 띄운 "날짜|반복 id|내용"(메모리에만)
    internal readonly List<AlertForm> alerts = new List<AlertForm>(); // 떠 있는 알림 창(아래에서부터 쌓인 순서)
    internal static bool AlertSound = true; // 테스트에서 끈다
    static readonly Regex TimePrefix = new Regex(@"^([01]?\d|2[0-3]):([0-5]\d)(?!\d)");
    WinEventProc foregroundProc; // 훅이 쓰는 동안 GC가 지우지 않게 붙들어 둔다
    IntPtr foregroundHook;
    MouseHookProc mouseProc; // 위와 같은 이유로 붙들어 둔다
    IntPtr mouseHook;
    readonly ClickFilter clickFilter;
    const int LunchWidth = 44; // [할일] / [점심] / [저녁]: 글자 + 좌우 여백
    Point? savedLocation; // state.json의 x, y(없으면 null)
    bool shown; // OnShown 뒤면 true(그 전의 Location은 아직 자리를 잡지 않은 값)
    // 트레이 아이콘: 트레이로 최소화했을 때만 보인다. 메뉴 [열기] [Windows 시작 시 자동 실행] / [종료]
    readonly NotifyIcon tray = new NotifyIcon { Text = AppName };
    readonly ContextMenuStrip trayMenu = new ContextMenuStrip();
    readonly ToolStripMenuItem trayExitItem;
    // 닭 아이콘 핸들: 트레이(작은 아이콘 크기), 창 작은 아이콘 16, 창 큰 아이콘(작업 표시줄·Alt+Tab, 32 또는 48). 닫을 때 DestroyIcon.
    IntPtr trayIconHandle, smallIconHandle, bigIconHandle;
    bool inputActivation; // ActivateForInput이 스스로 활성화하는 동안 true(작업 표시줄 클릭으로 보지 않게)

    public DeckForm(string configPath)
    {
        this.configPath = configPath;
        statePath = Path.Combine(Path.GetDirectoryName(configPath), "state.json");
        schedulePath = Path.Combine(Path.GetDirectoryName(configPath), "schedule.json");
        Text = AppName;
        TopMost = true;
        FormBorderStyle = FormBorderStyle.None; // Windows 제목 표시줄 대신 맨 위 한 줄 제목줄을 직접 그린다
        MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        Font = Fonts.Ui;

        // 단축키·폴더 묶음 버튼의 메뉴: [편집] [삭제] [앞으로] [뒤로] 아래에 기본 메뉴가 이어진다.
        buttonMenu.Items.Add("편집", null, delegate { Later(delegate { EditButton(menuTarget); }); });
        buttonMenu.Items.Add("삭제", null, delegate { Later(delegate { ConfirmDelete(menuTarget); }); });
        moveUpItem = (ToolStripMenuItem)buttonMenu.Items.Add("앞으로", null, delegate { Later(delegate { MoveButton(menuTarget, -1); }); });
        moveDownItem = (ToolStripMenuItem)buttonMenu.Items.Add("뒤로", null, delegate { Later(delegate { MoveButton(menuTarget, 1); }); });
        buttonMenu.Items.Add(new ToolStripSeparator());
        buttonMenu.Opening += delegate (object s, System.ComponentModel.CancelEventArgs e)
        {
            menuTarget = buttonMenu.SourceControl == null ? null : buttonMenu.SourceControl.Tag as Dictionary<string, object>;
            if (menuTarget == null) { e.Cancel = true; return; }
            int i = current.IndexOf(menuTarget);
            moveUpItem.Enabled = i > 0;
            moveDownItem.Enabled = i >= 0 && i < current.Count - 1;
        };
        exitItem = AddCommonItems(menu);
        buttonExitItem = AddCommonItems(buttonMenu);
        // 트레이 메뉴: [열기] [Windows 시작 시 자동 실행] / [종료]
        trayMenu.Font = Fonts.Ui;
        trayMenu.ShowImageMargin = false;
        trayMenu.ShowCheckMargin = true;
        trayMenu.Items.Add("열기", null, delegate { Later(ShowDeck); });
        var trayAutoItem = AddAutoStartItem(trayMenu);
        trayMenu.Items.Add(new ToolStripSeparator());
        trayExitItem = (ToolStripMenuItem)trayMenu.Items.Add("종료", null, delegate { Close(); });
        foreach (ToolStripItem item in trayMenu.Items) item.Padding = new Padding(8, 4, 8, 4);
        trayMenu.Opening += delegate { trayAutoItem.Checked = AutoStartOn(); };
        tray.ContextMenuStrip = trayMenu;
        tray.DoubleClick += delegate { ShowDeck(); };
        // 할 일 항목의 메뉴: [수정] [내일로 미루기] [다른 날로 옮기기] [삭제]. 빈 곳은 기본 메뉴(scheduleList.MouseDown에서 고른다).
        // [삭제] 앞에 반복 항목이면 [반복 변경 ▸] [종료일 설정…] [종료일 없음], 일반 항목이면 [반복으로 바꾸기 ▸]가 더 보인다.
        todoMenu.Font = Fonts.Ui;
        todoMenu.ShowImageMargin = false;
        todoMenu.Items.Add("수정", null, delegate { Later(delegate { BeginEdit(menuTodo); }); });
        todoMenu.Items.Add("내일로 미루기", null, delegate { PostponeTodo(menuTodo); });
        todoMenu.Items.Add("다른 날로 옮기기", null, delegate { Todo todo = menuTodo; Later(delegate { StartPick(todo); }); });
        changeRuleItem = new ToolStripMenuItem("반복 변경");
        foreach (string rule in Rules)
        {
            string r = rule;
            var item = (ToolStripMenuItem)changeRuleItem.DropDownItems.Add("", null, delegate { ChangeRule(menuTodo, r); });
            item.Tag = r;
            item.Padding = new Padding(8, 4, 8, 4);
        }
        var ruleDrop = (ToolStripDropDownMenu)changeRuleItem.DropDown;
        ruleDrop.Font = Fonts.Ui;
        ruleDrop.ShowImageMargin = false;
        ruleDrop.ShowCheckMargin = true;
        untilItem = new ToolStripMenuItem("종료일 설정…", null, delegate { Later(delegate { PickUntil(menuTodo); }); });
        noUntilItem = new ToolStripMenuItem("종료일 없음", null, delegate { SetUntil(menuTodo, null); });
        convertItem = new ToolStripMenuItem("반복으로 바꾸기");
        foreach (string rule in Rules)
        {
            string r = rule;
            var item = (ToolStripMenuItem)convertItem.DropDownItems.Add("", null, delegate
            {
                Todo todo = menuTodo;
                Later(delegate { if (todo == editing) CancelEdit(); ConvertToRepeat(todo, r, null, todo.text); });
            });
            item.Tag = r;
            item.Padding = new Padding(8, 4, 8, 4);
        }
        var convertDrop = (ToolStripDropDownMenu)convertItem.DropDown;
        convertDrop.Font = Fonts.Ui;
        convertDrop.ShowImageMargin = false;
        todoMenu.Items.AddRange(new ToolStripItem[] { repeatSeparator, changeRuleItem, untilItem, noUntilItem, convertItem, new ToolStripSeparator() });
        todoMenu.Items.Add("삭제", null, delegate { Later(delegate { DeleteTodo(menuTodo); }); });
        foreach (ToolStripItem item in todoMenu.Items) item.Padding = new Padding(8, 4, 8, 4);
        todoMenu.Opening += delegate
        {
            Repeat r = menuTodo == null ? null : menuTodo.repeat;
            changeRuleItem.Visible = untilItem.Visible = noUntilItem.Visible = r != null;
            convertItem.Visible = r == null;
            if (r == null)
            {
                foreach (ToolStripMenuItem item in convertItem.DropDownItems) item.Text = RuleLabel((string)item.Tag, calendar.SelectedDate);
                return;
            }
            DateTime start = ParseDay(r.start);
            foreach (ToolStripMenuItem item in changeRuleItem.DropDownItems)
            {
                item.Text = RuleLabel((string)item.Tag, start);
                item.Checked = (string)item.Tag == r.rule;
            }
            untilItem.Text = UntilMenuText(r.until);
            noUntilItem.Enabled = r.until != null;
        };

        // 입력줄 [↻]의 메뉴: 반복 없음 / 매일 / 평일 / 매주·매월·매년(시작일 기준 문구) / 종료일 설정… / 종료일 없음.
        // 새 항목이면 선택한 날짜 기준, 수정 중이면 그 항목 기준(RepeatStart)이고 고른 것은 저장할 때까지 보류한다(ChooseRepeat).
        repeatMenu.Font = Fonts.Ui;
        repeatMenu.ShowImageMargin = false;
        repeatMenu.ShowCheckMargin = true;
        for (int i = 0; i < newRuleItems.Length; i++)
        {
            string r = i == 0 ? null : Rules[i - 1];
            newRuleItems[i] = (ToolStripMenuItem)repeatMenu.Items.Add("", null, delegate { ChooseRepeat(r, r == null ? null : MenuUntil()); });
        }
        repeatMenu.Items.Add(new ToolStripSeparator());
        newUntilItem = (ToolStripMenuItem)repeatMenu.Items.Add("종료일 설정…", null, delegate { Later(PickNewUntil); });
        newNoUntilItem = (ToolStripMenuItem)repeatMenu.Items.Add("종료일 없음", null, delegate { ChooseRepeat(MenuRule(), null); });
        foreach (ToolStripItem item in repeatMenu.Items) item.Padding = new Padding(8, 4, 8, 4);
        repeatMenu.Opening += delegate
        {
            string rule = MenuRule(), until = MenuUntil();
            for (int i = 0; i < newRuleItems.Length; i++)
            {
                string r = i == 0 ? null : Rules[i - 1];
                newRuleItems[i].Text = RuleLabel(r, RepeatStart());
                newRuleItems[i].Checked = r == rule;
            }
            newRuleItems[0].Enabled = editing == null || editing.repeat == null; // 반복 항목 수정 중에는 반복을 없애지 않는다
            newUntilItem.Text = UntilMenuText(until);
            newUntilItem.Enabled = rule != null; // 종료일은 반복을 고른 뒤에만 정한다
            newNoUntilItem.Enabled = until != null;
        };
        ContextMenuStrip = menu;
        grid.ContextMenuStrip = menu;
        calendarPanel.ContextMenuStrip = menu;

        // 제목줄: YY DECK(OnPaint에서 그림) ... 빈 곳 ... [달력] [자물쇠] 슬라이더 [–] [×]. 위치는 UpdateLayout에서 정한다.
        calendarButton = SmallButton(this, 0, 30);
        calendarButton.Glyph = Glyphs.Calendar;
        topMostButton = SmallButton(this, 0, 30);
        topMostButton.Lock = true;
        tip.ShowAlways = deckTip.ShowAlways = true; // 창이 활성화되지 않으므로(WS_EX_NOACTIVATE) 비활성 창에서도 보이게 한다
        opacityBar.ContextMenuStrip = menu;
        Controls.Add(opacityBar);
        minimizeButton = SmallButton(this, 0, 28);
        minimizeButton.MinimizeBox = true;
        tip.SetToolTip(minimizeButton, "트레이로 최소화");
        closeButton = SmallButton(this, 0, 28);
        closeButton.CloseBox = true;

        // 달력 아래: 일정 카드(제목, 목록, [할일] 입력칸 [추가])
        calendar.ContextMenuStrip = menu;
        calendarPanel.Controls.Add(calendar);
        scheduleCard.ContextMenuStrip = menu;
        scheduleCard.HolidayClick += delegate { ToggleHoliday(); };
        calendarPanel.Controls.Add(scheduleCard);
        scheduleList.BorderStyle = BorderStyle.None;
        scheduleList.DrawMode = DrawMode.OwnerDrawFixed;
        scheduleList.ItemHeight = 28;
        scheduleList.IntegralHeight = false;
        scheduleList.TabStop = false;
        scheduleList.DrawItem += DrawScheduleItem;
        listFrame.Controls.Add(scheduleList);
        scheduleCard.Controls.Add(listFrame);
        scheduleInput.BorderStyle = BorderStyle.None;
        scheduleInput.TabStop = false; // 시작할 때 저절로 포커스를 받지 않게 한다
        scheduleInput.HandleCreated += delegate { SetMeal(meal); }; // 안내 글(EM_SETCUEBANNER)
        scheduleInput.GotFocus += delegate { inputFrame.Focused2 = true; };
        scheduleInput.LostFocus += delegate { inputFrame.Focused2 = false; };
        inputFrame.Controls.Add(scheduleInput);
        scheduleCard.Controls.Add(inputFrame);
        lunchButton = SmallButton(scheduleCard, 0, LunchWidth);
        lunchButton.Meal = true;
        addButton = SmallButton(scheduleCard, 0, 30);
        addButton.Glyph = Glyphs.Add;
        addButton.Primary = true;
        tip.SetToolTip(addButton, "추가");
        repeatButton = SmallButton(scheduleCard, 0, 30);
        repeatButton.Glyph = Glyphs.Repeat;
        pasteButton = SmallButton(scheduleCard, 0, 30);
        pasteButton.Glyph = Glyphs.Paste;
        tip.SetToolTip(pasteButton, "회의 일정 붙여넣기");
        SetMeal(0);

        Controls.Add(grid);
        Controls.Add(calendarPanel);
        // 계절 장식은 창 바탕(제목줄·여백)과 두 패널 바탕(카드 사이 틈·덱 빈칸)에 나눠 그린다(PaintDecor)
        grid.Paint += delegate (object s, PaintEventArgs e) { PaintDecor(e.Graphics, grid); };
        calendarPanel.Paint += delegate (object s, PaintEventArgs e) { PaintDecor(e.Graphics, calendarPanel); };

        LoadState();
        calendar.Today = Now().Date;
        LoadSchedule();
        ApplyTheme(IsDark());
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        calendarButton.Click += delegate { calendarOpen = !calendarOpen; calendarPanel.Visible = calendarOpen; UpdateToolbar(); ResizeAnchored(); SaveState(); };
        topMostButton.Click += delegate { SetTopMost(!TopMost); UpdateToolbar(); SaveState(); };
        minimizeButton.Click += delegate { Later(HideDeck); };
        closeButton.Click += delegate { Close(); };
        opacityBar.ValueChanged += delegate { Opacity = opacityBar.Value / 100.0; SaveState(); };
        calendar.DateChanged += delegate { EndSearch(); CancelEdit(); SetMeal(0); ShowSchedule(); UpdateRepeatButton(); };
        calendar.ViewChanged += delegate { UpdateMarks(); ResizeAnchored(); SaveState(); };
        scheduleInput.MouseDown += delegate { ActivateForInput(); };
        inputFrame.MouseDown += delegate (object s, MouseEventArgs e)
        {
            if (searching && e.X >= inputFrame.Width - 22) EndSearch(); // 검색칸 오른쪽 ✕
            else ActivateForInput();
        };
        scheduleInput.TextChanged += delegate { if (searching) ShowSearch(); };
        // 검색 중: Enter 그 날짜로 이동, Esc 검색 종료, ↑↓ 결과 선택 이동(커서는 검색칸에 그대로)
        scheduleInput.KeyDown += delegate (object s, KeyEventArgs e)
        {
            if (searching)
            {
                int i = scheduleList.SelectedIndex, n = scheduleList.Items.Count;
                if (e.KeyCode == Keys.Enter) GoToHit(scheduleList.SelectedItem as Hit);
                else if (e.KeyCode == Keys.Escape) EndSearch();
                else if (e.KeyCode == Keys.Up && n > 0) scheduleList.SelectedIndex = Math.Max(0, i - 1);
                else if (e.KeyCode == Keys.Down && n > 0) scheduleList.SelectedIndex = Math.Min(n - 1, i + 1);
                else return;
                e.SuppressKeyPress = true;
                return;
            }
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddSchedule(); }
            else if (e.KeyCode == Keys.Escape && (editing != null || meal != 0)) { e.SuppressKeyPress = true; CancelEdit(); SetMeal(0); }
        };
        // 체크박스 칸을 누르면 완료/미완료를 바꾼다. 창은 활성화하지 않는다(WS_EX_NOACTIVATE 그대로).
        // 우클릭은 항목 위면 그 항목을 고르고 할 일 메뉴를, 빈 곳이면 기본 메뉴를 띄운다.
        // 마우스가 올라간 줄 오른쪽 끝의 [✕]를 누르면 우클릭 [삭제]처럼 지운다(두 번째 누름은 무시해서 연달아 두 개를 지우지 않게).
        scheduleList.MouseDown += delegate (object s, MouseEventArgs e)
        {
            if (searching && e.Button == MouseButtons.Left && ContainsFocus) Later(delegate { scheduleInput.Focus(); }); // 결과를 눌러도 커서는 검색칸에
            Todo todo = TodoAt(e.Location);
            if (e.Button == MouseButtons.Left && todo != null && InDelete(scheduleList.GetItemRectangle(scheduleList.Items.IndexOf(todo)), e.Location))
            {
                if (e.Clicks == 1) Later(delegate { DeleteTodo(todo); });
                return;
            }
            if (e.Button == MouseButtons.Left && e.X < CheckWidth && todo != null) ToggleTodo(todo);
            // 체크박스·✕ 밖의 한 번 누름은 끌기 후보(검색 결과는 todo가 null). 실제 끌기는 TodoList가 DragSize를 넘을 때 시작한다.
            if (e.Button == MouseButtons.Left && e.Clicks == 1 && e.X >= CheckWidth && todo != null) { dragTodo = todo; scheduleList.Press = e.Location; }
            if (e.Button == MouseButtons.Right)
            {
                menuTodo = todo;
                if (todo != null) scheduleList.SelectedItem = todo;
                scheduleList.ContextMenuStrip = todo != null ? todoMenu : menu;
            }
        };
        scheduleList.MouseDoubleClick += delegate (object s, MouseEventArgs e)
        {
            int row = scheduleList.IndexFromPoint(e.Location);
            if (searching)
            {
                if (e.Button == MouseButtons.Left && row >= 0 && scheduleList.GetItemRectangle(row).Contains(e.Location)) GoToHit(scheduleList.Items[row] as Hit);
                return;
            }
            Todo todo = TodoAt(e.Location);
            if (e.Button == MouseButtons.Left && e.X >= CheckWidth && todo != null && !InDelete(scheduleList.GetItemRectangle(scheduleList.Items.IndexOf(todo)), e.Location)) BeginEdit(todo);
        };
        scheduleList.MouseMove += delegate (object s, MouseEventArgs e) { UpdateHover(e.Location); };
        scheduleList.MouseLeave += delegate { SetHover(-1, false); };
        // 할 일 끌기: 끄는 동안 놓을 날짜 칸에 accent 테두리, 커서는 이동. 달력 날짜 칸에 놓으면 그날로 옮긴다(놓기 처리가 끝난 뒤).
        scheduleList.DragMove = delegate (Point p) { SetHover(-1, false); calendar.Target = DropDay(p); Cursor.Current = Cursors.SizeAll; escTimer.Start(); };
        scheduleList.DragEnd = delegate (Point? p)
        {
            DateTime? day = p == null ? null : DropDay(p.Value);
            Todo todo = dragTodo;
            calendar.Target = null;
            Cursor.Current = Cursors.Default;
            if (day != null) Later(delegate { MoveToDay(todo, day.Value, true); });
        };
        escTimer.Tick += delegate
        {
            if (!scheduleList.Dragging && pickTodo == null) escTimer.Stop();
            else if (EscDown()) { scheduleList.CancelDrag(); EndPick(); }
        };
        addButton.Click += delegate { AddSchedule(); };
        repeatButton.Click += delegate { repeatMenu.Show(repeatButton, new Point(0, repeatButton.Height)); };
        pasteButton.Click += delegate { Later(PasteMeeting); };
        UpdateRepeatButton();
        // [할일]: 누를 때마다 할일(기본) → 점심 → 저녁 → 할일. 점심·저녁이면 입력칸을 활성화한다(쓴 글자는 그대로, 커서는 끝).
        // 수정 중에는 아무것도 하지 않는다(수정 중인 글에 접두를 섞지 않음).
        lunchButton.Click += delegate
        {
            if (editing != null) return;
            SetMeal((meal + 1) % 3);
            if (meal == 0) return;
            ActivateForInput();
            scheduleInput.Select(scheduleInput.TextLength, 0);
        };

        EnableDrop(this);
        Application.AddMessageFilter(clickFilter = new ClickFilter(this));
        LoadConfig();
        UpdateLayout();
        // 저장된 위치의 제목줄이 어느 모니터 작업 영역에 충분히 보이면 그 자리에, 아니면 가운데(CenterScreen)에 띄운다.
        if (savedLocation.HasValue && TitleOnScreen(new Rectangle(savedLocation.Value, Size)))
        {
            StartPosition = FormStartPosition.Manual;
            Location = savedLocation.Value;
        }
        CreateIcons(); // 트레이 아이콘은 트레이로 최소화했을 때만 보인다(HideDeck)
        dayTimer.Tick += delegate { RefreshDay(); };
        RefreshDay();
        alertTimer.Tick += delegate { CheckAlerts(); };
    }

    // 오늘 알림 대상: 휴일이 아니면 일반 항목 + 오늘의 반복 중 미완료이고 "H:mm"으로 시작하는 것. 키 → (시작 시각, 내용).
    internal Dictionary<string, KeyValuePair<DateTime, string>> TodayMeetings(DateTime today)
    {
        var result = new Dictionary<string, KeyValuePair<DateTime, string>>();
        if (IsHoliday(today)) return result;
        string day = DayKey(today);
        List<Todo> items;
        var all = new List<Todo>();
        if (schedule.TryGetValue(day, out items) && items != null) all.AddRange(items);
        all.AddRange(Occurrences(repeats, today));
        foreach (Todo x in all)
        {
            Match m = TimePrefix.Match(x.text ?? "");
            if (x.done || !m.Success) continue;
            string key = day + "|" + (x.repeat != null ? x.repeat.id : "") + "|" + x.text;
            if (!result.ContainsKey(key))
                result[key] = new KeyValuePair<DateTime, string>(today.AddHours(int.Parse(m.Groups[1].Value)).AddMinutes(int.Parse(m.Groups[2].Value)), x.text);
        }
        return result;
    }

    // 시작 AlertLead분 전 ~ 시작 전이면 띄운다(앱을 늦게 켰거나 절전에서 깨어나도 시작 전이면 바로). 시작이 지났으면 띄우지 않는다.
    // 대상은 매번 지금 데이터로 다시 구하므로, 그사이 시간을 고쳤거나 완료했으면 키가 없어져 띄우지 않는다.
    internal void CheckAlerts()
    {
        DateTime now = Now();
        foreach (AlertForm a in alerts.ToArray()) a.UpdateRemaining(now); // 시작 5초 뒤면 닫히며 alerts에서 빠진다
        foreach (var kv in TodayMeetings(now.Date))
        {
            DateTime start = kv.Value.Key;
            if (now >= start || now < start.AddMinutes(-AlertLead) || !alerted.Add(kv.Key)) continue;
            ShowAlert(kv.Value.Value, start, now);
        }
    }

    void ShowAlert(string text, DateTime start, DateTime now)
    {
        var f = new AlertForm(text, start, now);
        f.FormClosed += delegate { alerts.Remove(f); LayoutAlerts(); };
        alerts.Add(f);
        LayoutAlerts();
        f.Show();
        if (AlertSound) System.Media.SystemSounds.Asterisk.Play();
    }

    // 작업 영역 오른쪽 아래에서 위로 쌓는다(먼저 뜬 것이 맨 아래). 하나가 닫히면 위의 것들이 내려온다.
    void LayoutAlerts()
    {
        Rectangle wa = Screen.PrimaryScreen.WorkingArea;
        int bottom = wa.Bottom - 12;
        foreach (AlertForm a in alerts)
        {
            a.Location = new Point(wa.Right - 12 - a.Width, bottom - a.Height);
            bottom -= a.Height + 8;
        }
    }

    // 날짜가 바뀌면 달력의 오늘 표시와 점 색(지난 미완료)을 다시 계산한다.
    // 다음 자정에 맞춰 깨어나되 길어도 1분마다 확인해서, 절전 해제나 시계 변경 뒤에도 곧 맞춰진다.
    internal void RefreshDay()
    {
        DateTime now = Now();
        if (calendar.Today != now.Date)
        {
            calendar.Today = now.Date;
            ShowSchedule();
            // 계절 자동이면 계절이, 겨울이면 12월 ↔ 1~2월 장식이 바뀌는 날 테마를 다시 칠한다
            int season = SeasonOf(themeChoice, now.Date);
            if (season != appliedSeason || DecorFor(season, now.Date) != appliedDecor) ApplyTheme(IsDark());
        }
        dayTimer.Interval = (int)Math.Min(60000, (now.Date.AddDays(1) - now).TotalMilliseconds + 200);
        dayTimer.Start();
    }

    // 기본 메뉴 항목(설정 파일 열기 / 트레이로 최소화 / Windows 시작 시 자동 실행 / 종료)을 붙이고 [종료] 항목을 돌려준다.
    // 자동 실행 체크는 메뉴를 열 때 레지스트리를 읽어 정한다.
    ToolStripMenuItem AddCommonItems(ContextMenuStrip m)
    {
        m.Font = Fonts.Ui;
        m.ShowImageMargin = false;
        m.ShowCheckMargin = true; // 자동 실행 체크 표시 자리
        m.Items.Add("일정 검색", null, delegate { Later(StartSearch); });
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("설정 파일 열기", null, delegate { Process.Start(configPath); });
        m.Items.Add(new ToolStripSeparator());
        // [테마 ▸] 계절 자동 / ─ / 봄 / 여름 / 가을 / 겨울 / ─ / 기본 / ─ / Windows 따라가기 / 밝게 / 어둡게(각각 고른 항목에 ✓) / ─ / 장식 표시(체크).
        var theme = new ToolStripMenuItem("테마");
        for (int i = 0; i < ThemeKeys.Length; i++)
        {
            string key = ThemeKeys[i];
            if (key == null) { theme.DropDownItems.Add(new ToolStripSeparator()); continue; }
            var item = (ToolStripMenuItem)theme.DropDownItems.Add(ThemeNames[i], null, delegate { SetThemeChoice(key); });
            item.Tag = key;
            item.Padding = new Padding(8, 4, 8, 4);
        }
        theme.DropDownItems.Add(new ToolStripSeparator());
        var brightItems = new List<ToolStripMenuItem>();
        for (int i = 0; i < BrightnessKeys.Length; i++)
        {
            string key = BrightnessKeys[i];
            var item = (ToolStripMenuItem)theme.DropDownItems.Add(BrightnessNames[i], null, delegate { SetBrightness(key); });
            item.Padding = new Padding(8, 4, 8, 4);
            brightItems.Add(item);
        }
        theme.DropDownItems.Add(new ToolStripSeparator());
        var decor = (ToolStripMenuItem)theme.DropDownItems.Add("장식 표시", null, delegate { SetDecor(!decorOn); });
        decor.Padding = new Padding(8, 4, 8, 4);
        var themeDrop = (ToolStripDropDownMenu)theme.DropDown;
        themeDrop.Font = Fonts.Ui;
        themeDrop.ShowImageMargin = false;
        themeDrop.ShowCheckMargin = true;
        themeDrops.Add(themeDrop);
        m.Items.Add(theme);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("트레이로 최소화", null, delegate { Later(HideDeck); });
        var auto = AddAutoStartItem(m);
        m.Items.Add(new ToolStripSeparator());
        var exit = (ToolStripMenuItem)m.Items.Add("종료", null, delegate { Close(); });
        foreach (ToolStripItem item in m.Items) item.Padding = new Padding(8, 4, 8, 4);
        m.Opening += delegate
        {
            auto.Checked = AutoStartOn();
            decor.Checked = decorOn;
            foreach (ToolStripItem item in theme.DropDownItems) if (item.Tag != null) ((ToolStripMenuItem)item).Checked = (string)item.Tag == themeChoice;
            for (int i = 0; i < brightItems.Count; i++) brightItems[i].Checked = BrightnessKeys[i] == brightness;
        };
        return exit;
    }

    // 테마 메뉴에서 고르면 바로 칠하고 state.json에 저장한다.
    internal void SetThemeChoice(string key)
    {
        themeChoice = key;
        SaveState();
        ApplyTheme(IsDark());
    }

    internal void SetBrightness(string key)
    {
        brightness = key;
        SaveState();
        ApplyTheme(IsDark());
    }

    internal void SetDecor(bool on)
    {
        decorOn = on;
        SaveState();
        ApplyTheme(IsDark());
    }

    // 고른 테마와 날짜로 계절을 정한다: -1 기본, 0 봄(3~5월), 1 여름(6~8월), 2 가을(9~11월), 3 겨울(12~2월).
    internal static int SeasonOf(string choice, DateTime day)
    {
        switch (choice)
        {
            case "spring": return 0;
            case "summer": return 1;
            case "autumn": return 2;
            case "winter": return 3;
            case "default": return -1;
            default: return day.Month == 12 || day.Month <= 2 ? 3 : (day.Month - 3) / 3;
        }
    }

    // 계절의 장식. 겨울은 달력 월로 12월이면 크리스마스, 그 밖(1~2월, 겨울을 고정한 다른 달)은 스키. 기본 테마는 없음.
    internal static int DecorFor(int season, DateTime day)
    {
        if (season < 0) return Decor.None;
        if (season == 3) return day.Month == 12 ? Decor.Xmas : Decor.Ski;
        return season + 1;
    }

    // [Windows 시작 시 자동 실행] 체크 항목. 누르면 메뉴를 열 때 본 상태의 반대로 바꾼다(다른 경로 값이면 꺼짐으로 보였으므로 지금 경로로 덮어씀).
    ToolStripMenuItem AddAutoStartItem(ContextMenuStrip m)
    {
        ToolStripMenuItem item = null;
        item = (ToolStripMenuItem)m.Items.Add("Windows 시작 시 자동 실행", null, delegate { bool on = !item.Checked; Later(delegate { SetAutoStart(on); }); });
        return item;
    }

    static string RunCommand { get { return "\"" + Application.ExecutablePath + "\""; } }

    // 값이 있고 데이터가 지금 exe의 "<경로>"와 같을 때만 켜짐. 읽지 못하면 꺼짐.
    internal static bool AutoStartOn()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey))
                return k != null && string.Equals(k.GetValue(RunName) as string, RunCommand, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    internal void SetAutoStart(bool on)
    {
        try
        {
            using (RegistryKey k = on ? Registry.CurrentUser.CreateSubKey(RunKey) : Registry.CurrentUser.OpenSubKey(RunKey, true))
            {
                if (k == null) return;
                if (on) k.SetValue(RunName, RunCommand);
                else k.DeleteValue(RunName, false);
            }
        }
        catch (Exception ex)
        {
            string reason = ex is UnauthorizedAccessException || ex is System.Security.SecurityException
                ? "레지스트리에 쓸 권한이 없습니다(보안 프로그램이 막았을 수 있음)." : ex.Message;
            ChoiceForm.Ask(Visible ? this : null, "Windows 시작 시 자동 실행을 " + (on ? "켜지" : "끄지") + " 못했습니다.\n" + reason, "확인");
        }
    }

    // 트레이로 최소화: 창을 감춰 작업 표시줄에서 빼고 트레이 아이콘을 보인다(알림 타이머·자정 갱신은 그대로 돌고, 알림 창은 따로 뜬다).
    // 복원: 트레이 아이콘을 감추고 창을 보인다(포커스는 가져가지 않고 맨 위로).
    void HideDeck() { Hide(); tray.Visible = true; }
    void ShowDeck() { Show(); BringToTop(); tray.Visible = false; }

    // 창 사각형의 제목줄이 어느 모니터 작업 영역과 제목줄 높이 전체, 폭 100px 이상 겹치면 true.
    static bool TitleOnScreen(Rectangle r)
    {
        var title = new Rectangle(r.X, r.Y, r.Width, TitleHeight);
        foreach (Screen s in Screen.AllScreens)
        {
            Rectangle i = Rectangle.Intersect(title, s.WorkingArea);
            if (i.Width >= 100 && i.Height >= TitleHeight) return true;
        }
        return false;
    }

    // 높이가 바뀌어(캘린더 펼치기·주/월 전환) 창 아래가 작업 영역 밖으로 나가면 위로 당긴다(위 끝은 작업 영역 위를 넘지 않게).
    void KeepInWorkArea()
    {
        if (!shown) return;
        Rectangle wa = Screen.FromRectangle(Bounds).WorkingArea;
        int y = Math.Max(wa.Top, Math.Min(Top, wa.Bottom - Height));
        if (y != Top) Top = y;
    }

    // 배치를 다시 해 높이가 바뀌면(캘린더 펼치기·주/월 전환·폴더 열고 닫기) 창 중심이 작업 영역 아래쪽 절반일 때는 아래 끝을, 위쪽 절반이면 위 끝을 고정한다.
    void ResizeAnchored()
    {
        int bottom = Bottom, height = Height;
        // 띄우기 전(생성자의 Render)에는 Screen.FromControl이 핸들을 만들어 버리므로 보지 않는다
        bool keepBottom = false;
        if (shown) { Rectangle wa = Screen.FromControl(this).WorkingArea; keepBottom = Top + Height / 2 >= wa.Top + wa.Height / 2; }
        UpdateLayout();
        if (Height == height) return;
        if (keepBottom) Top = bottom - Height;
        KeepInWorkArea();
    }

    // 닭 아이콘(테마와 무관한 고정 색)을 한 번 만든다. 트레이는 작은 아이콘 크기(16, 크면 32), 창은 작은 16 + 큰 32(크면 48).
    // Form.Icon은 큰 것으로 두고, WinForms가 보내는 WM_SETICON은 WndProc에서 크기별 핸들로 바꿔 끼운다(작은 아이콘을 늘이지 않게).
    void CreateIcons()
    {
        trayIconHandle = ChickenIcon.Create(SystemInformation.SmallIconSize.Width > 16 ? 32 : 16);
        smallIconHandle = ChickenIcon.Create(16);
        bigIconHandle = ChickenIcon.Create(SystemInformation.IconSize.Width > 32 ? 48 : 32);
        tray.Icon = Icon.FromHandle(trayIconHandle);
        Icon = Icon.FromHandle(bigIconHandle);
    }

    // 닫을 때(OnFormClosed)와 Dispose에서 부른다. 두 번째부터는 아무것도 하지 않는다. 창 아이콘 핸들은 창이 없어진 뒤(Dispose) 해제한다.
    void DisposeTray()
    {
        if (trayIconHandle == IntPtr.Zero) return;
        tray.Visible = false;
        tray.Dispose();
        DestroyIcon(trayIconHandle);
        trayIconHandle = IntPtr.Zero;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) DisposeTray();
        base.Dispose(disposing);
        if (!disposing || smallIconHandle == IntPtr.Zero) return;
        DestroyIcon(smallIconHandle);
        DestroyIcon(bigIconHandle);
        smallIconHandle = bigIconHandle = IntPtr.Zero;
    }

    // 메뉴가 닫히고 클릭 처리가 끝난 뒤에 실행한다(대화상자를 띄우거나 버튼을 다시 그릴 때).
    void Later(MethodInvoker action) { BeginInvoke(action); }

    DeckButton SmallButton(Control parent, int x, int width)
    {
        var b = new DeckButton();
        b.SetBounds(x, 0, width, 28);
        b.ContextMenuStrip = menu;
        parent.Controls.Add(b);
        return b;
    }

    // [고정]은 색과 함께 자물쇠 모양(잠김 켜짐 / 열림 꺼짐)으로 표시한다. [달력]은 펼쳐져 있으면 켜짐 바탕.
    void UpdateToolbar()
    {
        calendarButton.Checked = calendarOpen;
        tip.SetToolTip(calendarButton, calendarOpen ? "캘린더 접기" : "캘린더 펼치기");
        topMostButton.Checked = TopMost;
        tip.SetToolTip(topMostButton, "항상 위에 고정: " + (TopMost ? "켜짐" : "꺼짐"));
    }

    // 테스트용: DEX_THEME=dark|light가 있으면 시스템 테마 대신 그것을 쓴다.
    static bool SystemDark()
    {
        string forced = Environment.GetEnvironmentVariable("DEX_THEME");
        if (forced == "dark") return true;
        if (forced == "light") return false;
        try
        {
            using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                object v = key == null ? null : key.GetValue("AppsUseLightTheme");
                return v is int && (int)v == 0;
            }
        }
        catch { return false; }
    }

    // 어두움 색으로 칠할지: 밝게/어둡게를 골랐으면 그것, Windows 따라가기면 시스템 설정. 테마를 칠할 때는 모두 이것을 쓴다.
    bool IsDark()
    {
        if (brightness == "dark") return true;
        if (brightness == "light") return false;
        return SystemDark();
    }

    // Windows 설정이 바뀌면 다시 칠한다(밝게/어둡게 고정이면 IsDark가 그대로라 아무 일 없음).
    void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(new MethodInvoker(delegate { OnUserPreferenceChanged(sender, e); })); return; }
        bool dark = IsDark();
        if (dark != Theme.Cur.Dark) ApplyTheme(dark);
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        Application.RemoveMessageFilter(clickFilter);
        if (foregroundHook != IntPtr.Zero) UnhookWinEvent(foregroundHook);
        if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
        mouseHook = IntPtr.Zero;
        dayTimer.Stop();
        alertTimer.Stop();
        foreach (AlertForm a in alerts.ToArray()) a.Close(); // 알림 창도 같이 닫는다
        SaveState(); // 창 위치
        DisposeTray(); // 트레이에 유령 아이콘이 남지 않게
        base.OnFormClosed(e);
    }

    // [고정]을 끈 채 시작하면 창이 다른 창 뒤에 떠서 안 보이므로, 시작할 때 한 번만 맨 위로 올린다(포커스는 가져가지 않음).
    // 그 뒤로는 일반 창처럼 다른 창에 가려질 수 있다.
    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        shown = true;
        KeepInWorkArea(); // 저장된 위치에서 창 아래가 작업 영역을 넘으면 당긴다
        if (!TopMost) SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE); // HWND_TOP
        // EVENT_SYSTEM_FOREGROUND(3), WINEVENT_OUTOFCONTEXT | WINEVENT_SKIPOWNPROCESS(2): 다른 앱 창이 앞으로 올 때만 받는다
        foregroundProc = delegate { if (TopMost) BringToTop(); };
        foregroundHook = SetWinEventHook(3, 3, IntPtr.Zero, foregroundProc, 0, 0, 2);
        // WH_MOUSE_LL(14): WM_LBUTTONDOWN, WM_RBUTTONDOWN, WM_MBUTTONDOWN. MSLLHOOKSTRUCT는 화면 좌표 pt로 시작한다.
        mouseProc = delegate(int code, IntPtr w, IntPtr l)
        {
            int msg = (int)w;
            if (code >= 0 && !TopMost && Visible && (msg == 0x201 || msg == 0x204 || msg == 0x207))
                DropBelow(WindowFromPoint(new Point(Marshal.ReadInt32(l, 0), Marshal.ReadInt32(l, 4))));
            return CallNextHookEx(IntPtr.Zero, code, w, l);
        };
        UpdateMouseHook(); // [고정]이 꺼진 채 시작하면 여기서 건다
        alertTimer.Start();
        CheckAlerts();
    }

    // 활성화하지 않고 Z 순서만 맨 위로 올린다. [고정]이 켜져 있으면 HWND_TOPMOST로 올려서 '항상 위'가 풀리지 않게 한다.
    // [고정]이 꺼져 있으면 HWND_TOP은 다른 프로그램이 전경일 때 그 창 아래에 놓이므로, 맨 위 띠로 올렸다가 바로 내려서 일반 창 중 맨 위에 둔다.
    // [고정]이 켜져 있어도 앞으로 온 창이 그 자신도 '항상 위' 창이면 DEX를 덮으므로, 다른 앱 창이 앞으로 올 때마다 다시 올린다.
    void BringToTop()
    {
        SetWindowPos(Handle, HWND_TOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
        if (!TopMost) SetWindowPos(Handle, HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
    }

    // [고정]이 꺼져 있을 때 덱을 누르면 덱이 전경 창 위로 오지만 전경은 그 창에 그대로 남는다(NOACTIVATE).
    // 그 창을 다시 누르면 이미 활성 창이라 Windows가 올려 주지 않고 전경 바뀜 이벤트도 오지 않으므로, 덱이 계속 위에 남는다.
    // 그래서 다른 프로그램 창을 누르면 덱이 그 창보다 위에 있을 때만 덱을 그 창 바로 아래로 내린다(포커스·클릭은 건드리지 않음).
    // '항상 위' 창(작업 표시줄 등)과 바탕 화면, 이 프로그램의 창(메뉴·알림·대화상자)은 건너뛴다.
    void DropBelow(IntPtr hwnd)
    {
        IntPtr root = GetAncestor(hwnd, 2); // GA_ROOT
        uint pid;
        GetWindowThreadProcessId(root, out pid);
        if (root == IntPtr.Zero || pid == (uint)Process.GetCurrentProcess().Id || (GetWindowLong(root, -20) & 0x8) != 0) return; // WS_EX_TOPMOST
        var cls = new StringBuilder(16);
        GetClassName(root, cls, cls.Capacity);
        if (cls.ToString() == "Progman" || cls.ToString() == "WorkerW") return;
        for (IntPtr w = GetWindow(Handle, 2); w != IntPtr.Zero; w = GetWindow(w, 2)) // GW_HWNDNEXT: 덱 아래쪽 창들
            if (w == root) { SetWindowPos(Handle, root, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE); return; }
    }

    // WinForms의 TopMost setter는 핸들이 있으면 SetWindowPos를 SWP_NOACTIVATE 없이 불러서 창이 활성화될 수 있다.
    // 그래서 Z 띠는 직접 NOACTIVATE로 바꾸고, TopMost 값(formState의 비트, 핸들을 다시 만들 때 CreateParams가 읽음)만 맞춘다.
    // .NET Framework 4.8 내부 이름을 찾지 못하면 예전처럼 setter를 쓴다.
    static readonly FieldInfo FormStateField = typeof(Form).GetField("formState", BindingFlags.NonPublic | BindingFlags.Instance);
    static readonly FieldInfo TopMostSectionField = typeof(Form).GetField("FormStateTopMost", BindingFlags.NonPublic | BindingFlags.Static);

    internal void SetTopMost(bool on)
    {
        if (!IsHandleCreated || FormStateField == null || TopMostSectionField == null) TopMost = on;
        else
        {
            SetWindowPos(Handle, on ? HWND_TOPMOST : HWND_NOTOPMOST, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE);
            var state = (BitVector32)FormStateField.GetValue(this);
            state[(BitVector32.Section)TopMostSectionField.GetValue(null)] = on ? 1 : 0;
            FormStateField.SetValue(this, state);
        }
        UpdateMouseHook();
    }

    // 마우스 훅(WH_MOUSE_LL)은 [고정]이 꺼져 있을 때만 건다. 화면에 띄우기 전에는 걸지 않고 OnShown이 건다.
    // 회사 PC 보안 프로그램 등이 저수준 훅을 막아 실패할 수 있다. 그러면 알림 없이 아래로 내리기만 빠지고(일반 창처럼 동작),
    // 다음에 [고정]을 끌 때 다시 시도한다.
    void UpdateMouseHook()
    {
        if (!shown) return;
        if (!TopMost)
        {
            if (mouseHook != IntPtr.Zero) return; // 이미 걸려 있음
            try { mouseHook = SetWindowsHookEx(14, mouseProc, GetModuleHandle(null), 0); }
            catch { mouseHook = IntPtr.Zero; }
        }
        else if (mouseHook != IntPtr.Zero)
        {
            UnhookWindowsHookEx(mouseHook);
            mouseHook = IntPtr.Zero;
        }
    }

    // 실제 클릭에서는 WS_EX_NOACTIVATE 창에 WM_MOUSEACTIVATE가 오지 않을 때가 있어서(가려진 창의 제목줄을 눌러도 안 올라옴),
    // 이 스레드의 메시지 큐에서 이 창과 자식 창의 버튼 누름을 먼저 보고 Z 순서를 올린다. 메시지는 소비하지 않고 그대로 넘긴다.
    [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
    sealed class ClickFilter : IMessageFilter
    {
        readonly DeckForm form;
        public ClickFilter(DeckForm form) { this.form = form; }
        public bool PreFilterMessage(ref Message m)
        {
            // WM_LBUTTONDOWN, WM_RBUTTONDOWN, WM_NCLBUTTONDOWN, WM_NCRBUTTONDOWN
            if ((m.Msg == 0x201 || m.Msg == 0x204 || m.Msg == 0xA1 || m.Msg == 0xA4) && form.IsHandleCreated
                && (m.HWnd == form.Handle || IsChild(form.Handle, m.HWnd)))
            {
                form.BringToTop();
                // 날짜 고르기 중 달력 밖(할 일 목록 등)을 누르면 취소한다. 그 클릭은 평소대로 처리된 뒤 취소된다.
                if (form.pickTodo != null && m.HWnd != form.calendar.Handle) form.Later(form.EndPick);
            }
            return false;
        }
    }

    // 고른 테마(계절 자동이면 오늘 날짜의 계절)의 밝음·어두움 색을 칠한다. 기본은 다크 A(그래파이트), 라이트 B(페이퍼 키캡).
    // 장식은 [장식 표시]가 켜져 있고 기본 테마가 아닐 때만 그린다. 목록 그림은 여기서 한 번 그려 둔다.
    void ApplyTheme(bool dark)
    {
        DateTime today = Now().Date;
        appliedSeason = SeasonOf(themeChoice, today);
        appliedDecor = DecorFor(appliedSeason, today);
        Theme t = Theme.Cur = Theme.For(appliedSeason, dark);
        Decor.Kind = decorOn ? appliedDecor : Decor.None;
        Decor.Dark = dark;
        if (scheduleList.Picture != null) scheduleList.Picture.Dispose();
        scheduleList.Picture = Decor.ListPicture();
        BackColor = grid.BackColor = calendarPanel.BackColor = t.Bg;
        scheduleCard.BackColor = t.Card;
        listFrame.BackColor = scheduleList.BackColor = t.List;
        scheduleList.ForeColor = t.Text;
        inputFrame.BackColor = scheduleInput.BackColor = t.Input;
        scheduleInput.ForeColor = t.Text;
        SetWindowTheme(scheduleList.Handle, dark ? "DarkMode_Explorer" : "Explorer", null);
        var menus = new List<ToolStripDropDown> { menu, buttonMenu, todoMenu, repeatMenu, changeRuleItem.DropDown, convertItem.DropDown, trayMenu };
        menus.AddRange(themeDrops.ToArray());
        foreach (ToolStripDropDown m in menus)
        {
            m.Renderer = new MenuRenderer(t);
            foreach (ToolStripItem item in m.Items) item.ForeColor = t.Text;
        }
        exitItem.ForeColor = buttonExitItem.ForeColor = trayExitItem.ForeColor = t.Danger;
        ApplyCaption();
        Invalidate(true);
    }

    // 테두리 없는 창이라 Win11 DWM에 둥근 모서리와 테두리 색(frame)을 맡긴다. 안 되면(Win10 등) OnPaint에서 1px 테두리를 그린다.
    void ApplyCaption()
    {
        if (!IsHandleCreated) return;
        int round = 2; // DWMWCP_ROUND
        bool corner = DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0; // DWMWA_WINDOW_CORNER_PREFERENCE
        bool border = PaintCaption(Handle);
        if (dwmFrame != (corner && border)) { dwmFrame = corner && border; UpdateLayout(); }
    }

    // 제목 표시줄을 창 바탕색과 같게 칠한다. 색 값은 COLORREF(0x00BBGGRR). 테두리 색이 적용되면 true.
    internal static bool PaintCaption(IntPtr handle)
    {
        Theme t = Theme.Cur;
        int dark = t.Dark ? 1 : 0, caption = ColorRef(t.Bg), border = ColorRef(t.Frame);
        DwmSetWindowAttribute(handle, 20, ref dark, 4);    // DWMWA_USE_IMMERSIVE_DARK_MODE
        DwmSetWindowAttribute(handle, 35, ref caption, 4); // DWMWA_CAPTION_COLOR
        return DwmSetWindowAttribute(handle, 34, ref border, 4) == 0; // DWMWA_BORDER_COLOR
    }

    static int ColorRef(Color c) { return c.R | (c.G << 8) | (c.B << 16); }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        ApplyCaption();
    }

    // Form.CreateHandle은 끝에서 스타일을 다시 적용(UpdateStyles → SetWindowPos)하며 창을 29px 키운다(테두리 없는 창인데 생성 전 ClientSize 기준).
    // 그래서 핸들을 만든 직후 배치를 다시 맞춰 시작할 때부터 최종 크기가 되게 한다(OnShown의 KeepInWorkArea도 이 높이로 계산).
    protected override void CreateHandle()
    {
        base.CreateHandle();
        UpdateLayout();
    }

    // 위에서부터 제목줄 → 달력과 일정 → 버튼 격자. 창 너비는 버튼 격자와 354 중 넓은 쪽에 맞춘다.
    // 제목줄은 이름만 왼쪽, [달력][자물쇠][슬라이더]는 2px 간격으로 [–][×] 옆에 붙여서 그 사이 빈 곳으로 창을 끈다.
    // DWM 테두리가 없으면 직접 그린 1px 테두리를 가리지 않게 안쪽 내용을 1px 띄운다(e).
    void UpdateLayout()
    {
        int e = dwmFrame ? 0 : 1, width = Math.Max(grid.Width, minWidth), w = width - 2 * pad;
        closeButton.Location = new Point(e + width - 4 - closeButton.Width, TitleTop + e);
        minimizeButton.Location = new Point(closeButton.Left - 2 - minimizeButton.Width, TitleTop + e);
        opacityBar.SetBounds(minimizeButton.Left - gap - SliderWidth, TitleTop + e, SliderWidth, 28);
        topMostButton.Location = new Point(opacityBar.Left - 2 - topMostButton.Width, TitleTop + e);
        calendarButton.Location = new Point(topMostButton.Left - 2 - calendarButton.Width, TitleTop + e);

        calendar.SetBounds(pad, 0, w, calendar.PreferredHeight);
        scheduleCard.SetBounds(pad, calendar.Bottom + pad, w, 199);
        int iw = w - 16;
        listFrame.SetBounds(8, 35, iw, 120);
        scheduleList.SetBounds(4, 4, iw - 8, 112); // 4줄(28×4)
        scheduleList.PictureAt = new Point(191 - scheduleList.Left, 32 - scheduleList.Top); // 목록 그림: 목록 상자 기준 (191,32) 84×84
        int y = listFrame.Bottom + 8;
        lunchButton.SetBounds(8, y, LunchWidth, 28);
        addButton.SetBounds(8 + iw - 30, y, 30, 28);
        repeatButton.SetBounds(addButton.Left - gap - 30, y, 30, 28);
        pasteButton.SetBounds(repeatButton.Left - gap - 30, y, 30, 28);
        inputFrame.SetBounds(lunchButton.Right + gap, y, pasteButton.Left - gap - lunchButton.Right - gap, 28);
        int il = searching ? 25 : 8, ir = searching ? 22 : 8; // 검색칸은 왼쪽 돋보기, 오른쪽 ✕ 자리를 비운다
        scheduleInput.SetBounds(il, (28 - scheduleInput.Height) / 2, inputFrame.Width - il - ir, scheduleInput.Height);
        calendarPanel.SetBounds(e, e + TitleHeight, width, scheduleCard.Bottom);

        grid.Location = new Point(e, calendarOpen ? calendarPanel.Bottom + pad : e + TitleHeight);
        ClientSize = new Size(width + 2 * e, grid.Bottom + pad + e);
        Invalidate();
        grid.Invalidate(); // 장식 자리(카드 사이 틈·덱 빈칸)가 바뀌었을 수 있다
        calendarPanel.Invalidate();
    }

    // 제목줄의 이름과 (DWM이 못 그릴 때) 창 테두리
    protected override void OnPaint(PaintEventArgs pe)
    {
        base.OnPaint(pe);
        int e = dwmFrame ? 0 : 1;
        PaintDecor(pe.Graphics, this); // 장식은 창 바탕 위, 글자보다 먼저
        TextRenderer.DrawText(pe.Graphics, AppName, Fonts.Title, new Rectangle(pad + e, TitleTop + e, calendarButton.Left - pad - e, 28), Theme.Cur.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        if (!dwmFrame) using (var p = new Pen(Theme.Cur.Frame)) pe.Graphics.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }

    // ---- 계절 장식(design\seasons\seasons-spec.md 4절) ----
    // 장식 하나: 종류(0 제목줄 아이콘, 1 덱 빈칸, 2 전구 줄, 3 배경 소품), 창 클라이언트 좌표 사각형, 회전
    internal struct DecorItem { public int Type; public RectangleF Rect; public float Rot; }

    int TitleTextWidth() { return TextRenderer.MeasureText(AppName, Fonts.Title).Width; }

    // 내용 사각형(창 클라이언트 좌표): 제목 글자, 제목줄 버튼·슬라이더, 달력 카드, 할 일 카드, 덱 버튼·[+]. 장식은 이것과 1px 이상 떨어져야 한다.
    internal List<Rectangle> ContentRects()
    {
        int e = dwmFrame ? 0 : 1;
        var list = new List<Rectangle> { new Rectangle(pad + e, TitleTop + e, TitleTextWidth(), 28) };
        foreach (Control c in new Control[] { calendarButton, topMostButton, opacityBar, minimizeButton, closeButton }) list.Add(c.Bounds);
        if (calendarOpen)
            foreach (Control c in calendarPanel.Controls) { Rectangle r = c.Bounds; r.Offset(calendarPanel.Location); list.Add(r); }
        foreach (Control c in grid.Controls) { Rectangle r = c.Bounds; r.Offset(grid.Location); list.Add(r); }
        return list;
    }

    // 지금 배치에서 그릴 장식 목록. 배경 소품은 시안(펼침·주 보기, 너비 354) 좌표를 같은 여백 띠 안으로 옮기고,
    // 그 띠가 없거나(캘린더 접음) 덱 칸이 버튼이면 뺀다. 마지막에 내용 사각형과 1px 안으로 붙는 것은 모두 뺀다.
    internal List<DecorItem> DecorItems()
    {
        var items = new List<DecorItem>();
        if (Decor.Kind == Decor.None) return items;
        int e = dwmFrame ? 0 : 1, width = ClientSize.Width - 2 * e;
        int cols = Math.Max(1, Num(config ?? new Dictionary<string, object>(), "columns", 4));
        int size = grid.Controls.Count > 0 ? grid.Controls[0].Width : 80, height = grid.Controls.Count > 0 ? grid.Controls[0].Height : 64;
        int n = grid.Controls.Count; // 뒤로 + 버튼 + [+]
        RectangleF? empty = null; // 마지막 줄 [+] 다음 칸(없으면 null)
        if (n > 0 && n % cols != 0)
            empty = new RectangleF(grid.Left + pad + (n % cols) * (size + gap), grid.Top + (n / cols) * (height + gap), size, height);
        int lastRowTop = grid.Top + ((n - 1) / cols) * (height + gap);

        // 제목줄 아이콘: 이름 끝 + 6, 버튼 줄 가운데 − 7. [달력] 왼쪽 6px을 넘으면 뺀다.
        float tx = pad + e + TitleTextWidth() + 6;
        SizeF ts = Decor.TitleSize;
        if (tx + ts.Width <= calendarButton.Left - 6) items.Add(new DecorItem { Type = 0, Rect = new RectangleF(tx, TitleTop + e + 7, ts.Width, ts.Height) });
        if (Decor.Kind == Decor.Xmas) items.Add(new DecorItem { Type = 2, Rect = new RectangleF(e, TitleTop + 28 + 1 + e, width, 6) });
        if (empty.HasValue)
        {
            SizeF ds = Decor.DeckSize;
            RectangleF c = empty.Value;
            items.Add(new DecorItem { Type = 1, Rect = new RectangleF(c.X + (c.Width - ds.Width) / 2, c.Y + (c.Height - 30) / 2, ds.Width, ds.Height) });
        }

        int top = e + TitleHeight, bottom = grid.Bottom; // 내용이 있는 세로 범위(왼쪽·오른쪽 여백 띠)
        bool winter = Decor.Kind == Decor.Xmas || Decor.Kind == Decor.Ski;
        var spots = new List<float[]>();
        for (int i = 0; i < Decor.Spots.GetLength(0); i++) spots.Add(new[] { Decor.Spots[i, 0], Decor.Spots[i, 1], Decor.Spots[i, 2], Decor.Spots[i, 3] });
        if (winter) for (int i = 0; i < Decor.WinterSpots.GetLength(0); i++) spots.Add(new[] { Decor.WinterSpots[i, 0], Decor.WinterSpots[i, 1], Decor.WinterSpots[i, 2], Decor.WinterSpots[i, 3] });
        foreach (float[] sp in spots)
        {
            float x = sp[0], y = sp[1], s = sp[2];
            float? ny = null, nx = e + (x >= 347 ? width - 354 + x : x);
            if (y < 42) ny = e + y; // 제목줄 빈 곳
            else if (y >= 561) ny = bottom + (y - 561); // 아래 여백
            else if (x <= 7 || x >= 347) ny = top + (y - 42) * (bottom - top) / (561f - 42); // 왼쪽·오른쪽 여백 띠
            else if (y >= 142 && y < 150) { if (calendarOpen) ny = calendarPanel.Top + calendar.Bottom + (y - 142); } // 달력 카드 아래 틈
            else if (y >= 349 && y < 357) { if (calendarOpen) ny = calendarPanel.Top + scheduleCard.Bottom + (y - 349); } // 할 일 카드 아래 틈
            else if (y >= 497) { int col = (int)((x - pad) / (size + gap)); if (col >= 0 && col < cols && n % cols != 0 && col >= n % cols) { nx = e + x; ny = lastRowTop + (y - 497); } } // 덱 빈칸
            if (ny.HasValue) items.Add(new DecorItem { Type = 3, Rect = new RectangleF(nx.Value, ny.Value, s, s), Rot = sp[3] });
        }

        // 내용과 1px 이상 떨어지지 않는 것, 덱 장식과 겹치는 소품, 창 밖으로 나가는 것은 뺀다.
        List<Rectangle> content = ContentRects();
        var client = new RectangleF(e, e, width, ClientSize.Height - 2 * e);
        RectangleF deck = RectangleF.Empty;
        foreach (DecorItem d in items) if (d.Type == 1) deck = d.Rect;
        items.RemoveAll(delegate (DecorItem d)
        {
            if (!client.Contains(d.Rect)) return true;
            RectangleF r = RectangleF.Inflate(d.Rect, 1, 1);
            if (d.Type == 3 && !deck.IsEmpty && r.IntersectsWith(deck)) return true;
            foreach (Rectangle c in content) if (r.IntersectsWith(c)) return true;
            return false;
        });
        return items;
    }

    // host(창, calendarPanel, grid)의 바탕에 그 영역에 걸친 장식을 그린다. 자식 컨트롤(카드·버튼) 자리는 Windows가 잘라 낸다.
    void PaintDecor(Graphics g, Control host)
    {
        if (Decor.Kind == Decor.None) return;
        Point o = host == this ? Point.Empty : host.Location;
        var area = new RectangleF(o.X, o.Y, host.ClientSize.Width, host.ClientSize.Height);
        GraphicsState saved = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        foreach (DecorItem d in DecorItems())
        {
            if (!d.Rect.IntersectsWith(area)) continue;
            GraphicsState s = g.Save();
            g.TranslateTransform(d.Rect.X - o.X, d.Rect.Y - o.Y);
            if (d.Type == 0) Decor.Title(g);
            else if (d.Type == 1) Decor.Deck(g);
            else if (d.Type == 2) Decor.Lights(g, (int)d.Rect.Width);
            else Decor.Spot(g, d.Rect.Width, d.Rot);
            g.Restore(s);
        }
        g.Restore(saved);
    }

    // state.json이 없거나 깨졌으면 오류 창 없이 기본값으로 시작한다.
    void LoadState()
    {
        int opacity = 100;
        bool topMost = true, isOpen = false, month = false;
        try
        {
            string json = File.ReadAllText(statePath, System.Text.Encoding.UTF8);
            var st = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
            int o = Num(st, "opacity", 100);
            bool t = Bool(st, "topMost", true), c = Bool(st, "calendarOpen", false);
            opacity = Math.Max(20, Math.Min(100, o));
            topMost = t; isOpen = c;
            month = Str(st, "calendarView") == "month";
            if (st.ContainsKey("x") && st.ContainsKey("y")) savedLocation = new Point(Num(st, "x", 0), Num(st, "y", 0)); // 예전 파일에는 없음
            string theme = Str(st, "theme"); // 예전 파일에는 없음(계절 자동, 장식 표시)
            if (theme != null && Array.IndexOf(ThemeKeys, theme) >= 0) themeChoice = theme;
            decorOn = Bool(st, "decor", true);
            string bright = Str(st, "brightness"); // 없거나 모르는 값이면 Windows 따라가기
            if (bright != null && Array.IndexOf(BrightnessKeys, bright) >= 0) brightness = bright;
        }
        catch { }
        opacityBar.Value = opacity;
        Opacity = opacity / 100.0;
        SetTopMost(topMost);
        calendarOpen = isOpen;
        calendarPanel.Visible = calendarOpen;
        calendar.MonthView = month;
        UpdateToolbar();
    }

    void SaveState()
    {
        var st = new Dictionary<string, object>();
        st["opacity"] = opacityBar.Value;
        st["topMost"] = TopMost;
        st["calendarOpen"] = calendarOpen;
        st["calendarView"] = calendar.MonthView ? "month" : "week";
        st["theme"] = themeChoice;
        st["decor"] = decorOn;
        st["brightness"] = brightness;
        // 창 위치: 화면에 띄운 뒤면 지금 위치, 그 전이면 불러온 값을 그대로 둔다(숨겨져 있어도 위치는 그대로)
        Point? p = shown && WindowState == FormWindowState.Normal ? Location : savedLocation;
        if (p.HasValue) { st["x"] = p.Value.X; st["y"] = p.Value.Y; }
        try { File.WriteAllText(statePath, new JavaScriptSerializer().Serialize(st)); }
        catch { }
    }

    // schedule.json이 없거나 깨졌으면 빈 일정으로 시작한다. 깨진 파일은 처음 저장할 때 .broken으로 남긴다.
    void LoadSchedule()
    {
        if (File.Exists(schedulePath))
        {
            try
            {
                schedule = ParseSchedule(File.ReadAllText(schedulePath, System.Text.Encoding.UTF8), repeats, holidays, out scheduleV1);
            }
            catch { scheduleBroken = true; scheduleV1 = false; repeats.Clear(); holidays.Clear(); }
        }
        ShowSchedule();
    }

    // v2: {"version":2,"days":{"yyyy-MM-dd":[{"text":"...","done":false}]},"repeats":[{id,text,start,rule,until?,skip,done}],"holidays"?:["yyyy-MM-dd"]}.
    // 예전 형식(맨 위가 날짜 키, v1=true)도 읽는다. 할 일의 예전 문자열 항목은 미완료 할 일로 읽는다. holidays가 없으면 빈 목록.
    // 모르는 version이면 예외(깨진 파일로 다뤄 .broken으로 남긴다).
    internal static Dictionary<string, List<Todo>> ParseSchedule(string json, List<Repeat> repeats, List<string> holidays, out bool v1)
    {
        var result = new Dictionary<string, List<Todo>>();
        var raw = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
        v1 = raw == null || !raw.ContainsKey("version");
        if (raw == null) return result;
        if (!v1)
        {
            if (Convert.ToInt32(raw["version"]) != 2) throw new FormatException("schedule.json version " + raw["version"]);
            object days, list;
            raw.TryGetValue("repeats", out list);
            if (list != null)
                foreach (Dictionary<string, object> d in (object[])list)
                    repeats.Add(new Repeat
                    {
                        id = Str(d, "id"), text = Str(d, "text") ?? "", start = Str(d, "start"), rule = Str(d, "rule"), until = Str(d, "until"),
                        skip = Strings(d, "skip"), done = Strings(d, "done"),
                    });
            holidays.AddRange(Strings(raw, "holidays"));
            raw = raw.TryGetValue("days", out days) ? days as Dictionary<string, object> : null;
            if (raw == null) return result;
        }
        foreach (var kv in raw)
        {
            if (kv.Value == null) continue;
            var items = new List<Todo>();
            foreach (object o in (object[])kv.Value)
            {
                var d = o as Dictionary<string, object>;
                items.Add(d == null ? new Todo { text = (string)o } : new Todo { text = Str(d, "text") ?? "", done = Bool(d, "done", false) });
            }
            result[kv.Key] = items;
        }
        return result;
    }

    static List<string> Strings(Dictionary<string, object> d, string key)
    {
        object v;
        var list = new List<string>();
        if (d.TryGetValue(key, out v) && v != null) foreach (object o in (object[])v) list.Add((string)o);
        return list;
    }

    // holidays는 비어 있으면 키를 쓰지 않는다(휴일을 쓰기 전 v2 파일이 바이트까지 그대로 남게).
    internal static string SerializeSchedule(Dictionary<string, List<Todo>> days, List<Repeat> repeats, List<string> holidays)
    {
        var list = new List<object>();
        foreach (Repeat r in repeats)
        {
            var d = new Dictionary<string, object>();
            d["id"] = r.id;
            d["text"] = r.text;
            d["start"] = r.start;
            d["rule"] = r.rule;
            if (r.until != null) d["until"] = r.until;
            d["skip"] = r.skip;
            d["done"] = r.done;
            list.Add(d);
        }
        var root = new Dictionary<string, object>();
        root["version"] = 2;
        root["days"] = days;
        root["repeats"] = list;
        if (holidays.Count > 0) root["holidays"] = holidays;
        return new JavaScriptSerializer().Serialize(root);
    }

    void SaveSchedule()
    {
        try
        {
            if (scheduleBroken) { File.Copy(schedulePath, schedulePath + ".broken", true); scheduleBroken = false; }
            // 예전 형식 파일은 처음 v2로 덮어쓰기 전에 한 번만 복사해 둔다(이미 있으면 그대로 둔다).
            if (scheduleV1 && File.Exists(schedulePath) && !File.Exists(schedulePath + ".v1.bak")) File.Copy(schedulePath, schedulePath + ".v1.bak");
            File.WriteAllText(schedulePath, SerializeSchedule(schedule, repeats, holidays));
            scheduleV1 = false;
        }
        catch { }
    }

    string SelectedKey() { return calendar.SelectedDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
    static string DayKey(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

    // "yyyy-MM-dd"가 아니면 DateTime.MinValue
    internal static DateTime ParseDay(string s)
    {
        DateTime d;
        return DateTime.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d : DateTime.MinValue;
    }

    // 반복 규칙: 매일 / 평일(월~금) / 매주(시작일의 요일) / 매월(시작일과 같은 날짜, 그날이 없는 달은 건너뜀) / 매년(같은 월·일, 2/29는 평년에 건너뜀)
    internal static readonly string[] Rules = { "daily", "weekdays", "weekly", "monthly", "yearly" };

    // 메뉴·툴팁 문구. 매주·매월·매년은 시작일(새로 만들 때는 선택한 날짜) 기준.
    internal static string RuleLabel(string rule, DateTime start)
    {
        switch (rule)
        {
            case "daily": return "매일";
            case "weekdays": return "평일(월~금)";
            case "weekly": return "매주 " + CalendarView.DayNames[(int)start.DayOfWeek] + "요일";
            case "monthly": return "매월 " + start.Day + "일";
            case "yearly": return "매년 " + start.Month + "월 " + start.Day + "일";
            default: return "반복 없음";
        }
    }

    static string UntilLabel(string until)
    {
        DateTime d = ParseDay(until);
        return until == null ? "종료일 없음" : d.Year + "년 " + d.Month + "월 " + d.Day + "일까지";
    }

    static string UntilMenuText(string until) { return "종료일 설정…" + (until == null ? "" : " (" + UntilLabel(until) + ")"); }

    // day에 반복 r이 있는지(시작일 이후, 종료일까지 포함, skip 제외). 규칙이나 시작일을 읽을 수 없으면 없음.
    internal static bool Occurs(Repeat r, DateTime day)
    {
        DateTime start = ParseDay(r.start);
        if (start == DateTime.MinValue || day < start) return false;
        if (r.until != null && string.CompareOrdinal(DayKey(day), r.until) > 0) return false;
        bool hit;
        switch (r.rule)
        {
            case "daily": hit = true; break;
            case "weekdays": hit = day.DayOfWeek != DayOfWeek.Saturday && day.DayOfWeek != DayOfWeek.Sunday; break;
            case "weekly": hit = day.DayOfWeek == start.DayOfWeek; break;
            case "monthly": hit = day.Day == start.Day; break;
            case "yearly": hit = day.Month == start.Month && day.Day == start.Day; break;
            default: hit = false; break;
        }
        return hit && !r.skip.Contains(DayKey(day));
    }

    // day에 보일 반복 항목. 목록에서 다른 할 일과 같이 다루도록 Todo로 만들고(저장하지 않음), 완료는 그 날짜가 done에 있는지.
    internal static List<Todo> Occurrences(List<Repeat> repeats, DateTime day)
    {
        var list = new List<Todo>();
        string key = DayKey(day);
        foreach (Repeat r in repeats)
            if (Occurs(r, day)) list.Add(new Todo { text = r.text, done = r.done.Contains(key), repeat = r });
        return list;
    }

    bool IsHoliday(DateTime d) { return holidays.Contains(DayKey(d)); }

    // 그날 보일 반복. 휴일이면 없음(반복 데이터는 그대로).
    List<Todo> DayRepeats(DateTime d) { return IsHoliday(d) ? new List<Todo>() : Occurrences(repeats, d); }

    // 선택한 날짜의 할 일(그날의 일반 항목 + 그날의 반복)을 목록에 보이고, 달력에 날짜별 표시(점 색)를 정한다.
    void ShowSchedule()
    {
        if (searching) { UpdateMarks(); ShowSearch(); return; } // 검색 중(자정 갱신 등)에는 검색 결과를 다시 구한다
        List<Todo> items;
        int done = 0;
        scheduleList.Items.Clear();
        var all = new List<Todo>();
        if (schedule.TryGetValue(SelectedKey(), out items) && items != null) all.AddRange(items);
        all.AddRange(DayRepeats(calendar.SelectedDate));
        foreach (Todo x in DisplayOrder(all)) { scheduleList.Items.Add(x); if (x.done) done++; }

        UpdateMarks();

        DateTime sel = calendar.SelectedDate;
        scheduleCard.Title = sel.Month + "월 " + sel.Day + "일 " + CalendarView.DayNames[(int)sel.DayOfWeek] + "요일";
        scheduleCard.Sub = pickTodo != null ? "옮길 날짜를 고르세요 · Esc 취소" : "할 일 " + scheduleList.Items.Count + "개 · 완료 " + done;
        scheduleCard.HideHoliday = pickTodo != null; // 날짜 고르기 중에는 안내 글 자리를 위해 [휴일]을 숨긴다
        scheduleCard.Holiday = IsHoliday(sel);
        scheduleCard.Invalidate();
    }

    // ---- 일정 검색 ----
    // Ctrl+F·우클릭 [일정 검색]: 입력칸을 검색칸으로 바꾸고 커서를 둔다. 수정 중·점심/저녁·골라 둔 반복은 취소한다.
    // 달력이 접혀 있으면 편다(검색 결과는 할 일 카드에 나온다). 검색 중 다시 부르면 검색어를 모두 고른다.
    internal void StartSearch()
    {
        if (!searching)
        {
            EndPick();
            CancelEdit();
            SetMeal(0);
            SetNewRepeat(null, null);
            if (!calendarOpen) { calendarOpen = true; calendarPanel.Visible = true; UpdateToolbar(); SaveState(); }
            SetSearching(true);
            ShowSearch();
        }
        ActivateForInput();
        scheduleInput.SelectAll();
    }

    // Esc·검색칸 ✕·달력 날짜 클릭: 검색을 끝내고 보던 날짜의 목록으로 돌아간다.
    internal void EndSearch()
    {
        if (!searching) return;
        SetSearching(false);
        ShowSchedule();
    }

    // 검색칸 모양(돋보기·✕·accent 테두리, 안내 "일정 검색"), 입력줄 버튼 꺼짐, [휴일] 숨김을 켜고 끈다. 검색어는 비운다.
    void SetSearching(bool on)
    {
        searching = on;
        foreach (DeckButton b in new[] { lunchButton, pasteButton, repeatButton, addButton }) b.Enabled = !on;
        inputFrame.Search = on;
        scheduleCard.HideHoliday = on;
        scheduleList.Hint = scheduleList.HintSub = null;
        scheduleInput.Text = "";
        if (on) SendMessage(scheduleInput.Handle, 0x1501, (IntPtr)1, "일정 검색");
        else SetMeal(0);
        ResizeAnchored();
    }

    // 검색어로 결과를 다시 채우고 첫 결과를 고른다. 검색어가 비었거나 결과가 없으면 목록 자리에 안내 글.
    void ShowSearch()
    {
        string q = scheduleInput.Text;
        List<Hit> hits = SearchHits(q);
        scheduleList.Items.Clear();
        foreach (Hit h in hits) scheduleList.Items.Add(h);
        if (hits.Count > 0) scheduleList.SelectedIndex = 0;
        bool empty = Fold(q, null).Length == 0;
        string word = q.Trim();
        char last = word.Length > 0 ? word[word.Length - 1] : ' ';
        string josa = last >= '가' && last <= '힣' ? ((last - '가') % 28 == 0 ? "가" : "이") : "이(가)"; // 받침 있으면 이, 없으면 가
        scheduleList.Hint = empty ? "찾을 글자를 입력하세요" : hits.Count == 0 ? "‘" + word + "’" + josa + " 들어간 일정이 없습니다" : null;
        scheduleList.HintSub = empty ? "Enter 그 날짜로 이동 · Esc 닫기" : "완료·지난 일정까지 모두 찾았습니다";
        scheduleList.Invalidate();
        scheduleCard.Title = "일정 검색";
        scheduleCard.Sub = empty ? "모든 날짜" : hits.Count + "개";
        scheduleCard.Invalidate();
    }

    // 모든 날짜에서 검색어가 들어간 항목. 오늘 포함 앞으로(가까운 순) → 지난(최근 순, 첫 줄 위에 구분선).
    // 같은 날짜 안은 평소 목록 순서(DisplayOrder). 반복은 한 줄로, 오늘부터 보이는 다음 날짜(끝났으면 마지막 날짜)에 놓는다.
    internal List<Hit> SearchHits(string query)
    {
        var hits = new List<Hit>();
        if (Fold(query, null).Length == 0) return hits;
        DateTime today = calendar.Today;
        var days = new SortedDictionary<DateTime, List<Todo>>();
        Action<DateTime, Todo> add = delegate (DateTime d, Todo x)
        {
            List<Todo> list;
            if (!days.TryGetValue(d, out list)) days[d] = list = new List<Todo>();
            list.Add(x);
        };
        foreach (var kv in schedule)
        {
            DateTime d = ParseDay(kv.Key);
            if (d == DateTime.MinValue || kv.Value == null) continue;
            foreach (Todo x in kv.Value) if (MatchRanges(x.text, query).Count > 0) add(d, x);
        }
        foreach (Repeat r in repeats)
        {
            if (MatchRanges(r.text, query).Count == 0) continue;
            DateTime d = RepeatDay(r, today);
            if (d != DateTime.MinValue) add(d, new Todo { text = r.text, repeat = r }); // 반복 줄은 취소선 없음(done false)
        }
        var keys = new List<DateTime>(days.Keys);
        foreach (DateTime d in keys)
            if (d >= today) foreach (Todo x in DisplayOrder(days[d])) hits.Add(new Hit { todo = x, day = d });
        int future = hits.Count;
        for (int i = keys.Count - 1; i >= 0; i--)
            if (keys[i] < today)
                foreach (Todo x in DisplayOrder(days[keys[i]])) hits.Add(new Hit { todo = x, day = keys[i], past = true, split = future > 0 && hits.Count == future });
        return hits;
    }

    // 반복 줄의 날짜: 오늘부터 그 반복이 목록에 보이는(휴일이 아닌) 다음 날짜. 없으면(끝난 반복) 마지막으로 보인 날짜. 한 번도 안 보이면 MinValue.
    // 앞쪽은 8년까지만 본다(2/29 매년 반복도 들어감).
    DateTime RepeatDay(Repeat r, DateTime today)
    {
        DateTime start = ParseDay(r.start), end = r.until != null ? ParseDay(r.until) : DateTime.MaxValue.Date;
        if (start == DateTime.MinValue) return DateTime.MinValue;
        DateTime limit = end < today.AddYears(8) ? end : today.AddYears(8);
        for (DateTime d = start > today ? start : today; d <= limit; d = d.AddDays(1))
            if (Occurs(r, d) && !IsHoliday(d)) return d;
        for (DateTime d = end < today ? end : today.AddDays(-1); d >= start; d = d.AddDays(-1))
            if (Occurs(r, d) && !IsHoliday(d)) return d;
        return DateTime.MinValue;
    }

    // Enter·더블클릭: 검색을 끝내고 그 날짜로 달력을 옮겨 그 날 목록에서 그 항목을 고른다.
    void GoToHit(Hit hit)
    {
        if (hit == null) return;
        EndSearch();
        calendar.SelectedDate = hit.day;
        SelectTodo(hit.todo);
    }

    // 검색 일치 범위(원문 위치, 길이). 띄어쓰기를 빼고 대소문자 없이 비교한 뒤 원문 위치로 되돌린다("주간 회의" ↔ "주간회의").
    internal static List<int[]> MatchRanges(string text, string query)
    {
        var result = new List<int[]>();
        var map = new List<int>();
        string t = Fold(text ?? "", map), q = Fold(query ?? "", null);
        if (q.Length == 0) return result;
        for (int i = t.IndexOf(q, StringComparison.Ordinal); i >= 0; i = t.IndexOf(q, i + q.Length, StringComparison.Ordinal))
            result.Add(new[] { map[i], map[i + q.Length - 1] + 1 - map[i] });
        return result;
    }

    // 공백을 빼고 소문자로. map이 있으면 남긴 글자마다 원문 위치를 넣는다.
    static string Fold(string s, List<int> map)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < s.Length; i++)
        {
            if (char.IsWhiteSpace(s[i])) continue;
            sb.Append(char.ToLowerInvariant(s[i]));
            if (map != null) map.Add(i);
        }
        return sb.ToString();
    }

    // 검색 결과 반복 줄의 날짜 배지 글: 매일 · 평일 · 매주 수 · 매월 12일 · 매년 3/15
    static string ShortRule(Repeat r)
    {
        DateTime s = ParseDay(r.start);
        switch (r.rule)
        {
            case "daily": return "매일";
            case "weekdays": return "평일";
            case "weekly": return "매주 " + CalendarView.DayNames[(int)s.DayOfWeek];
            case "monthly": return "매월 " + s.Day + "일";
            case "yearly": return "매년 " + s.Month + "/" + s.Day;
            default: return "반복";
        }
    }

    // 카드 제목줄의 [☐ 휴일]: 선택한 날짜를 휴일로 켜고 끈다. 지우는 데이터가 없으므로 묻지 않는다.
    internal void ToggleHoliday()
    {
        string key = SelectedKey();
        if (!holidays.Remove(key)) { holidays.Add(key); holidays.Sort(StringComparer.Ordinal); }
        if (editing != null && editing.repeat != null) CancelEdit(); // 수정 중이던 반복 항목이 목록에서 사라지므로
        SaveSchedule();
        ShowSchedule();
    }

    // 달력에 보이는 날짜(주 7일, 월 42일)만 점을 계산한다. 반복은 끝이 없을 수 있어서 보이는 칸만 센다.
    // 휴일은 반복 없이 세고, 날짜 숫자를 일요일 색으로 그리게 Holidays에 넣는다.
    internal void UpdateMarks()
    {
        calendar.Marks.Clear();
        calendar.Holidays.Clear();
        DateTime first = calendar.FirstCell;
        for (int i = 0; i < calendar.CellCount; i++)
        {
            DateTime d = first.AddDays(i);
            List<Todo> items;
            schedule.TryGetValue(DayKey(d), out items);
            bool holiday = IsHoliday(d);
            if (holiday) calendar.Holidays.Add(d);
            int mark = DayMark(items, holiday ? new List<Repeat>() : repeats, d, calendar.Today);
            if (mark != CalendarView.MarkNone) calendar.Marks[d] = mark;
        }
        calendar.Invalidate();
    }

    // 달력 점: 모두 완료한 날은 흐린 점, 오늘 이전에 일반 항목의 미완료가 남은 날은 경고 점, 그 밖에 할 일이 있는 날은 강조 점.
    // 반복 항목은 경고 판정에서 뺀다(매일 반복이 지난 날짜를 모두 경고 점으로 덮지 않게). 완료/강조 판정에는 넣는다.
    internal static int DayMark(List<Todo> items, List<Repeat> repeats, DateTime day, DateTime today)
    {
        int total = 0, done = 0;
        bool overdue = false;
        if (items != null)
            foreach (Todo x in items)
            {
                total++;
                if (x.done) done++;
                else if (day.Date < today.Date) overdue = true;
            }
        string key = DayKey(day);
        foreach (Repeat r in repeats)
            if (Occurs(r, day)) { total++; if (r.done.Contains(key)) done++; }
        if (total == 0) return CalendarView.MarkNone;
        if (done == total) return CalendarView.MarkDone;
        return overdue ? CalendarView.MarkOverdue : CalendarView.MarkNormal;
    }

    // 화면에 보일 순서: 미완료 묶음을 위에, 완료 묶음을 맨 아래에. 각 묶음 안에서는
    // 점심 항목 → 저녁 항목(각각 입력한 순서) → "14:00 ..."처럼 H:mm/HH:mm으로 시작하는 항목(시간순) → 나머지(입력한 순서).
    // 저장 순서(items)는 바꾸지 않는다. 목록에는 Todo 자체가 들어가므로 토글·수정·삭제·미루기는 실제 항목을 가리킨다.
    internal static List<Todo> DisplayOrder(List<Todo> items)
    {
        var result = new List<Todo>();
        foreach (bool done in new[] { false, true })
        {
            var lunch = new List<Todo>();
            var dinner = new List<Todo>();
            var timed = new List<Todo>();
            var rest = new List<Todo>();
            var minutes = new Dictionary<Todo, int>();
            foreach (Todo x in items)
            {
                if (x.done != done) continue;
                Match m = TimePrefix.Match(x.text ?? "");
                if (IsLunch(x.text)) lunch.Add(x);
                else if (IsDinner(x.text)) dinner.Add(x);
                else if (m.Success) { minutes[x] = int.Parse(m.Groups[1].Value) * 60 + int.Parse(m.Groups[2].Value); timed.Add(x); }
                else rest.Add(x);
            }
            // List.Sort는 안정 정렬이 아니므로, 같은 시각이면 저장 순서로 비교한다.
            timed.Sort((a, b) => minutes[a] != minutes[b] ? minutes[a].CompareTo(minutes[b]) : items.IndexOf(a).CompareTo(items.IndexOf(b)));
            result.AddRange(lunch);
            result.AddRange(dinner);
            result.AddRange(timed);
            result.AddRange(rest);
        }
        return result;
    }

    Todo TodoAt(Point p)
    {
        int i = scheduleList.IndexFromPoint(p);
        return i >= 0 && scheduleList.GetItemRectangle(i).Contains(p) ? scheduleList.Items[i] as Todo : null; // 검색 결과(Hit)는 null
    }

    // 줄 오른쪽 끝의 [✕] 누르는 범위: 글리프 14px + 양옆 여백(오른쪽 끝까지)
    static bool InDelete(Rectangle row, Point p) { return p.X >= row.Right - 26; }

    // 마우스가 올라간 줄과 [✕] 위인지를 바꾸고, 바뀐 줄만 다시 그린다. row -1이면 지운다.
    void SetHover(int row, bool onDelete)
    {
        if (row == hoverRow && onDelete == hoverDelete) return;
        int old = hoverRow;
        hoverRow = row;
        hoverDelete = onDelete;
        foreach (int i in new[] { old, row })
            if (i >= 0 && i < scheduleList.Items.Count) scheduleList.Invalidate(scheduleList.GetItemRectangle(i));
    }

    void UpdateHover(Point p)
    {
        int i = scheduleList.IndexFromPoint(p);
        if (i < 0 || !scheduleList.GetItemRectangle(i).Contains(p) || searching) i = -1; // 검색 중에는 호버 ✕ 없음
        SetHover(i, i >= 0 && InDelete(scheduleList.GetItemRectangle(i), p));
    }

    // "점심 · ", "저녁 · " 빠른 입력으로 쓴 앞부분. 목록에서는 이 부분 대신 작은 "점심"/"저녁" 배지를 그린다.
    static readonly Regex MealPrefix = new Regex(@"^(점심|저녁)\s*·\s*");

    // 점심·저녁 배지를 붙이는 항목. 목록 위로 올리는 판별(DisplayOrder)도 같은 규칙을 쓴다.
    static bool IsLunch(string text) { return (text ?? "").StartsWith("점심"); }
    static bool IsDinner(string text) { return (text ?? "").StartsWith("저녁"); }

    // 할 일 행: 왼쪽 체크박스, "점심"/"저녁"으로 시작하면 작은 배지(점심은 on 색, 저녁은 dinner 색), 그 뒤에 내용.
    // 완료한 항목은 취소선 + text3 색으로 그린다(완료 묶음은 DisplayOrder가 맨 아래로 보낸다).
    // 검색 결과(Hit) 행: 체크박스 대신 날짜 배지, 지난 쪽 첫 줄 위에 1px 구분선, 일치 글자 강조. 호버 ✕·오른쪽 ↻는 없다.
    void DrawScheduleItem(object sender, DrawItemEventArgs e)
    {
        Theme t = Theme.Cur;
        Graphics g = e.Graphics;
        Rectangle r = e.Bounds;
        using (var b = new SolidBrush(t.List)) g.FillRectangle(b, r);
        scheduleList.PaintPicture(g, r); // 목록 그림 중 이 행에 걸친 부분(스크롤해도 목록 기준 같은 자리)
        if (e.Index < 0 || e.Index >= scheduleList.Items.Count) return;
        bool sel = (e.State & DrawItemState.Selected) != 0;
        var hit = scheduleList.Items[e.Index] as Hit;
        var todo = hit != null ? hit.todo : (Todo)scheduleList.Items[e.Index];
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        if (sel) Draw.Fill(g, r, 4, t.RowSel);
        var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
        int x = r.X + CheckWidth + 2;
        if (hit != null)
        {
            if (hit.split) using (var b = new SolidBrush(t.BorderStrong)) g.FillRectangle(b, r.X + 6, r.Y, r.Width - 12, 1);
            x = Math.Max(r.X + 66, DrawBadge(g, r, hit, flags) + 6); // 내용은 66에서 시작(배지가 넓은 반복 줄만 뒤로)
        }
        else
        {
            var box = new Rectangle(r.X + 7, r.Y + (r.Height - 14) / 2, 14, 14);
            if (todo.done)
            {
                Draw.Fill(g, box, 3, t.Accent);
                using (var p = new Pen(t.OnAccent, 1.6f))
                    g.DrawLines(p, new PointF[] { new PointF(box.X + 3.5f, box.Y + 7), new PointF(box.X + 6, box.Y + 9.5f), new PointF(box.X + 10.5f, box.Y + 4.5f) });
            }
            else Draw.Stroke(g, box, 3, sel ? t.Accent : t.Text2, false);
        }
        string text = todo.text ?? "";
        bool lunch = IsLunch(text);
        if (lunch || IsDinner(text))
        {
            string name = lunch ? "점심" : "저녁";
            text = MealPrefix.Replace(text, "");
            Color bg = todo.done ? t.List : lunch ? t.OnBg : t.DinnerBg, border = todo.done ? t.Border : lunch ? t.OnBorder : t.DinnerBorder;
            var pill = new Rectangle(x, r.Y + (r.Height - 16) / 2, TextRenderer.MeasureText(g, name, Fonts.Badge, Size.Empty, flags).Width + 10, 16);
            Draw.Box(g, pill, 8, bg, border, border, 1);
            TextRenderer.DrawText(g, name, Fonts.Badge, pill, todo.done ? t.Text3 : lunch ? t.OnText : t.DinnerText, flags | TextFormatFlags.HorizontalCenter);
            x = pill.Right + 6;
        }
        int right = r.Right - 8;
        if (hit != null) { DrawHitText(g, r, hit, text, x, right, flags); return; }
        if (e.Index == hoverRow) // 마우스가 올라간 줄: 오른쪽 끝에 [✕](반복 항목이면 ↻ 대신)
        {
            TextRenderer.DrawText(g, Glyphs.Cancel, Fonts.Icons(12), new Rectangle(right - 14, r.Y, 14, r.Height), hoverDelete ? t.Danger : t.Text2,
                flags | TextFormatFlags.HorizontalCenter);
            right -= 14 + 6;
        }
        else if (todo.repeat != null) // 반복 항목: 줄 오른쪽 끝에 작은 ↻
        {
            TextRenderer.DrawText(g, Glyphs.Repeat, Fonts.Icons(12), new Rectangle(right - 14, r.Y, 14, r.Height), todo.done ? t.Text3 : t.Text2,
                flags | TextFormatFlags.HorizontalCenter);
            right -= 14 + 6;
        }
        TextRenderer.DrawText(g, text, todo.done ? Fonts.UiStrike : Fonts.Ui, new Rectangle(x, r.Y, right - x, r.Height),
            todo.done ? t.Text3 : t.Text, flags | TextFormatFlags.EndEllipsis);
    }

    // 검색 결과 날짜 배지(높이 16, 너비 54, 모서리 4, border-strong 1px, 11px text-2): "10/06 월", 오늘은 "오늘"(accent),
    // 반복은 ↻ + 규칙(글이 54에 안 들어가면 배지를 넓힌다). 지난·완료 줄은 테두리 border, 글자 text-3. 배지 오른쪽 끝을 돌려준다.
    int DrawBadge(Graphics g, Rectangle r, Hit hit, TextFormatFlags flags)
    {
        Theme t = Theme.Cur;
        bool rep = hit.todo.repeat != null, today = !rep && hit.day == calendar.Today, dim = hit.past || hit.todo.done;
        string first = rep ? Glyphs.Repeat : today ? "오늘" : hit.day.ToString("MM'/'dd", CultureInfo.InvariantCulture);
        string second = rep ? ShortRule(hit.todo.repeat) : today ? "" : CalendarView.DayNames[(int)hit.day.DayOfWeek];
        Font font = rep ? Fonts.Icons(10) : today ? Fonts.Small : Fonts.SmallNum;
        int w1 = TextRenderer.MeasureText(g, first, font, Size.Empty, flags).Width;
        int w2 = second.Length == 0 ? 0 : TextRenderer.MeasureText(g, second, Fonts.Small, Size.Empty, flags).Width;
        int w = w1 + (w2 > 0 ? 3 + w2 : 0);
        var badge = new Rectangle(r.X + 6, r.Y + 6, Math.Max(54, w + 4), 16);
        Draw.Stroke(g, badge, 4, dim ? t.Border : t.BorderStrong, false);
        Color c = dim ? t.Text3 : today ? t.Accent : t.Text2;
        int bx = badge.X + (badge.Width - w) / 2;
        TextRenderer.DrawText(g, first, font, new Rectangle(bx, badge.Y, w1, badge.Height), c, flags);
        if (w2 > 0) TextRenderer.DrawText(g, second, Fonts.Small, new Rectangle(bx + w1 + 3, badge.Y, w2, badge.Height), c, flags);
        return badge.Right;
    }

    // 검색 결과 내용(shown은 점심·저녁 앞부분을 뺀 글): 일치 글자는 accent + Bold(완료 줄은 Bold만, text-3).
    // 지난 줄은 text-2, 완료는 text-3 + 취소선. 넘치면 넘친 자리에서 …로 줄인다.
    void DrawHitText(Graphics g, Rectangle r, Hit hit, string shown, int x, int right, TextFormatFlags flags)
    {
        Theme t = Theme.Cur;
        Todo todo = hit.todo;
        string text = todo.text ?? "";
        int skip = text.Length - shown.Length; // 배지로 대신 보인 "점심 · " 길이
        Color normal = todo.done ? t.Text3 : hit.past ? t.Text2 : t.Text, strong = todo.done ? t.Text3 : t.Accent;
        Font plain = todo.done ? Fonts.UiStrike : Fonts.Ui, bold = todo.done ? Fonts.UiBoldStrike : Fonts.UiBold;
        int pos = 0;
        foreach (int[] m in MatchRanges(text, scheduleInput.Text))
        {
            int a = Math.Max(m[0] - skip, pos), b = m[0] + m[1] - skip;
            if (b <= a) continue;
            if (!DrawRun(g, shown.Substring(pos, a - pos), plain, normal, r, ref x, right, flags)
                || !DrawRun(g, shown.Substring(a, b - a), bold, strong, r, ref x, right, flags)) return;
            pos = b;
        }
        DrawRun(g, shown.Substring(pos), plain, normal, r, ref x, right, flags);
    }

    // 글 조각 하나를 x에 그리고 x를 옮긴다. right를 넘으면 남은 너비에 …로 줄여 그리고 false.
    static bool DrawRun(Graphics g, string s, Font f, Color c, Rectangle r, ref int x, int right, TextFormatFlags flags)
    {
        if (s.Length == 0) return true;
        int w = TextRenderer.MeasureText(g, s, f, Size.Empty, flags).Width;
        bool fits = x + w <= right;
        TextRenderer.DrawText(g, s, f, new Rectangle(x, r.Y, fits ? w : Math.Max(0, right - x), r.Height), c, fits ? flags : flags | TextFormatFlags.EndEllipsis);
        x += w;
        return fits;
    }

    // Enter·[추가]: 새 할 일을 끝에 붙인다. [↻]로 반복을 골라 두었으면 선택한 날짜에서 시작하는 반복 일정을 만들고 반복 없음으로 되돌린다.
    // [할일] 버튼이 점심·저녁이면 "점심 · "/"저녁 · "을 앞에 붙이고(이미 점심·저녁으로 시작하면 그대로) 기본으로 되돌린다.
    // 수정 중이면([저장]) 그 항목의 text를 바꾼다(빈 내용이면 그대로 둔다). 반복 항목은 반복 전체의 text가 바뀐다.
    // [↻]에서 보류한 규칙·종료일이 있으면 함께 적용한다: 반복 항목은 반복 전체에, 일반 항목은 그 날짜에서 시작하는 반복으로 바꾼다.
    void AddSchedule()
    {
        string text = scheduleInput.Text.Trim();
        if (editing != null)
        {
            if (text.Length == 0) return;
            Todo todo = editing;
            string rule = editRule, until = editUntil;
            bool pending = editPending;
            CancelEdit();
            if (todo.repeat != null)
            {
                todo.repeat.text = text;
                if (pending) { todo.repeat.rule = rule; todo.repeat.until = until; }
            }
            else if (pending && rule != null) { ConvertToRepeat(todo, rule, until, text); return; }
            else todo.text = text;
            SaveSchedule();
            ShowSchedule();
            SelectTodo(todo);
            return;
        }
        if (text.Length > 0 && newRule != null && newUntil != null && string.CompareOrdinal(newUntil, SelectedKey()) < 0)
        {
            RememberWindow();
            ChoiceForm.Ask(this, "종료일(" + UntilLabel(newUntil) + ")이 시작일보다 앞입니다.\n[↻]에서 종료일을 다시 정하세요.", "확인");
            return;
        }
        scheduleInput.Text = "";
        if (text.Length > 0)
        {
            if (meal != 0 && !IsLunch(text) && !IsDinner(text)) text = MealNames[meal] + " · " + text;
            SetMeal(0);
            if (newRule != null)
            {
                repeats.Add(new Repeat { id = Guid.NewGuid().ToString("N"), text = text, start = SelectedKey(), rule = newRule, until = newUntil });
                SetNewRepeat(null, null);
            }
            else
            {
                List<Todo> items;
                if (!schedule.TryGetValue(SelectedKey(), out items) || items == null) schedule[SelectedKey()] = items = new List<Todo>();
                items.Add(new Todo { text = text });
            }
            SaveSchedule();
            ShowSchedule();
        }
    }

    // 반복 항목은 목록을 다시 채울 때마다 새 Todo로 만들어지므로 같은 반복이면 같은 항목으로 본다.
    static bool Same(Todo a, Todo b) { return a == b || (a != null && b != null && a.repeat != null && a.repeat == b.repeat); }

    void SelectTodo(Todo todo)
    {
        foreach (Todo x in scheduleList.Items) if (Same(x, todo)) { scheduleList.SelectedItem = x; return; }
    }

    // 더블클릭·메뉴 [수정]: 내용을 입력칸에 넣고 [추가](+)를 [저장](✓)으로 바꾼다.
    // 반복 항목이면 [↻]가 켜짐 바탕이 되고 툴팁으로 "반복 전체 수정"임을 알린다.
    void BeginEdit(Todo todo)
    {
        if (todo == null) return;
        SetMeal(0);
        editing = todo;
        editRule = editUntil = null;
        editPending = false;
        scheduleList.SelectedItem = todo;
        addButton.Glyph = Glyphs.Check;
        tip.SetToolTip(addButton, todo.repeat != null ? "반복 전체 저장 (모든 날짜의 내용이 바뀜)" : "저장");
        scheduleInput.Text = todo.text ?? "";
        UpdateRepeatButton();
        ActivateForInput();
        scheduleInput.Select(scheduleInput.Text.Length, 0);
    }

    // 수정을 그만두고 입력칸을 비운다(Esc, 날짜 바꿈, 저장 뒤). [↻]에서 보류한 규칙·종료일도 버린다.
    void CancelEdit()
    {
        if (editing == null) return;
        editing = null;
        editRule = editUntil = null;
        editPending = false;
        addButton.Glyph = Glyphs.Add;
        tip.SetToolTip(addButton, "추가");
        scheduleInput.Text = "";
        UpdateRepeatButton();
    }

    // [↻]: 반복을 골라 두었거나(수정 중 보류 포함) 반복 항목을 수정 중이면 켜짐 바탕. 툴팁은 지금(보류 중이면 보류한) 규칙과 종료일.
    void UpdateRepeatButton()
    {
        string rule = MenuRule(), label = RuleLabel(rule, RepeatStart()) + " · " + UntilLabel(MenuUntil());
        if (editing != null && editing.repeat != null)
        {
            repeatButton.Checked = true;
            tip.SetToolTip(repeatButton, "반복 전체 수정 중: " + label + (editPending ? " (저장하면 적용)" : "") + "\n저장하면 모든 날짜의 내용이 바뀝니다");
            return;
        }
        repeatButton.Checked = rule != null;
        tip.SetToolTip(repeatButton, rule == null ? "반복: 없음" : "반복: " + label + (editing != null ? "\n저장하면 이 날짜에서 시작하는 반복으로 바뀝니다" : ""));
    }

    // [↻] 메뉴가 다루는 규칙·종료일·시작일: 수정 중이면 보류한 값(없으면 그 항목의 지금 값)과 그 항목의 시작일, 아니면 새 항목용과 선택한 날짜.
    string MenuRule() { return editing == null ? newRule : editPending ? editRule : editing.repeat != null ? editing.repeat.rule : null; }
    string MenuUntil() { return editing == null ? newUntil : editPending ? editUntil : editing.repeat != null ? editing.repeat.until : null; }
    DateTime RepeatStart() { return editing != null && editing.repeat != null ? ParseDay(editing.repeat.start) : calendar.SelectedDate; }

    void ChooseRepeat(string rule, string until)
    {
        if (editing == null) { SetNewRepeat(rule, until); return; }
        editRule = rule;
        editUntil = until;
        editPending = true;
        UpdateRepeatButton();
    }

    void SetNewRepeat(string rule, string until)
    {
        newRule = rule;
        newUntil = until;
        UpdateRepeatButton();
    }

    void PickNewUntil()
    {
        string until = PickDate(MenuUntil(), RepeatStart());
        if (until != null) ChooseRepeat(MenuRule(), until);
    }

    // 일반 항목 todo(선택한 날짜)를 그 날짜에서 시작하는 반복으로 바꾼다. 완료였으면 그 날짜를 done에 넣는다. 그날 목록이 비면 키를 지운다.
    // 수정 중 [↻] 저장과 할 일 메뉴 [반복으로 바꾸기 ▸]가 같이 쓴다. 휴일이면 그날 목록에서 숨겨지므로 알린다.
    void ConvertToRepeat(Todo todo, string rule, string until, string text)
    {
        string key = SelectedKey();
        List<Todo> items = SelectedItems();
        if (todo == null || todo.repeat != null || items == null || !items.Remove(todo)) return;
        if (items.Count == 0) schedule.Remove(key);
        var r = new Repeat { id = Guid.NewGuid().ToString("N"), text = text, start = key, rule = rule, until = until };
        if (todo.done) r.done.Add(key);
        repeats.Add(r);
        SaveSchedule();
        ShowSchedule();
        SelectTodo(new Todo { repeat = r });
        if (IsHoliday(calendar.SelectedDate))
        {
            RememberWindow();
            ChoiceForm.Ask(this, "휴일이라 이 날짜에는 반복 일정이 숨겨집니다", "확인");
        }
    }

    // 종료일 고르기. min(시작일)보다 앞 날짜는 고를 수 없다. 취소하면 null.
    string PickDate(string current, DateTime min)
    {
        RememberWindow();
        DateTime initial = ParseDay(current);
        using (var f = new DateForm(initial == DateTime.MinValue ? min : initial, min))
            return f.ShowDialog(this) == DialogResult.OK ? DayKey(f.Date) : null;
    }

    void PickUntil(Todo todo)
    {
        if (todo == null || todo.repeat == null) return;
        string until = PickDate(todo.repeat.until, ParseDay(todo.repeat.start));
        if (until != null) SetUntil(todo, until);
    }

    // 반복 항목 메뉴: 종료일 설정/없음, 규칙 변경(시작일은 그대로).
    void SetUntil(Todo todo, string until)
    {
        if (todo == null || todo.repeat == null || !repeats.Contains(todo.repeat)) return;
        todo.repeat.until = until;
        SaveSchedule();
        ShowSchedule();
        UpdateRepeatButton();
    }

    void ChangeRule(Todo todo, string rule)
    {
        if (todo == null || todo.repeat == null || !repeats.Contains(todo.repeat)) return;
        todo.repeat.rule = rule;
        SaveSchedule();
        ShowSchedule();
        UpdateRepeatButton();
    }

    // [할일] 상태를 바꾼다: 버튼 글자(할일/점심/저녁), 켜짐 색(할일은 중립 회색, 점심·저녁은 배지 색), 툴팁, 입력칸 안내 글.
    // 세 상태 모두 켜짐으로 그린다. 점심·저녁 안내 글은 입력칸에 커서가 있어도 보이게 한다(EM_SETCUEBANNER wParam TRUE). 기본은 예전처럼 커서가 오면 숨는다.
    void SetMeal(int m)
    {
        meal = m;
        lunchButton.Text = MealNames[m];
        lunchButton.Checked = true;
        lunchButton.Neutral = m == 0;
        lunchButton.Dinner = m == 2;
        tip.SetToolTip(lunchButton, "지금: " + MealNames[m] + "\n누르면 할일 → 점심 → 저녁");
        if (scheduleInput.IsHandleCreated)
            SendMessage(scheduleInput.Handle, 0x1501, (IntPtr)(m == 0 ? 0 : 1), m == 0 ? "새 할 일 입력" : MealNames[m] + " 약속 상대");
    }

    // [붙여넣기]: 클립보드 글자를 채운 붙여넣기 창(PasteForm)을 띄우고, [저장]하면 MeetingParser로 해석한 결과를 그 날짜의 일반 항목으로 추가한다.
    // 날짜가 없으면 선택한 날짜를 쓴다. 휴일이어도 저장한다(창의 결과 줄이 미리 알린다). 클립보드가 비어 있으면 빈 창으로 연다.
    internal static Func<string> ReadClipboard = ReadClipboardText; // 테스트에서 가짜 함수로 바꿔 끼운다

    // UI 스레드(STA)에서 부른다. 다른 프로그램이 클립보드를 잡고 있으면(ExternalException) 100ms 간격으로 5번까지 다시 읽는다. 글자가 없으면 null.
    static string ReadClipboardText()
    {
        for (int i = 1; ; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
            catch (ExternalException) { if (i >= 5) throw; Thread.Sleep(100); }
        }
    }

    internal void PasteMeeting()
    {
        RememberWindow();
        string text;
        try { text = ReadClipboard(); }
        catch (ExternalException)
        {
            ChoiceForm.Ask(this, "다른 프로그램이 클립보드를 쓰고 있어서 읽지 못했습니다.\n잠시 뒤 다시 눌러 주세요.", "확인");
            return;
        }
        using (var f = new PasteForm(text, Now().Date, calendar.SelectedDate, IsHoliday))
            if (f.ShowDialog(this) == DialogResult.OK) AddPasted(f.Date, f.Result);
    }

    // day의 일반 항목 끝에 text를 붙여 저장하고, 달력 선택을 그 날짜로 옮겨 새 항목을 선택해 보인다.
    internal void AddPasted(DateTime day, string text)
    {
        CancelEdit();
        string key = DayKey(day);
        List<Todo> items;
        if (!schedule.TryGetValue(key, out items) || items == null) schedule[key] = items = new List<Todo>();
        var todo = new Todo { text = text };
        items.Add(todo);
        SaveSchedule();
        calendar.SelectedDate = day;
        ShowSchedule();
        SelectTodo(todo);
    }

    List<Todo> SelectedItems()
    {
        List<Todo> items;
        return schedule.TryGetValue(SelectedKey(), out items) ? items : null;
    }

    // 완료/미완료를 바꾸고 바로 저장한다. 항목이 다른 묶음으로 옮겨 가므로 선택은 지우고(눌렀던 행에 다른 항목이 와도
    // 그 항목이 선택된 것처럼 보이지 않게), 스크롤 위치는 그대로 둔다.
    // 반복 항목은 그 날짜만 완료/미완료로 바꾼다(done 목록).
    void ToggleTodo(Todo todo)
    {
        if (todo.repeat != null)
        {
            if (!repeats.Contains(todo.repeat)) return;
            if (!todo.repeat.done.Remove(SelectedKey())) todo.repeat.done.Add(SelectedKey());
        }
        else
        {
            List<Todo> items = SelectedItems();
            if (items == null || !items.Contains(todo)) return;
            todo.done = !todo.done;
        }
        SaveSchedule();
        int top = scheduleList.TopIndex, row = scheduleList.Items.IndexOf(todo);
        ShowSchedule();
        // 목록을 다시 채우면 캐럿이 0행으로 가서, 버튼을 뗄 때 목록이 맨 위로 스크롤된다. 캐럿을 눌렀던(보이는) 행에 두고 선택만 지운다.
        if (row >= 0 && row < scheduleList.Items.Count) scheduleList.SelectedIndex = row;
        scheduleList.SelectedIndex = -1;
        scheduleList.TopIndex = top;
    }

    // 반복 항목은 [이번만 삭제](그 날짜를 skip에) / [전체 삭제](반복을 지움) / [취소]를 묻는다.
    void DeleteTodo(Todo todo)
    {
        if (todo == null) return;
        if (todo.repeat != null)
        {
            if (!repeats.Contains(todo.repeat)) return;
            RememberWindow();
            int choice = ChoiceForm.Ask(this, "'" + todo.repeat.text + "'은(는) 반복 일정입니다.\n이 날짜만 지울까요, 반복 전체를 지울까요?", "이번만 삭제", "전체 삭제", "취소");
            if (choice == 0) DeleteRepeat(todo, false);
            else if (choice == 1) DeleteRepeat(todo, true);
            return;
        }
        List<Todo> items = SelectedItems();
        if (items == null || !items.Remove(todo)) return;
        if (todo == editing) CancelEdit();
        if (items.Count == 0) schedule.Remove(SelectedKey());
        SaveSchedule();
        ShowSchedule();
    }

    internal void DeleteRepeat(Todo todo, bool all)
    {
        if (Same(todo, editing)) CancelEdit();
        if (all) repeats.Remove(todo.repeat);
        else if (!todo.repeat.skip.Contains(SelectedKey())) todo.repeat.skip.Add(SelectedKey());
        SaveSchedule();
        ShowSchedule();
    }

    // 선택한 날짜 +1일의 끝으로 옮기고 미완료로 되돌린다. 보던 날짜는 그대로 둔다.
    void PostponeTodo(Todo todo) { MoveToDay(todo, calendar.SelectedDate.AddDays(1), false); }

    // 선택한 날짜의 todo를 day의 끝으로 옮긴다([내일로 미루기]·끌어다 놓기·[다른 날로 옮기기]). 보던 날짜는 그대로 둔다.
    // keepDone이면 완료 상태 그대로, 아니면 미완료로. 같은 날짜면 아무것도 하지 않는다.
    // 반복 항목은 이번만: 그 날짜를 skip에 넣고, day에 같은 text의 일반 항목을 하나 추가한다.
    void MoveToDay(Todo todo, DateTime day, bool keepDone)
    {
        if (todo == null || day.Date == calendar.SelectedDate) return;
        if (Same(todo, editing)) CancelEdit();
        string next = DayKey(day);
        bool done = keepDone && todo.done;
        if (todo.repeat != null)
        {
            if (!repeats.Contains(todo.repeat)) return;
            if (!todo.repeat.skip.Contains(SelectedKey())) todo.repeat.skip.Add(SelectedKey());
            List<Todo> dst;
            if (!schedule.TryGetValue(next, out dst) || dst == null) schedule[next] = dst = new List<Todo>();
            dst.Add(new Todo { text = todo.repeat.text, done = done });
        }
        else if (!MoveTodo(schedule, SelectedKey(), next, todo)) return;
        else todo.done = done;
        SaveSchedule();
        ShowSchedule();
    }

    // 우클릭 [다른 날로 옮기기]: 날짜 고르기. 달력이 접혀 있으면 편다. 달력 날짜를 누르면 그날로 옮기고(PickDay),
    // Esc나 달력 밖 클릭(ClickFilter)이면 취소한다. 달력 머리줄([주|월] [오늘] [◀] [▶])은 그대로 쓸 수 있다.
    void StartPick(Todo todo)
    {
        if (todo == null || searching) return;
        if (!calendarOpen) { calendarOpen = true; calendarPanel.Visible = true; UpdateToolbar(); ResizeAnchored(); SaveState(); }
        pickTodo = todo;
        pickFrom = calendar.SelectedDate;
        calendar.Pick = PickDay;
        escTimer.Start();
        ShowSchedule();
        SelectTodo(todo);
    }

    // 날짜 고르기를 끝내고(옮기든 취소하든) 고르기 시작할 때 보던 날짜로 돌아간다.
    void EndPick()
    {
        if (pickTodo == null) return;
        pickTodo = null;
        calendar.Pick = null;
        if (calendar.SelectedDate != pickFrom) calendar.SelectedDate = pickFrom; // DateChanged가 목록을 다시 채운다
        else ShowSchedule();
    }

    void PickDay(DateTime day)
    {
        Todo todo = pickTodo;
        EndPick();
        MoveToDay(todo, day, true);
    }

    // 끄는 중인 화면 좌표 아래의 달력 날짜 칸(달력이 안 보이거나 칸 밖이면 null)
    DateTime? DropDay(Point screen) { return calendar.Visible ? calendar.DateAt(calendar.PointToClient(screen)) : null; }

    // from 날짜의 todo를 to 날짜 끝으로 옮긴다(done=false). from에 남은 항목이 없으면 그 날짜 키를 지운다.
    internal static bool MoveTodo(Dictionary<string, List<Todo>> s, string from, string to, Todo todo)
    {
        List<Todo> src, dst;
        if (todo == null || !s.TryGetValue(from, out src) || src == null || !src.Remove(todo)) return false;
        if (src.Count == 0) s.Remove(from);
        if (!s.TryGetValue(to, out dst) || dst == null) s[to] = dst = new List<Todo>();
        todo.done = false;
        dst.Add(todo);
        return true;
    }

    // 평소에는 포커스를 가져가지 않지만, 입력칸을 누를 때만 창을 활성화해서 글자(한글 포함)를 칠 수 있게 한다.
    void ActivateForInput()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg != Handle) previousWindow = fg;
        inputActivation = true;
        try { Activate(); } finally { inputActivation = false; }
        scheduleInput.Focus();
    }

    // Delete: 덱이 활성일 때만 키가 오므로(평소 NOACTIVATE) 다른 프로그램의 Delete는 건드리지 않는다.
    // 선택한 항목이 있으면 우클릭 [삭제]처럼 지운다. 단 입력칸에 포커스가 있고 글자가 있으면 원래대로 글자를 지운다.
    // 수정 중에는 입력칸에 포커스가 있으면(비어 있어도) 늘 글자 편집으로만 쓴다(수정 중인 항목이 지워지지 않게).
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Delete && DeleteSelected()) return true;
        if (keyData == (Keys.Control | Keys.F)) { StartSearch(); return true; } // 일정 검색(창이 활성일 때만 키가 온다)
        return base.ProcessCmdKey(ref msg, keyData);
    }

    internal bool DeleteSelected()
    {
        var todo = scheduleList.SelectedItem as Todo;
        if (todo == null || (scheduleInput.Focused && (scheduleInput.TextLength > 0 || editing != null))) return false;
        Later(delegate { DeleteTodo(todo); });
        return true;
    }

    // DEX가 활성 창이면, 입력칸을 누르기 전에 활성이던 창으로 포커스를 돌려준다.
    void RestoreFocus()
    {
        if (previousWindow != IntPtr.Zero && GetForegroundWindow() == Handle) SetForegroundWindow(previousWindow);
        previousWindow = IntPtr.Zero;
    }

    // 제목줄의 빈 곳과 이름은 HTCAPTION으로 돌려줘서 끌면 창이 움직이게 한다. 버튼·슬라이더는 자식 창이라 따로 받는다.
    // 제목줄 우클릭은 기본 메뉴를 열고, 두 번 클릭해도 최대화하지 않는다.
    // 창이나 자식 컨트롤을 누르면(제목줄 끌기 포함) 활성화되지 않으므로 WM_MOUSEACTIVATE에서 Z 순서만 올린다.
    // 두 번째 실행이 보낸 "YYDeck_Show"는 복원, 창 이동이 끝나면(WM_EXITSIZEMOVE) 위치를 저장한다.
    // 작업 표시줄 버튼: 활성 창이면 Windows가 SC_MINIMIZE를, 아니면 활성화(WM_ACTIVATE, 비활성화되는 창이 작업 표시줄)를 보낸다.
    // 둘 다 트레이로 최소화한다. 그 밖의 최소화(SC_MINIMIZE, Win+M 등으로 최소화됨)도 트레이로 보내고, 숨긴 창의 SC_RESTORE는 복원한다.
    // WM_SETICON은 WinForms가 보내는 Form.Icon 대신 크기별로 그린 닭 아이콘(작은 16 / 큰 32·48)을 넣는다.
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == ShowMessage && ShowMessage != 0) { ShowDeck(); return; }
        if (m.Msg == WM_SETICON && smallIconHandle != IntPtr.Zero) m.LParam = (int)m.WParam == 0 ? smallIconHandle : bigIconHandle;
        if (m.Msg == WM_SYSCOMMAND && ((int)m.WParam & 0xFFF0) == SC_MINIMIZE) { Later(HideDeck); return; }
        if (m.Msg == WM_SYSCOMMAND && ((int)m.WParam & 0xFFF0) == SC_RESTORE && !Visible) { Later(ShowDeck); return; }
        if (m.Msg == WM_ACTIVATE && ((int)m.WParam & 0xFFFF) == WA_ACTIVE && !inputActivation && Visible && IsTaskbar(m.LParam)) Later(HideDeck);
        if (m.Msg == WM_SIZE && (int)m.WParam == SIZE_MINIMIZED)
            Later(delegate { if (WindowState != FormWindowState.Minimized) return; HideDeck(); WindowState = FormWindowState.Normal; });
        if (m.Msg == WM_EXITSIZEMOVE) SaveState();
        if (m.Msg == WM_MOUSEACTIVATE) BringToTop();
        if ((m.Msg == WM_NCRBUTTONUP || m.Msg == WM_NCLBUTTONDBLCLK) && (int)m.WParam == HTCAPTION)
        {
            if (m.Msg == WM_NCRBUTTONUP) menu.Show(ScreenPoint(m.LParam));
            return;
        }
        base.WndProc(ref m);
        if (m.Msg == WM_NCHITTEST && (int)m.Result == HTCLIENT && PointToClient(ScreenPoint(m.LParam)).Y < TitleHeight)
            m.Result = (IntPtr)HTCAPTION;
    }

    // 작업 표시줄(주 모니터 Shell_TrayWnd, 다른 모니터 Shell_SecondaryTrayWnd)이나 그 안의 창이면 true
    static bool IsTaskbar(IntPtr hwnd)
    {
        IntPtr root = hwnd == IntPtr.Zero ? IntPtr.Zero : GetAncestor(hwnd, 2); // GA_ROOT
        if (root == IntPtr.Zero) return false;
        var cls = new StringBuilder(32);
        GetClassName(root, cls, cls.Capacity);
        return cls.ToString() == "Shell_TrayWnd" || cls.ToString() == "Shell_SecondaryTrayWnd";
    }

    static Point ScreenPoint(IntPtr lParam)
    {
        long v = lParam.ToInt64();
        return new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
    }

    // 클릭해도 DEX 창이 포커스를 가져가지 않게 해서, 단축키가 원래 작업 중이던 창으로 가게 한다.
    // 보이는 동안 작업 표시줄·Alt+Tab에 나오게 WS_EX_APPWINDOW를 붙인다(NOACTIVATE 창은 이것이 있어야 작업 표시줄에 나옴).
    // WS_MINIMIZEBOX: 테두리 없는 창도 작업 표시줄 버튼으로 최소화(SC_MINIMIZE)를 받게 한다(WndProc에서 트레이로 보냄).
    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle = (cp.ExStyle | WS_EX_NOACTIVATE | WS_EX_APPWINDOW) & ~WS_EX_TOOLWINDOW;
            cp.Style |= WS_MINIMIZEBOX;
            return cp;
        }
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    void LoadConfig()
    {
        try
        {
            config = ReadConfig(configPath);
            history.Clear();
            DeckIcons.Clear();
            Render((List<object>)config["buttons"]);
        }
        catch (Exception ex)
        {
            MessageBox.Show("설정 파일을 읽을 수 없습니다.\n" + configPath + "\n\n" + ex.Message, AppName);
        }
    }

    void Render(List<object> buttons)
    {
        current = buttons;
        int cols = Num(config, "columns", 4);
        int size = Num(config, "buttonSize", 80), height = (int)Math.Round(size * 0.8); // buttonSize는 가로, 세로는 0.8배(80 → 64)

        // 컬렉션을 돌면서 Dispose하면 도중에 목록이 줄어 절반이 남으므로, 배열로 복사한 뒤 지운다.
        var old = new Control[grid.Controls.Count];
        grid.Controls.CopyTo(old, 0);
        grid.Controls.Clear();
        deckTip.RemoveAll(); // 툴팁이 지운 버튼을 붙들고 있지 않게 한다
        foreach (Control c in old) c.Dispose();

        var items = new List<object>();
        if (history.Count > 0) items.Add(null); // 뒤로가기 버튼 자리
        items.AddRange(buttons);
        items.Add(PlusSlot);

        for (int i = 0; i < items.Count; i++)
        {
            var def = items[i] as Dictionary<string, object>;
            var b = new DeckButton();
            b.Key = true;
            b.SetBounds(pad + (i % cols) * (size + gap), (i / cols) * (height + gap), size, height);
            b.ContextMenuStrip = menu;
            EnableDrop(b);

            if (items[i] == PlusSlot)
            {
                b.Plus = true;
                b.Click += delegate { Later(delegate { EditButton(null); }); };
            }
            else if (def == null)
            {
                b.Text = "뒤로";
                b.Back = true;
                b.Click += delegate { Render(history.Pop()); };
            }
            else
            {
                b.Text = Str(def, "label") ?? "";
                b.Tag = def;
                b.ContextMenuStrip = buttonMenu;
                b.Folder = def.ContainsKey("buttons");
                if (b.Folder) b.Click += delegate { OpenFolder(def); };
                else b.Click += delegate { RestoreFocus(); RunActions(def); };
                b.Icon = DeckIcons.For(def);
                deckTip.SetToolTip(b, DeckIcons.Describe(def, b.Icon));
            }
            grid.Controls.Add(b);
        }

        DeckIcons.DisposeRetired(); // 옛 버튼을 모두 지웠으므로 지난 Clear로 뺀 아이콘을 이제 해제한다
        int rows = Math.Max(1, (items.Count + cols - 1) / cols);
        grid.Size = new Size(2 * pad + cols * size + (cols - 1) * gap, rows * height + (rows - 1) * gap);
        ResizeAnchored();
    }

    internal void OpenFolder(Dictionary<string, object> def)
    {
        history.Push(current);
        Render((List<object>)def["buttons"]);
    }

    // ---- 버튼 편집: 바꿀 때마다 config.json에 저장하고, 보고 있던 폴더 단계를 그대로 다시 그린다 ----

    // 대화상자를 열기 전에 이전 창을 기억해 두면, 닫은 뒤 다음 단축키를 누를 때 RestoreFocus가 그 창으로 돌려준다.
    void RememberWindow()
    {
        IntPtr fg = GetForegroundWindow();
        if (fg != Handle) previousWindow = fg;
    }

    // def가 null이면 지금 단계에 새 버튼을 추가한다.
    void EditButton(Dictionary<string, object> def)
    {
        RememberWindow();
        using (var f = new EditForm(def))
        {
            if (f.ShowDialog(this) != DialogResult.OK) return;
            if (def == null) current.Add(f.Result);
        }
        Commit();
    }

    void ConfirmDelete(Dictionary<string, object> def)
    {
        RememberWindow();
        string msg = "'" + (Str(def, "label") ?? "").Replace("\n", " ") + "' 버튼을 삭제할까요?";
        var children = def.ContainsKey("buttons") ? def["buttons"] as List<object> : null;
        if (children != null && children.Count > 0) msg += "\n안의 버튼 " + CountButtons(children) + "개도 함께 삭제됩니다.";
        if (MessageBox.Show(this, msg, AppName, MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            RemoveButton(def);
    }

    // 폴더 묶음 안의 버튼 수(안쪽 폴더 묶음 속까지 모두 센다).
    internal static int CountButtons(List<object> list)
    {
        int n = 0;
        foreach (object o in list)
        {
            n++;
            var d = o as Dictionary<string, object>;
            object sub;
            if (d != null && d.TryGetValue("buttons", out sub) && sub is List<object>) n += CountButtons((List<object>)sub);
        }
        return n;
    }

    internal void AddButtons(List<Dictionary<string, object>> defs)
    {
        if (defs.Count == 0) return;
        current.AddRange(defs);
        Commit();
    }

    internal void RemoveButton(Dictionary<string, object> def)
    {
        if (current.Remove(def)) Commit();
    }

    // 같은 단계 안에서 한 칸 앞(-1) 또는 뒤(+1)로 옮긴다.
    internal void MoveButton(Dictionary<string, object> def, int delta)
    {
        int i = current.IndexOf(def), j = i + delta;
        if (i < 0 || j < 0 || j >= current.Count) return;
        current[i] = current[j];
        current[j] = def;
        Commit();
    }

    internal bool Commit()
    {
        bool ok = true;
        try { WriteConfig(configPath, config); }
        catch (Exception ex)
        {
            ok = false;
            MessageBox.Show(this, "설정 파일을 저장할 수 없습니다.\n" + configPath + "\n\n" + ex.Message, AppName);
        }
        DeckIcons.Clear(); // 대상이 바뀌었거나 파일이 새로 생겼을 수 있으므로 아이콘을 다시 받는다
        Render(current);
        return ok;
    }

    // ---- 끌어다 놓기: 파일·폴더·exe·.lnk 또는 브라우저의 http(s) 주소를 지금 단계에 버튼으로 추가 ----

    void EnableDrop(Control c)
    {
        c.AllowDrop = true;
        c.DragEnter += OnDragEnter;
        c.DragDrop += OnDragDrop;
        foreach (Control child in c.Controls) EnableDrop(child);
    }

    static List<Dictionary<string, object>> DroppedButtons(IDataObject data)
    {
        return DropToButtons(data.GetData(DataFormats.FileDrop) as string[], data.GetData(DataFormats.UnicodeText) as string);
    }

    void OnDragEnter(object sender, DragEventArgs e)
    {
        if (DroppedButtons(e.Data).Count == 0) e.Effect = DragDropEffects.None;
        else e.Effect = (e.AllowedEffect & DragDropEffects.Copy) != 0 ? DragDropEffects.Copy : DragDropEffects.Link;
    }

    void OnDragDrop(object sender, DragEventArgs e)
    {
        AddButtons(DroppedButtons(e.Data));
    }

    // 파일은 확장자를 뺀 이름, 폴더는 폴더 이름, 주소는 www.를 뺀 호스트 이름을 라벨로 쓴다.
    internal static List<Dictionary<string, object>> DropToButtons(string[] files, string text)
    {
        var result = new List<Dictionary<string, object>>();
        if (files != null)
        {
            foreach (string f in files)
            {
                string label;
                if (Directory.Exists(f))
                {
                    string dir = f.TrimEnd('\\', '/');
                    label = Path.GetFileName(dir);
                    if (label == "") label = dir;
                }
                else
                {
                    label = Path.GetFileNameWithoutExtension(f);
                    if (label == "") label = Path.GetFileName(f);
                }
                result.Add(OpenButton(label, f));
            }
        }
        else if (text != null)
        {
            string url = text.Trim().Split('\r', '\n')[0].Trim();
            Uri u;
            if (Uri.TryCreate(url, UriKind.Absolute, out u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
            {
                string host = u.Host;
                if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host.Substring(4);
                result.Add(OpenButton(host, url));
            }
        }
        return result;
    }

    static Dictionary<string, object> OpenButton(string label, string target)
    {
        var action = new Dictionary<string, object>();
        action["type"] = "open";
        action["target"] = target;
        var def = new Dictionary<string, object>();
        def["label"] = label;
        def["actions"] = new object[] { action };
        return def;
    }

    // ---- config.json 읽기/쓰기 ----

    // 버튼 목록(buttons)만 고칠 수 있게 List로 바꿔 둔다. 그 밖의 값과 키 순서는 그대로 둔다.
    // 파일이 없으면(exe만 복사한 경우) exe에 넣어 둔 기본 config.json을 꺼내 쓴다. 쓸 수 없는 폴더면 메모리에서만 쓴다.
    internal static Dictionary<string, object> ReadConfig(string path)
    {
        string json;
        if (File.Exists(path)) json = File.ReadAllText(path, Encoding.UTF8);
        else
        {
            byte[] data;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("config.json"))
            using (var ms = new MemoryStream()) { s.CopyTo(ms); data = ms.ToArray(); }
            try { File.WriteAllBytes(path, data); } catch { }
            using (var r = new StreamReader(new MemoryStream(data), Encoding.UTF8)) json = r.ReadToEnd();
        }
        var cfg = (Dictionary<string, object>)new JavaScriptSerializer().DeserializeObject(json);
        ToLists(cfg);
        return cfg;
    }

    static void ToLists(Dictionary<string, object> d)
    {
        object v;
        if (!d.TryGetValue("buttons", out v) || !(v is object[])) return;
        var list = new List<object>((object[])v);
        d["buttons"] = list;
        foreach (object o in list) if (o is Dictionary<string, object>) ToLists((Dictionary<string, object>)o);
    }

    // 저장 직전에 기존 파일을 .bak으로 덮어 복사하고, 2칸 들여쓰기 + UTF-8(BOM 없음) + LF로 쓴다.
    internal static void WriteConfig(string path, Dictionary<string, object> cfg)
    {
        var sb = new StringBuilder();
        WriteJson(sb, cfg, "");
        sb.Append('\n');
        if (File.Exists(path)) File.Copy(path, path + ".bak", true);
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    // JavaScriptSerializer에는 들여쓰기가 없어서 직접 쓴다.
    static void WriteJson(StringBuilder sb, object v, string indent)
    {
        string inner = indent + "  ";
        var d = v as Dictionary<string, object>;
        var list = v as System.Collections.IList;
        if (d != null)
        {
            if (d.Count == 0) { sb.Append("{}"); return; }
            sb.Append("{\n");
            bool first = true;
            foreach (var kv in d)
            {
                if (!first) sb.Append(",\n");
                first = false;
                sb.Append(inner);
                WriteString(sb, kv.Key);
                sb.Append(": ");
                WriteJson(sb, kv.Value, inner);
            }
            sb.Append('\n').Append(indent).Append('}');
        }
        else if (v is string) WriteString(sb, (string)v);
        else if (list != null)
        {
            if (list.Count == 0) { sb.Append("[]"); return; }
            sb.Append("[\n");
            for (int i = 0; i < list.Count; i++)
            {
                if (i > 0) sb.Append(",\n");
                sb.Append(inner);
                WriteJson(sb, list[i], inner);
            }
            sb.Append('\n').Append(indent).Append(']');
        }
        else if (v == null) sb.Append("null");
        else if (v is bool) sb.Append((bool)v ? "true" : "false");
        else if (v is IFormattable) sb.Append(((IFormattable)v).ToString(null, CultureInfo.InvariantCulture));
        else WriteString(sb, v.ToString());
    }

    // 한글 등은 그대로 쓰고, 따옴표·역슬래시·제어 문자만 이스케이프한다.
    static void WriteString(StringBuilder sb, string s)
    {
        sb.Append('"');
        foreach (char c in s)
        {
            if (c == '"') sb.Append("\\\"");
            else if (c == '\\') sb.Append("\\\\");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\t') sb.Append("\\t");
            else if (c < ' ') sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        sb.Append('"');
    }

    // 지연(delay) 동안 창이 멈추지 않도록 별도 스레드에서 순서대로 실행한다. text 동작이 클립보드를 쓰므로 STA로 만든다.
    static void RunActions(Dictionary<string, object> def)
    {
        object raw;
        if (!def.TryGetValue("actions", out raw)) return;
        var actions = (object[])raw;
        var thread = new Thread(delegate ()
        {
            foreach (Dictionary<string, object> a in actions)
            {
                try { RunAction(a); }
                catch (Exception ex)
                {
                    MessageBox.Show("동작 실행 실패: " + Str(a, "type") + "\n\n" + ex.Message, AppName);
                    return;
                }
            }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }

    static void RunAction(Dictionary<string, object> a)
    {
        switch (Str(a, "type"))
        {
            case "open":
                string target = Environment.ExpandEnvironmentVariables(Str(a, "target"));
                string args = Str(a, "args");
                if (args == null) Process.Start(target);
                else Process.Start(target, Environment.ExpandEnvironmentVariables(args));
                break;
            case "keys":
                SendKeys.SendWait(Str(a, "keys"));
                break;
            case "text":
                SendText(Str(a, "text") ?? "");
                break;
            case "delay":
                Thread.Sleep(Num(a, "ms", 0));
                break;
            default:
                throw new Exception("알 수 없는 동작 type: " + Str(a, "type"));
        }
    }

    // ---- text 동작: 클립보드에 넣고 Ctrl+V로 붙여넣은 뒤 원래 클립보드를 되돌린다 ----
    // 글자를 KEYEVENTF_UNICODE로 하나씩 보내면 한글 IME가 켜진 창에서 Enter가 뒤로 밀리거나 글자가 빠졌다.
    // 붙여넣기는 한 번에 들어가므로 순서가 어긋나지 않고, Caps Lock·한/영 상태와도 상관없다.

    // SendInput은 키를 입력 큐에 넣고 바로 돌아온다. 받는 쪽이 Ctrl+V를 읽어 클립보드를 가져가기 전에 되돌리면
    // 원래 내용이 붙여넣어지므로 기다린다. 보통 수십 ms 안에 끝나지만 바쁜 창(Office, 브라우저)을 생각해 넉넉히 300ms.
    const int PasteWaitMs = 300;
    internal static Action SendPaste = SendCtrlV; // 테스트에서 가짜 함수로 바꿔 끼운다

    static void SendText(string text)
    {
        if (text.Length == 0) return;
        DataObject backup = null;
        Retry(delegate { backup = CopyData(Clipboard.GetDataObject()); }, 1); // GetDataObject는 안에서 이미 10번(100ms 간격) 다시 시도한다
        var data = new DataObject();
        data.SetData(DataFormats.UnicodeText, Regex.Replace(text, "\r\n|\r|\n", "\r\n"));
        ExcludeFromHistory(data);
        Retry(delegate { Clipboard.SetDataObject(data, true, 0, 0); }); // 다시 시도는 Retry가 한다
        try
        {
            SendPaste();
            Thread.Sleep(PasteWaitMs);
        }
        finally
        {
            if (backup == null) Retry(EmptyClipboardNow);
            else
            {
                ExcludeFromHistory(backup); // 되돌린 원래 내용이 Win+V 기록에 한 번 더 쌓이지 않게 한다(내용 형식은 그대로)
                Retry(delegate { Clipboard.SetDataObject(backup, true, 0, 0); });
            }
        }
    }

    // Win+V 기록과 클라우드 클립보드에 남지 않게 한다(Microsoft 문서 "Clipboard Formats" > Cloud Clipboard and Clipboard History Formats).
    static void ExcludeFromHistory(DataObject data)
    {
        data.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(BitConverter.GetBytes(0))); // 4바이트 0
        data.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0))); // DWORD 0
        data.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));    // DWORD 0
    }

    // Clipboard.Clear()는 OLE 표시 형식(DataObject, Ole Private Data)을 남기므로 Win32로 완전히 비운다.
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    static void EmptyClipboardNow()
    {
        if (!OpenClipboard(IntPtr.Zero)) throw new ExternalException("OpenClipboard 실패");
        try { EmptyClipboard(); }
        finally { CloseClipboard(); }
    }

    // 클립보드의 형식을 하나씩 복사한다. 읽지 못하는 형식은 건너뛴다. 비어 있으면 null.
    static DataObject CopyData(IDataObject src)
    {
        if (src == null) return null;
        var copy = new DataObject();
        foreach (string f in src.GetFormats(false))
        {
            try { object v = src.GetData(f, false); if (v != null) copy.SetData(f, false, v); }
            catch { }
        }
        return copy.GetFormats(false).Length > 0 ? copy : null;
    }

    // 다른 프로그램이 클립보드를 잡고 있으면(ExternalException) 짧게 몇 번 다시 시도한다.
    static void Retry(Action f, int tries = 5)
    {
        for (int i = 1; ; i++)
        {
            try { f(); return; }
            catch (ExternalException)
            {
                if (i >= tries) throw new Exception("다른 프로그램이 클립보드를 쓰고 있어서 붙여넣지 못했습니다. 잠시 뒤 다시 눌러 주세요.");
                Thread.Sleep(100);
            }
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    internal struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Sequential)]
    struct MOUSEINPUT { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr dwExtraInfo; }
    [StructLayout(LayoutKind.Explicit)]
    internal struct InputUnion { [FieldOffset(0)] MOUSEINPUT mi; [FieldOffset(0)] public KEYBDINPUT ki; } // mi는 공용체 크기를 맞추는 용도
    [StructLayout(LayoutKind.Sequential)]
    internal struct INPUT { public uint type; public InputUnion u; }
    internal const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2;
    internal const ushort VK_CONTROL = 0x11, VK_V = 0x56;
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);

    static INPUT Key(ushort vk, uint flags)
    {
        var x = new INPUT { type = INPUT_KEYBOARD };
        x.u.ki.wVk = vk;
        x.u.ki.dwFlags = flags;
        return x;
    }

    static void SendCtrlV()
    {
        INPUT[] inputs = { Key(VK_CONTROL, 0), Key(VK_V, 0), Key(VK_V, KEYEVENTF_KEYUP), Key(VK_CONTROL, KEYEVENTF_KEYUP) };
        uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(INPUT)));
        if (sent != inputs.Length) throw new Exception("Ctrl+V 입력이 막혔습니다(SendInput " + sent + "/" + inputs.Length + ", 오류 " + Marshal.GetLastWin32Error() + ").");
    }

    internal static string Str(Dictionary<string, object> d, string key)
    {
        object v;
        return d.TryGetValue(key, out v) && v != null ? v.ToString() : null;
    }

    static int Num(Dictionary<string, object> d, string key, int fallback)
    {
        object v;
        return d.TryGetValue(key, out v) ? Convert.ToInt32(v) : fallback;
    }

    static bool Bool(Dictionary<string, object> d, string key, bool fallback)
    {
        object v;
        return d.TryGetValue(key, out v) ? Convert.ToBoolean(v) : fallback;
    }

    // 한 개만 실행한다. 이미 실행 중이면 기존 창에 "YYDeck_Show"를 보내(숨겨져 있어도 받음) 보이게 하고 끝낸다.
    // 숨겨진 창은 Process.MainWindowHandle로 찾을 수 없어서 HWND_BROADCAST로 보낸다(보이지 않는 최상위 창도 받음).
    [STAThread]
    static void Main()
    {
        bool first;
        using (var mutex = new Mutex(true, @"Local\YYDeck_SingleInstance", out first))
        {
            if (!first)
            {
                if (ShowMessage != 0) PostMessage((IntPtr)0xFFFF, ShowMessage, IntPtr.Zero, IntPtr.Zero); // HWND_BROADCAST
                return;
            }
            Application.EnableVisualStyles();
            string path = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            Application.Run(new DeckForm(path));
        }
    }
}

// 색 토큰. design\design-spec.md의 A(그래파이트)와 B(페이퍼 키캡)(기본 테마)와 계절 테마 8벌.
class Theme
{
    public bool Dark;
    public Color Bg, Card, Surface, List, Menu, Input, InputLine, Border, BorderStrong, Edge, Frame,
        Text, Text2, Text3, Accent, OnAccent, Hover, HoverBorder, Press, OnBg, OnBorder, OnText,
        RowSel, Track, Thumb, Sun, Danger, Overdue, Icon, DinnerBg, DinnerBorder, DinnerText, TodoBg, TodoBorder, TodoText;
    public int EdgeWidth;

    public static Theme Cur;
    public static readonly Theme Graphite = new Theme
    {
        Dark = true, Bg = C(0x202020), Card = C(0x272727), Surface = C(0x2D2D2D), List = C(0x232323), Menu = C(0x2B2B2B),
        Input = C(0x1C1C1C), InputLine = C(0x5A5A5A), Border = C(0x383838), BorderStrong = C(0x4A4A4A), Edge = C(0x383838),
        Frame = C(0x3A3A3A), Text = C(0xF3F3F3), Text2 = C(0xA0A0A0), Text3 = C(0x5F5F5F), Accent = C(0x60CDFF),
        OnAccent = C(0x002A3D), Hover = C(0x363636), HoverBorder = C(0x454545), Press = C(0x262626), OnBg = C(0x173445),
        OnBorder = C(0x2A607D), OnText = C(0xBFEBFF), RowSel = C(0x30404A), Track = C(0x454545), Thumb = C(0x202020),
        Sun = C(0xFF9B8F), Danger = C(0xFF9B8F), Overdue = C(0xFF9B8F), Icon = C(0xC8C8C8),
        DinnerBg = C(0x2E2442), DinnerBorder = C(0x5B4A86), DinnerText = C(0xD9CCFF), EdgeWidth = 1,
        TodoBg = C(0x404040), TodoBorder = C(0x6A6A6A), TodoText = C(0xF3F3F3),
    };
    public static readonly Theme Paper = new Theme
    {
        Dark = false, Bg = C(0xF7F5F2), Card = C(0xFFFFFF), Surface = C(0xFFFFFF), List = C(0xFAF9F7), Menu = C(0xFFFFFF),
        Input = C(0xFFFFFF), InputLine = C(0x8A867F), Border = C(0xE3DFD9), BorderStrong = C(0xC9C4BC), Edge = C(0xCFCAC2),
        Frame = C(0xD6D2CC), Text = C(0x1F1D1A), Text2 = C(0x6B665F), Text3 = C(0xB3ADA4), Accent = C(0xC2410C),
        OnAccent = C(0xFFFFFF), Hover = C(0xF3EFE9), HoverBorder = C(0xD6D0C7), Press = C(0xECE7E0), OnBg = C(0xFBE9DF),
        OnBorder = C(0xEBB89C), OnText = C(0x9A3412), RowSel = C(0xFBE9DF), Track = C(0xE3DFD9), Thumb = C(0xFFFFFF),
        Sun = C(0xC2410C), Danger = C(0xB42318), Overdue = C(0x86198F), Icon = C(0x5A554E),
        DinnerBg = C(0xECEAFB), DinnerBorder = C(0xB9B2EC), DinnerText = C(0x4A3AA8), EdgeWidth = 2,
        TodoBg = C(0xDEDBD6), TodoBorder = C(0xB3ADA4), TodoText = C(0x1F1D1A),
    };
    // 계절 테마 8벌(design\seasons\seasons-spec.md 2절). 봄은 A 더스티 로즈.
    public static readonly Theme SpringLight = new Theme
    {
        Dark = false, EdgeWidth = 2, Bg = C(0xF7F4F1), Card = C(0xFFFFFF), Surface = C(0xFFFFFF), List = C(0xFBF9F7), Menu = C(0xFFFFFF),
        Input = C(0xFFFFFF), InputLine = C(0x908883), Border = C(0xE7E1DC), BorderStrong = C(0xCFC6C0), Edge = C(0xDCD4CE), Frame = C(0xDAD2CC),
        Text = C(0x26201E), Text2 = C(0x665C58), Text3 = C(0x8A7F7B), Accent = C(0xA04C64), OnAccent = C(0xFFFFFF), Hover = C(0xF3EEEA),
        HoverBorder = C(0xDCD2CC), Press = C(0xECE5E0), OnBg = C(0xF7DCE4), OnBorder = C(0xD398AA), OnText = C(0x853A50), RowSel = C(0xF5E8EC),
        Track = C(0xE7E1DC), Thumb = C(0xFFFFFF), Sun = C(0xB42318), Danger = C(0xB42318), Overdue = C(0xA16207), Icon = C(0x5A504C),
        DinnerBg = C(0xE1E6FA), DinnerBorder = C(0xA7AFDE), DinnerText = C(0x36428E), TodoBg = C(0xD8D6D4), TodoBorder = C(0xA6A3A0),
        TodoText = C(0x26201E),
    };
    public static readonly Theme SpringDark = new Theme
    {
        Dark = true, EdgeWidth = 1, Bg = C(0x201C1C), Card = C(0x282323), Surface = C(0x2F2929), List = C(0x231F1F), Menu = C(0x2C2626),
        Input = C(0x1B1818), InputLine = C(0x625856), Border = C(0x3B3434), BorderStrong = C(0x504746), Edge = C(0x3B3434), Frame = C(0x423A3A),
        Text = C(0xF4EFEE), Text2 = C(0xB5AAA8), Text3 = C(0x837876), Accent = C(0xE3A3B3), OnAccent = C(0x3A1520), Hover = C(0x383131),
        HoverBorder = C(0x4B4241), Press = C(0x241F1F), OnBg = C(0x42272F), OnBorder = C(0x85505F), OnText = C(0xF5D5DE), RowSel = C(0x43303A),
        Track = C(0x4B4241), Thumb = C(0x201C1C), Sun = C(0xFF8F7A), Danger = C(0xFF9B8F), Overdue = C(0xE8C05A), Icon = C(0xD2C8C6),
        DinnerBg = C(0x262A45), DinnerBorder = C(0x4E5890), DinnerText = C(0xD3D9FF), TodoBg = C(0x433D3D), TodoBorder = C(0x6E6564),
        TodoText = C(0xF4EFEE),
    };
    public static readonly Theme SummerLight = new Theme
    {
        Dark = false, EdgeWidth = 2, Bg = C(0xEDF5FA), Card = C(0xFFFFFF), Surface = C(0xFFFFFF), List = C(0xF6FAFC), Menu = C(0xFFFFFF),
        Input = C(0xFFFFFF), InputLine = C(0x7F949E), Border = C(0xD4E4EC), BorderStrong = C(0xB4CBD6), Edge = C(0xC2D7E1), Frame = C(0xC7DBE4),
        Text = C(0x10242E), Text2 = C(0x4A6370), Text3 = C(0x73888F), Accent = C(0x00766E), OnAccent = C(0xFFFFFF), Hover = C(0xE4EFF5),
        HoverBorder = C(0xC2D7E1), Press = C(0xDAE8EF), OnBg = C(0xDDF2EF), OnBorder = C(0x86CCC4), OnText = C(0x00574F), RowSel = C(0xDDF2EF),
        Track = C(0xD4E4EC), Thumb = C(0xFFFFFF), Sun = C(0xC0264B), Danger = C(0xB42318), Overdue = C(0xB45309), Icon = C(0x3E5661),
        DinnerBg = C(0xECE8FB), DinnerBorder = C(0xB7ACE6), DinnerText = C(0x47379C), TodoBg = C(0xD3D6D8), TodoBorder = C(0x9EA6AB),
        TodoText = C(0x10242E),
    };
    public static readonly Theme SummerDark = new Theme
    {
        Dark = true, EdgeWidth = 1, Bg = C(0x13212A), Card = C(0x182A35), Surface = C(0x1E323E), List = C(0x15252F), Menu = C(0x1C2F3A),
        Input = C(0x0F1B23), InputLine = C(0x4E6673), Border = C(0x284050), BorderStrong = C(0x3A5566), Edge = C(0x284050), Frame = C(0x2C4654),
        Text = C(0xEDF6FA), Text2 = C(0xA0B7C2), Text3 = C(0x6A8592), Accent = C(0x5FD4C9), OnAccent = C(0x003330), Hover = C(0x24404E),
        HoverBorder = C(0x335363), Press = C(0x16262F), OnBg = C(0x123D3B), OnBorder = C(0x2C7470), OnText = C(0xC2F2EC), RowSel = C(0x1E4545),
        Track = C(0x335363), Thumb = C(0x13212A), Sun = C(0xFF9B8F), Danger = C(0xFF9B8F), Overdue = C(0xF6B85E), Icon = C(0xC3D6DE),
        DinnerBg = C(0x2A2647), DinnerBorder = C(0x55508F), DinnerText = C(0xD8D3FF), TodoBg = C(0x38434A), TodoBorder = C(0x687278),
        TodoText = C(0xEDF6FA),
    };
    public static readonly Theme AutumnLight = new Theme
    {
        Dark = false, EdgeWidth = 2, Bg = C(0xE8DECD), Card = C(0xF6F0E5), Surface = C(0xFBF7F0), List = C(0xF1EADE), Menu = C(0xFBF7F0),
        Input = C(0xFDFAF4), InputLine = C(0x8C7B66), Border = C(0xD9CCB8), BorderStrong = C(0xBFAE95), Edge = C(0xC9B89F), Frame = C(0xCBBCA4),
        Text = C(0x2B2118), Text2 = C(0x5F4F3A), Text3 = C(0x8A7860), Accent = C(0xA63F0C), OnAccent = C(0xFFFFFF), Hover = C(0xF0E6D6),
        HoverBorder = C(0xCBBBA2), Press = C(0xE6DAC6), OnBg = C(0xF8DEC9), OnBorder = C(0xDFA47B), OnText = C(0x873308), RowSel = C(0xF6DCC6),
        Track = C(0xD9CCB8), Thumb = C(0xFBF7F0), Sun = C(0xA3195B), Danger = C(0xB42318), Overdue = C(0x6D3FA6), Icon = C(0x5A4A36),
        DinnerBg = C(0xE9E2F4), DinnerBorder = C(0xB6A6DA), DinnerText = C(0x4A3790), TodoBg = C(0xD5C7B0), TodoBorder = C(0xA9967B),
        TodoText = C(0x2B2118),
    };
    public static readonly Theme AutumnDark = new Theme
    {
        Dark = true, EdgeWidth = 1, Bg = C(0x211B16), Card = C(0x29221B), Surface = C(0x30281F), List = C(0x241E18), Menu = C(0x2C251E),
        Input = C(0x1B1612), InputLine = C(0x66594A), Border = C(0x3D3328), BorderStrong = C(0x52463A), Edge = C(0x3D3328), Frame = C(0x443A2E),
        Text = C(0xF5EEE5), Text2 = C(0xBCAE9C), Text3 = C(0x877968), Accent = C(0xF2955C), OnAccent = C(0x3A1603), Hover = C(0x3A3127),
        HoverBorder = C(0x4E4336), Press = C(0x241E18), OnBg = C(0x43260F), OnBorder = C(0x8A4F25), OnText = C(0xFFD8BD), RowSel = C(0x47301E),
        Track = C(0x4E4336), Thumb = C(0x211B16), Sun = C(0xFF9FBF), Danger = C(0xFF9B8F), Overdue = C(0xC7A6FF), Icon = C(0xD8CBBB),
        DinnerBg = C(0x2E2540), DinnerBorder = C(0x5D4D85), DinnerText = C(0xDDD0FF), TodoBg = C(0x463C31), TodoBorder = C(0x706354),
        TodoText = C(0xF5EEE5),
    };
    public static readonly Theme WinterLight = new Theme
    {
        Dark = false, EdgeWidth = 2, Bg = C(0xF5F8FB), Card = C(0xFFFFFF), Surface = C(0xFFFFFF), List = C(0xF8FAFC), Menu = C(0xFFFFFF),
        Input = C(0xFFFFFF), InputLine = C(0x7F8A96), Border = C(0xDDE4EB), BorderStrong = C(0xC2CCD6), Edge = C(0xCED7E0), Frame = C(0xCFD8E1),
        Text = C(0x141C26), Text2 = C(0x525D69), Text3 = C(0x7B8591), Accent = C(0x1E6B3C), OnAccent = C(0xFFFFFF), Hover = C(0xEEF3F7),
        HoverBorder = C(0xCED7E0), Press = C(0xE6ECF2), OnBg = C(0xE1F1E6), OnBorder = C(0x96C9A6), OnText = C(0x17532E), RowSel = C(0xE1F1E6),
        Track = C(0xDDE4EB), Thumb = C(0xFFFFFF), Sun = C(0xC41E3A), Danger = C(0xB42318), Overdue = C(0xA86A00), Icon = C(0x46505B),
        DinnerBg = C(0xECE8FA), DinnerBorder = C(0xB8AEE6), DinnerText = C(0x47389A), TodoBg = C(0xD6D6D4), TodoBorder = C(0xA3A3A0),
        TodoText = C(0x141C26),
    };
    public static readonly Theme WinterDark = new Theme
    {
        Dark = true, EdgeWidth = 1, Bg = C(0x111A2C), Card = C(0x172238), Surface = C(0x1D2A42), List = C(0x142036), Menu = C(0x1B273E),
        Input = C(0x0D1524), InputLine = C(0x4D5D78), Border = C(0x283754), BorderStrong = C(0x3A4A68), Edge = C(0x283754), Frame = C(0x2C3C5A),
        Text = C(0xEEF2F8), Text2 = C(0xA5B1C6), Text3 = C(0x6F7E99), Accent = C(0x6CCB8C), OnAccent = C(0x062A14), Hover = C(0x24324D),
        HoverBorder = C(0x36466A), Press = C(0x151F33), OnBg = C(0x163A2A), OnBorder = C(0x2F7550), OnText = C(0xC4F0D3), RowSel = C(0x1E3B33),
        Track = C(0x36466A), Thumb = C(0x111A2C), Sun = C(0xFF8F8F), Danger = C(0xFF9B8F), Overdue = C(0xF2C14E), Icon = C(0xC5CFDF),
        DinnerBg = C(0x2A2550), DinnerBorder = C(0x57509A), DinnerText = C(0xDAD4FF), TodoBg = C(0x33415A), TodoBorder = C(0x5D6B85),
        TodoText = C(0xEEF2F8),
    };

    // season: -1 기본(그래파이트·페이퍼), 0 봄, 1 여름, 2 가을, 3 겨울
    public static Theme For(int season, bool dark)
    {
        switch (season)
        {
            case 0: return dark ? SpringDark : SpringLight;
            case 1: return dark ? SummerDark : SummerLight;
            case 2: return dark ? AutumnDark : AutumnLight;
            case 3: return dark ? WinterDark : WinterLight;
            default: return dark ? Graphite : Paper;
        }
    }

    static Color C(int rgb) { return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255); }
}

// 계절 장식(design\seasons\seasons-spec.md 4절·9절·10절). GDI+ 도형만 쓰고 이미지 파일은 없다. 색은 테마 토큰이 아니라 여기 상수로 둔다.
// 좌표는 각 장식 상자의 왼쪽 위(0,0) 기준이다. 그리는 쪽에서 상자 위치로 옮긴 Graphics를 넘긴다.
static class Decor
{
    public const int None = 0, Spring = 1, Summer = 2, Autumn = 3, Xmas = 4, Ski = 5;
    public static int Kind; // 지금 그릴 장식(ApplyTheme이 정한다). None이면 아무것도 그리지 않는다
    public static bool Dark; // 어두움 색으로 그리면 true

    // 배경 흐린 소품(창 클라이언트 좌표, 크기, 회전°). 겨울은 아래 5개를 더해 15개.
    public static readonly float[,] Spots = {
        { 1, 60, 6, 20 }, { 347, 110, 6, 70 }, { 1, 240, 6, 140 }, { 347, 300, 6, 30 }, { 124, 143, 6, 100 },
        { 296, 350, 6, 160 }, { 206, 512, 7, 40 }, { 300, 540, 6, 110 }, { 1, 470, 6, 60 }, { 150, 14, 5, 0 } };
    public static readonly float[,] WinterSpots = { { 347, 200, 6, 0 }, { 1, 150, 5, 0 }, { 60, 351, 5, 0 }, { 240, 530, 5, 0 }, { 120, 563, 5, 0 } };

    static Color C(int light, int dark)
    {
        int rgb = Dark ? dark : light;
        return Color.FromArgb((rgb >> 16) & 255, (rgb >> 8) & 255, rgb & 255);
    }

    static void Ellipse(Graphics g, Color c, float cx, float cy, float rx, float ry)
    {
        using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - rx, cy - ry, 2 * rx, 2 * ry);
    }

    static void Turned(Graphics g, Color c, float cx, float cy, float rx, float ry, float deg)
    {
        GraphicsState s = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(deg);
        Ellipse(g, c, 0, 0, rx, ry);
        g.Restore(s);
    }

    static void Ring(Graphics g, Color c, float w, float cx, float cy, float r)
    {
        using (var p = new Pen(c, w)) g.DrawEllipse(p, cx - r, cy - r, 2 * r, 2 * r);
    }

    static void Poly(Graphics g, Color c, params float[] xy)
    {
        var pts = new PointF[xy.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(xy[2 * i], xy[2 * i + 1]);
        using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
    }

    static void Rect(Graphics g, Color c, float x, float y, float w, float h)
    {
        using (var b = new SolidBrush(c)) g.FillRectangle(b, x, y, w, h);
    }

    static void Line(Graphics g, Color c, float w, bool round, float x1, float y1, float x2, float y2)
    {
        using (var p = new Pen(c, w))
        {
            if (round) p.StartCap = p.EndCap = LineCap.Round;
            g.DrawLine(p, x1, y1, x2, y2);
        }
    }

    // 위쪽 반원(중심 cx,cy, 반지름 r)을 채운다. 스키어 몸·모자
    static void TopHalf(Graphics g, Color c, float cx, float cy, float r)
    {
        using (var b = new SolidBrush(c)) g.FillPie(b, cx - r, cy - r, 2 * r, 2 * r, 180, 180);
    }

    // SVG의 원호 "A r,r 0 0 sweep x2,y2"(작은 호)를 경로에 잇는다.
    static void Arc(GraphicsPath path, float x1, float y1, float x2, float y2, float r, bool sweep)
    {
        double hx = (x1 - x2) / 2.0, hy = (y1 - y2) / 2.0, d2 = hx * hx + hy * hy;
        double k = Math.Sqrt(Math.Max(0, r * r - d2) / d2) * (sweep ? 1 : -1);
        double cx = k * hy + (x1 + x2) / 2.0, cy = -k * hx + (y1 + y2) / 2.0;
        double a1 = Math.Atan2(y1 - cy, x1 - cx) * 180 / Math.PI, a2 = Math.Atan2(y2 - cy, x2 - cx) * 180 / Math.PI;
        double sw = a2 - a1;
        if (sweep && sw < 0) sw += 360;
        if (!sweep && sw > 0) sw -= 360;
        path.AddArc((float)(cx - r), (float)(cy - r), 2 * r, 2 * r, (float)a1, (float)sw);
    }

    // 반원을 위·아래로 번갈아 이은 물결(x0에서 시작, 반원 n개, 지름 d)
    static void Wave(Graphics g, Color c, float w, float x0, float y, float d, int n)
    {
        using (var path = new GraphicsPath())
        using (var p = new Pen(c, w))
        {
            for (int i = 0; i < n; i++) Arc(path, x0 + i * d, y, x0 + (i + 1) * d, y, d / 2, i % 2 == 0);
            g.DrawPath(p, path);
        }
    }

    // 눈꽃(10절): 6가지, 가지 끝은 둥근 끝. pairs = {뿌리 비율, 길이 비율, ...}, 곁가지는 가지와 43°.
    static void Snowflake(Graphics g, Color c, float cx, float cy, float R, float w, params float[] pairs)
    {
        using (var p = new Pen(c, w))
        {
            p.StartCap = p.EndCap = LineCap.Round;
            for (int k = 0; k < 6; k++)
            {
                double a = k * Math.PI / 3;
                float dx = (float)Math.Cos(a), dy = (float)Math.Sin(a);
                g.DrawLine(p, cx, cy, cx + (R - w / 2) * dx, cy + (R - w / 2) * dy);
                for (int i = 0; i + 1 < pairs.Length; i += 2)
                {
                    float rx = cx + pairs[i] * R * dx, ry = cy + pairs[i] * R * dy, len = pairs[i + 1] * R;
                    foreach (double side in new[] { -43.0, 43.0 })
                    {
                        double b = a + side * Math.PI / 180;
                        g.DrawLine(p, rx, ry, rx + len * (float)Math.Cos(b), ry + len * (float)Math.Sin(b));
                    }
                }
            }
        }
    }

    static readonly float[] Maple = { 7, 0.5f, 8.4f, 3.8f, 10.8f, 2.6f, 10.2f, 6.2f, 13.5f, 5.8f, 11.4f, 8.6f, 12.2f, 9.8f, 7.6f, 9.6f,
        7, 10.4f, 6.4f, 9.6f, 1.8f, 9.8f, 2.6f, 8.6f, 0.5f, 5.8f, 3.8f, 6.2f, 3.2f, 2.6f, 5.6f, 3.8f };

    // 단풍잎 다각형을 SVG의 translate(tx ty) rotate(deg 7 7) scale(s)로 놓는다.
    static void Leaf(Graphics g, Color c, float tx, float ty, float deg, float s)
    {
        var pts = new PointF[Maple.Length / 2];
        for (int i = 0; i < pts.Length; i++) pts[i] = new PointF(Maple[2 * i], Maple[2 * i + 1]);
        using (var m = new Matrix())
        using (var b = new SolidBrush(c))
        {
            m.Translate(tx, ty);
            m.RotateAt(deg, new PointF(7, 7));
            m.Scale(s, s);
            m.TransformPoints(pts);
            g.FillPolygon(b, pts);
        }
    }

    // 다섯 장 꽃(덱 벚꽃 송이): 꽃잎 원 5개(반지름 0.85r, 중심에서 r), 가운데 꽃술(0.45r)
    static void Blossom(Graphics g, float cx, float cy, float r)
    {
        Color petal = C(0xEC8DAD, 0xF2A0BA);
        for (int k = 0; k < 5; k++)
        {
            double a = (-90 + 72 * k) * Math.PI / 180;
            Ellipse(g, petal, cx + r * (float)Math.Cos(a), cy + r * (float)Math.Sin(a), 0.85f * r, 0.85f * r);
        }
        Ellipse(g, C(0xC2185B, 0xFFD36E), cx, cy, 0.45f * r, 0.45f * r);
    }

    // 제목줄 이름 옆 14×14 아이콘
    public static void Title(Graphics g)
    {
        switch (Kind)
        {
            case Spring:
            {
                Color bloom = C(0xEC8DAD, 0xF2A0BA), wood = C(0x8A5A44, 0x9A7058), dot = C(0xF8C6D6, 0xFFD3E1);
                Ellipse(g, bloom, 7, 5.6f, 4.8f, 3.4f);
                for (int i = 0; i < 9; i++)
                {
                    double a = i * 40 * Math.PI / 180;
                    float r = 2.1f * (1 + 0.12f * (float)Math.Sin(2.3 * i));
                    Ellipse(g, bloom, 7 + 4.6f * (float)Math.Cos(a), 5.6f + 3.2f * (float)Math.Sin(a), r, r);
                }
                Poly(g, wood, 6, 13.6f, 8.2f, 13.6f, 7.9f, 9.6f, 7.8f, 7.4f, 6.4f, 7.4f, 6.2f, 9.6f);
                Line(g, wood, 0.8f, true, 7, 8.4f, 4.8f, 5.4f);
                Line(g, wood, 0.8f, true, 7.4f, 8.2f, 9.4f, 5.6f);
                Ellipse(g, dot, 5.4f, 3.6f, 0.7f, 0.45f);
                Ellipse(g, dot, 9.2f, 4.4f, 0.7f, 0.45f);
                break;
            }
            case Summer:
            {
                Color sea = C(0x2F9BC2, 0x4FB8D9);
                Wave(g, sea, 1.6f, 0.5f, 9, 6.5f, 2);
                Wave(g, sea, 1.2f, 0.5f, 13, 6.5f, 2);
                Ring(g, sea, 1, 11, 3, 1.4f);
                break;
            }
            case Autumn:
                Line(g, C(0x5E4129, 0x9C7550), 1.2f, false, 7, 10, 7, 13.8f);
                Leaf(g, C(0xC2410C, 0xE2783A), 0, 0, 0, 1);
                break;
            case Xmas:
            {
                Color tree = C(0x2E7D4F, 0x3FA266);
                Poly(g, tree, 7, 2.5f, 2.5f, 8, 11.5f, 8);
                Poly(g, tree, 7, 5, 1, 12, 13, 12);
                Rect(g, C(0x7A5230, 0x8B6240), 6, 12, 2, 2);
                Poly(g, C(0xD4A017, 0xF2C14E), 7, 0, 7.6f, 1.6f, 9.2f, 1.7f, 8, 2.7f, 8.4f, 4.2f, 7, 3.4f, 5.6f, 4.2f, 6, 2.7f, 4.8f, 1.7f, 6.4f, 1.6f);
                break;
            }
            case Ski:
            {
                Color jacket = C(0xC41E3A, 0xE5484D), scarf = C(0x1E7A45, 0x5FD08A), eye = C(0x2B333D, 0x1A2236), band = C(0xD4A017, 0xFFFFFF);
                Line(g, C(0x2B333D, 0xC5CFDF), 1.1f, false, 1, 13.4f, 13, 13.4f);
                TopHalf(g, jacket, 7, 13, 4);
                Rect(g, scarf, 3.6f, 9.2f, 6.8f, 1.8f);
                Poly(g, scarf, 9.6f, 9.4f, 13.4f, 8.2f, 12.8f, 10, 10, 11);
                Ellipse(g, Color.FromArgb(0xF2, 0xC9, 0xA0), 7, 6.6f, 3.1f, 3.1f);
                Ellipse(g, eye, 5.9f, 7, 0.5f, 0.5f);
                Ellipse(g, eye, 8.1f, 7, 0.5f, 0.5f);
                TopHalf(g, jacket, 7, 5.8f, 3.1f);
                Rect(g, band, 3.8f, 5.1f, 6.4f, 1.2f);
                Ellipse(g, band, 7, 1.7f, 1.4f, 1.4f);
                break;
            }
        }
    }

    // 그림이 실제로 차지하는 크기. 여름 물결은 아래 반원이 14×14·30×30 상자 아래로 조금 내려온다(시안과 같음).
    public static SizeF TitleSize { get { return new SizeF(14, Kind == Summer ? 17 : 14); } }

    // 덱 첫 빈칸 장식(30×30, 겨울 12월은 52×30)
    public static SizeF DeckSize { get { return new SizeF(Kind == Xmas ? 52 : 30, Kind == Summer ? 32 : 30); } }

    public static void Deck(Graphics g)
    {
        switch (Kind)
        {
            case Spring:
            {
                Color wood = C(0x8A5A44, 0x9A7058);
                Line(g, wood, 2, false, 2, 28, 27, 6);
                Line(g, wood, 1.4f, false, 13, 18.5f, 9, 8);
                Line(g, wood, 1.4f, false, 19, 13, 24, 20);
                Blossom(g, 9, 7.5f, 3.6f);
                Blossom(g, 22.5f, 6.5f, 3.2f);
                Blossom(g, 23.5f, 21, 3.4f);
                break;
            }
            case Summer:
            {
                Color shell = C(0xF09A78, 0xF2A27E), mark = C(0xB8603F, 0xA85A3C), conch = C(0xE6BC72, 0xE8C98A);
                using (var b = new SolidBrush(shell)) g.FillPie(b, 0, 10, 18, 18, 200, 140);
                foreach (float deg in new float[] { 230, 255, 285, 310 })
                {
                    double a = deg * Math.PI / 180;
                    Line(g, mark, 0.8f, false, 9, 19, 9 + 8.1f * (float)Math.Cos(a), 19 + 8.1f * (float)Math.Sin(a));
                }
                Rect(g, shell, 7, 19, 4, 2);
                Turned(g, conch, 22, 15.5f, 5, 3.2f, -30);
                Poly(g, conch, 25.5f, 12, 29.5f, 9.5f, 27, 14.5f);
                Line(g, mark, 0.8f, false, 19.5f, 16.5f, 24, 14);
                Wave(g, C(0x2F9BC2, 0x4FB8D9), 1.4f, 1, 27, 7, 4);
                break;
            }
            case Autumn:
                Turned(g, C(0xD08A12, 0xE0A23C), 9, 25, 7, 3.2f, -18);
                Turned(g, C(0xC2410C, 0xE2783A), 21.5f, 25.5f, 6.5f, 3, 22);
                Ellipse(g, C(0x9A6A3A, 0xB8834F), 15, 17.5f, 5, 6);
                Ellipse(g, C(0x5E4129, 0x7A5636), 15, 12, 6, 3);
                Rect(g, C(0x5E4129, 0x9C7550), 14.3f, 6.8f, 1.4f, 3.4f);
                break;
            case Xmas:
            {
                Color snow = C(0xFFFFFF, 0xE9EFF7), coal = C(0x2B333D, 0x1A2236), hat = C(0x2B333D, 0x3A4766), red = C(0xC41E3A, 0xE5484D), gold = C(0xD4A017, 0xF2C14E);
                Ellipse(g, snow, 15, 22, 7, 7);
                if (!Dark) Ring(g, Color.FromArgb(0x9A, 0xA6, 0xB4), 1, 15, 22, 7);
                Ellipse(g, snow, 15, 11.5f, 5, 5);
                if (!Dark) Ring(g, Color.FromArgb(0x9A, 0xA6, 0xB4), 1, 15, 11.5f, 5);
                Rect(g, hat, 11.5f, 2, 7, 4);
                Rect(g, hat, 9.5f, 5.5f, 11, 1.6f);
                Ellipse(g, coal, 13.3f, 10.6f, 0.9f, 0.9f);
                Ellipse(g, coal, 16.7f, 10.6f, 0.9f, 0.9f);
                Poly(g, C(0xE8771E, 0xF08A3C), 15, 12, 19.5f, 12.9f, 15, 13.8f);
                Rect(g, red, 10.2f, 15.4f, 9.6f, 2.2f);
                Rect(g, red, 16.4f, 16.6f, 2.2f, 4.4f);
                Ellipse(g, coal, 15, 21, 0.9f, 0.9f);
                Ellipse(g, coal, 15, 24.5f, 0.9f, 0.9f);
                Rect(g, red, 34, 15, 18, 14);
                Rect(g, gold, 41.8f, 15, 2.4f, 14);
                Rect(g, gold, 34, 20.8f, 18, 2.4f);
                Poly(g, gold, 43, 15, 37.5f, 10.5f, 38, 15);
                Poly(g, gold, 43, 15, 48.5f, 10.5f, 48, 15);
                break;
            }
            case Ski:
            {
                Color ski = C(0x2B333D, 0xC5CFDF), pole = C(0x6B7480, 0xC5CFDF), jacket = C(0xC41E3A, 0xE5484D), scarf = C(0x1E7A45, 0x5FD08A),
                    pants = C(0x2B3550, 0x3A4766), eye = C(0x2B333D, 0x1A2236), band = C(0xD4A017, 0xFFFFFF);
                Line(g, ski, 1.8f, false, 3, 27.5f, 26, 27.5f);
                Line(g, ski, 1.8f, false, 26, 27.5f, 28.5f, 25.3f);
                Line(g, pole, 0.9f, false, 8.5f, 17, 5, 27.5f);
                Line(g, pole, 0.9f, false, 21.5f, 17, 24.5f, 27.5f);
                Rect(g, pants, 11.5f, 22, 3, 5);
                Rect(g, pants, 15.5f, 22, 3, 5);
                Ellipse(g, jacket, 15, 18.5f, 6, 6);
                Poly(g, scarf, 19, 12.8f, 26.5f, 10.6f, 25.4f, 13.4f, 19.6f, 15);
                Rect(g, scarf, 10.2f, 12.6f, 9.6f, 2.4f);
                Ellipse(g, Color.FromArgb(0xF2, 0xC9, 0xA0), 15, 9.4f, 4.3f, 4.3f);
                Ellipse(g, eye, 13.5f, 9.9f, 0.6f, 0.6f);
                Ellipse(g, eye, 16.5f, 9.9f, 0.6f, 0.6f);
                TopHalf(g, jacket, 15, 8.4f, 4.3f);
                Rect(g, band, 10.5f, 7.4f, 9, 1.6f);
                Ellipse(g, band, 15, 3.4f, 1.8f, 1.8f);
                break;
            }
        }
    }

    // 겨울 12월 전구 줄(폭 width × 6)
    public static void Lights(Graphics g, int width)
    {
        Color wire = C(0x9AA6B4, 0x5D6B85);
        Color[] bulbs = { C(0xC41E3A, 0xFF6B6B), C(0x1E7A45, 0x5FD08A), C(0xC99A0E, 0xF2C14E) };
        var pts = new List<PointF>();
        for (int i = 0; 3 + 22 * (i - 1) < width; i++) pts.Add(new PointF(3 + 22 * i, i % 2 == 0 ? 0.6f : 2.2f));
        using (var p = new Pen(wire, 0.8f)) g.DrawLines(p, pts.ToArray());
        for (int i = 0; 14 + 22 * i <= width - 10; i++)
        {
            float x = 14 + 22 * i;
            Line(g, wire, 0.8f, false, x, 1.4f, x, 2.4f);
            Ellipse(g, bulbs[i % 3], x, 3.9f, 1.75f, 1.75f);
        }
    }

    // 배경 흐린 소품 하나(크기 s 상자, 회전 deg)
    public static void Spot(Graphics g, float s, float deg)
    {
        float c = s / 2;
        switch (Kind)
        {
            case Spring: Turned(g, C(0xF2DCE3, 0x3A2A30), c, c, c, 0.3f * s, deg); break;
            case Autumn: Turned(g, C(0xDACDB7, 0x342A20), c, c, c, 0.25f * s, deg); break;
            case Summer:
                if (deg % 20 == 0) Ring(g, C(0xD3E5EE, 0x1F323E), 1, c, c, c - 0.6f);
                else Wave(g, C(0xD3E5EE, 0x1F323E), 1, 0, c, c, 2);
                break;
            case Xmas:
            case Ski: Snowflake(g, C(0xA7D3F2, 0x0D3B5C), c, c, c, 0.9f, 0.6f, 0.28f); break;
        }
    }

    // 목록 배경 그림(84×84). 목록 바탕(List)과 밝기 대비 1.2:1 이하의 색(4.4절 표)
    public static Bitmap ListPicture()
    {
        if (Kind == None) return null;
        var bmp = new Bitmap(84, 84, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            switch (Kind)
            {
                case Spring:
                {
                    Color bloom = C(0xFEE4E9, 0x411D25), dot = C(0xFEF0F3, 0x47222B), wood = C(0xEEE3DE, 0x3B2921);
                    Ellipse(g, bloom, 43, 31, 28, 20);
                    for (int i = 0; i < 13; i++)
                    {
                        double a = i * 2 * Math.PI / 13;
                        float r = 9.5f * (1 + 0.15f * (float)Math.Sin(2.3 * i));
                        Ellipse(g, bloom, 43 + 27 * (float)Math.Cos(a), 31 + 19 * (float)Math.Sin(a), r, r);
                    }
                    Poly(g, wood, 37, 84, 50, 84, 48.5f, 62, 47.5f, 48, 41, 48, 39.5f, 62);
                    Line(g, wood, 3.6f, true, 42.5f, 52, 28, 32);
                    Line(g, wood, 3.4f, true, 44, 50, 41, 22);
                    Line(g, wood, 3.4f, true, 46, 52, 60, 34);
                    Line(g, wood, 2.2f, true, 41.5f, 34, 47, 25);
                    Line(g, wood, 2, true, 31, 36, 24, 33);
                    Line(g, wood, 2, true, 57, 38, 66, 34);
                    float[,] dots = { { 24, 18, 20 }, { 58, 16, -30 }, { 68, 30, 40 }, { 22, 42, -20 }, { 52, 24, 60 }, { 34, 14, 0 } };
                    for (int i = 0; i < 6; i++) Turned(g, dot, dots[i, 0], dots[i, 1], 2.6f, 1.5f, dots[i, 2]);
                    float[,] fall = { { 8, 58, 30 }, { 14, 72, -20 }, { 74, 64, 50 }, { 80, 50, -10 }, { 6, 12, 70 } };
                    for (int i = 0; i < 5; i++) Turned(g, bloom, fall[i, 0], fall[i, 1], 2.8f, 1.6f, fall[i, 2]);
                    break;
                }
                case Summer:
                {
                    Color c = C(0xDCEEF4, 0x17303C);
                    g.TranslateTransform(0, -3); // 아래 물결(y 76 + 반지름 9 + 선 1.5)이 84 밖으로 잘리지 않게 전체를 3px 올린다
                    using (var b = new SolidBrush(c)) g.FillPie(b, 30, 20, 48, 48, 200, 140);
                    Rect(g, c, 48, 44, 12, 6);
                    foreach (float y in new float[] { 62, 76 })
                        using (var path = new GraphicsPath())
                        using (var p = new Pen(c, 3))
                        {
                            for (int i = 0; i < 4; i++) Arc(path, 2 + 18 * i, y, 20 + 18 * i, y, 9, i % 2 == 0);
                            Arc(path, 74, y, 82, y - 6, 9, true);
                            g.DrawPath(p, path);
                        }
                    Ring(g, c, 2.5f, 16, 24, 5);
                    Ring(g, c, 2, 26, 10, 3);
                    break;
                }
                case Autumn:
                {
                    Color c = C(0xEDDAC7, 0x352519);
                    Leaf(g, c, 34, 26, 15, 3.4f);
                    Leaf(g, c, 2, 6, -30, 2.2f);
                    Leaf(g, c, 4, 56, 40, 1.8f);
                    break;
                }
                case Xmas:
                {
                    Color c = C(0xE2EFEA, 0x172C3A);
                    Poly(g, c, 42, 8, 22, 36, 62, 36);
                    Poly(g, c, 42, 22, 14, 58, 70, 58);
                    Poly(g, c, 42, 38, 6, 78, 78, 78);
                    Rect(g, c, 36, 78, 12, 6);
                    Poly(g, c, 42, 0, 44, 5, 49, 5, 45, 8, 47, 13, 42, 10, 37, 13, 39, 8, 35, 5, 40, 5);
                    break;
                }
                case Ski:
                    Snowflake(g, C(0xCEECFB, 0x063045), 42, 42, 40, 4.12f, 0.28f, 0.29f, 0.6f, 0.28f);
                    break;
            }
        }
        return bmp;
    }
}

// 할 일 목록: 장식 그림(Picture)을 목록 클라이언트 좌표의 같은 자리(PictureAt)에 둔다.
// 행은 DrawItem이 바탕을 칠한 뒤 PaintPicture로 그 행에 걸친 부분만 그리고, 행이 없는 빈 곳은 WM_ERASEBKGND에서 그린다.
// 행은 버퍼에 그려 한 번에 옮기고, WM_ERASEBKGND는 행을 지우지 않는다(호버로 다시 그려도 글자가 깜빡이지 않게).
// 스크롤하면 ListBox가 화면을 밀어 옮기므로(부드러운 스크롤이면 여러 번, 그림도 같이 밀림)
// 스크롤할 수 있는 메시지 동안은 그리기를 끄고(WM_SETREDRAW) 끝나면 목록 전체를 바로 다시 그린다.
class TodoList : ListBox
{
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")] static extern bool RedrawWindow(IntPtr hWnd, IntPtr rect, IntPtr rgn, uint flags);
    [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr dst, int x, int y, int w, int h, IntPtr src, int sx, int sy, int rop);
    [DllImport("user32.dll")] static extern bool ValidateRect(IntPtr hWnd, IntPtr rect);

    public Bitmap Picture;
    public Point PictureAt { get; set; }
    // 할 일 끌기: DeckForm이 MouseDown에서 끌 수 있는 누름이면 Press(목록 좌표)를 정한다. 누른 채 DragSize 밖으로 움직이면 Dragging.
    // 끄는 동안 마우스 이동·타이머는 ListBox에 넘기지 않는다(선택 따라가기·자동 스크롤·그리기 끄기 없음, 모달 루프도 없음).
    // DragMove는 움직일 때마다(화면 좌표), DragEnd는 놓을 때(화면 좌표) 또는 캡처를 잃었을 때(null, Esc 취소 포함) 부른다.
    public Point? Press;
    public bool Dragging;
    public Action<Point> DragMove;
    public Action<Point?> DragEnd;
    public void CancelDrag() { if (Dragging) Capture = false; } // WM_CAPTURECHANGED에서 DragEnd(null)
    public string Hint, HintSub; // 일정 검색에서 결과가 없을 때 목록 자리 안내 글(12px text-2 / 11px text-3, 위 34에서 두 줄)
    int lastTop;
    bool asking, frozen;

    // 행이 없는 곳: 바탕 → 목록 그림 → 빈 검색 목록이면 안내 글(그림이 글 뒤에 보임)
    void PaintEmpty(Graphics g, Rectangle area)
    {
        using (var b = new SolidBrush(BackColor)) g.FillRectangle(b, area);
        PaintPicture(g, area);
        if (Hint == null || Items.Count > 0) return;
        var f = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
        TextRenderer.DrawText(g, Hint, Fonts.Ui, new Rectangle(8, 34, ClientSize.Width - 16, 18), Theme.Cur.Text2, f);
        TextRenderer.DrawText(g, HintSub, Fonts.Small, new Rectangle(8, 52, ClientSize.Width - 16, 18), Theme.Cur.Text3, f);
    }

    public void PaintPicture(Graphics g, Rectangle area)
    {
        if (Picture == null) return;
        Rectangle r = Rectangle.Intersect(area, new Rectangle(PictureAt, Picture.Size));
        if (r.IsEmpty) return;
        g.DrawImage(Picture, r, r.X - PictureAt.X, r.Y - PictureAt.Y, r.Width, r.Height, GraphicsUnit.Pixel);
    }

    // 행을 버퍼에 다 그린 뒤 그 행만 한 번에 복사한다(바탕만 칠해진 순간이 화면에 나오지 않게).
    // 버퍼는 클라이언트 전체 크기라 원점이 같다(TextRenderer는 Graphics 이동 변환을 무시하므로 행 크기 버퍼를 쓰면 글자가 어긋난다).
    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        Rectangle r = e.Bounds;
        if (r.Width <= 0 || r.Height <= 0 || ClientSize.Width <= 0 || ClientSize.Height <= 0) { base.OnDrawItem(e); return; }
        using (BufferedGraphics buf = BufferedGraphicsManager.Current.Allocate(e.Graphics, ClientRectangle))
        {
            base.OnDrawItem(new DrawItemEventArgs(buf.Graphics, e.Font, r, e.Index, e.State, e.ForeColor, e.BackColor));
            IntPtr src = buf.Graphics.GetHdc(), dst = e.Graphics.GetHdc();
            BitBlt(dst, r.X, r.Y, r.Width, r.Height, src, r.X, r.Y, 0x00CC0020); // SRCCOPY
            e.Graphics.ReleaseHdc(dst);
            buf.Graphics.ReleaseHdc(src);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (Press != null && (m.Msg == 0x200 || m.Msg == 0x113) && Capture) // 누른 채 WM_MOUSEMOVE, WM_TIMER(자동 스크롤)
        {
            if (m.Msg == 0x200)
            {
                var p = new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF));
                Size d = SystemInformation.DragSize;
                if (!Dragging && !new Rectangle(Press.Value.X - d.Width / 2, Press.Value.Y - d.Height / 2, d.Width, d.Height).Contains(p)) Dragging = true;
                if (Dragging) DragMove(PointToScreen(p));
            }
            if (Dragging) return;
        }
        if (m.Msg == 0x202 || m.Msg == 0x215) // WM_LBUTTONUP: 놓기, WM_CAPTURECHANGED: 취소. 그 뒤 ListBox가 평소대로 처리한다
        {
            bool was = Dragging;
            Point at = PointToScreen(new Point((short)((long)m.LParam & 0xFFFF), (short)(((long)m.LParam >> 16) & 0xFFFF)));
            Press = null;
            Dragging = false;
            if (was) DragEnd(m.Msg == 0x202 ? at : (Point?)null);
        }
        if (m.Msg == 0x14) // WM_ERASEBKGND: 행이 없는 아래 빈 곳만 칠한다(행은 DrawItem이 덮는다)
        {
            int rows = Math.Max(0, Items.Count - TopIndex) * ItemHeight;
            var empty = new Rectangle(0, rows, ClientSize.Width, ClientSize.Height - rows);
            if (empty.Height > 0)
                using (Graphics g = Graphics.FromHdc(m.WParam)) PaintEmpty(g, empty);
            m.Result = (IntPtr)1;
            return;
        }
        // 안내 글이 있는 빈 목록(검색): 목록 컨트롤이 빈 목록을 바탕색으로 다시 칠해 글을 덮으므로 직접 그리고 끝낸다
        if (m.Msg == 0xF && Items.Count == 0 && Hint != null)
        {
            using (Graphics g = CreateGraphics()) PaintEmpty(g, ClientRectangle);
            ValidateRect(Handle, IntPtr.Zero);
            return;
        }
        // 스크롤할 수 있는 메시지: WM_KEYDOWN, WM_LBUTTONDOWN·DBLCLK, 누른 채 끄는 WM_MOUSEMOVE, WM_TIMER(끌기 자동 스크롤),
        // WM_VSCROLL(막대 끌기 포함), WM_MOUSEWHEEL, LB_SETCURSEL, LB_SETTOPINDEX. 처리하는 동안 그리기를 끄고 끝나면 전체를 다시 그린다.
        if (Picture != null && !frozen && IsHandleCreated && (m.Msg == 0x100 || m.Msg == 0x201 || m.Msg == 0x203 || (m.Msg == 0x200 && Capture) ||
            m.Msg == 0x113 || m.Msg == 0x115 || m.Msg == 0x20A || m.Msg == 0x186 || m.Msg == 0x197))
        {
            frozen = true;
            SendMessage(Handle, 0x0B, IntPtr.Zero, IntPtr.Zero); // WM_SETREDRAW 끔
            try { base.WndProc(ref m); }
            finally
            {
                frozen = false;
                if (IsHandleCreated)
                {
                    SendMessage(Handle, 0x0B, (IntPtr)1, IntPtr.Zero);
                    RedrawWindow(Handle, IntPtr.Zero, IntPtr.Zero, 0x0001 | 0x0004 | 0x0400 | 0x0100); // RDW_INVALIDATE | ERASE | FRAME(스크롤 막대) | UPDATENOW
                    lastTop = TopIndex;
                }
            }
            return;
        }
        base.WndProc(ref m);
        // 그 밖에(그리기를 끄지 않은 WM_MOUSEMOVE 등) 맨 위 줄이 바뀌었으면 전체를 다시 그린다
        int msg = m.Msg;
        if (Picture == null || frozen || asking || !IsHandleCreated || !(msg == 0x100 || msg == 0x200 || msg == 0x201 || msg == 0x113 || msg == 0x115 || msg == 0x20A || msg == 0x186 || msg == 0x197)) return;
        asking = true;
        int top = TopIndex;
        asking = false;
        if (top != lastTop) { lastTop = top; Invalidate(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && Picture != null) { Picture.Dispose(); Picture = null; }
        base.Dispose(disposing);
    }
}

static class Fonts
{
    public static readonly Font Ui = new Font("Malgun Gothic", 9f); // 12px. 단축키 버튼 라벨도 이 크기
    public static readonly Font Title = new Font("Malgun Gothic", 9.75f, FontStyle.Bold);
    public static readonly Font Alert = new Font("Malgun Gothic", 12f, FontStyle.Bold); // 16px. 회의 알림 창의 "14:00 주간 회의"
    public static readonly Font Small = new Font("Malgun Gothic", 8.25f); // 11px. 긴 한 단어 라벨은 이 크기로 줄여 본다
    public static readonly Font Badge = new Font("Malgun Gothic", 7.5f); // 할 일 목록의 점심·저녁 배지(10px)
    public static readonly Font Num = new Font("Segoe UI", 9f);
    public static readonly Font NumBold = new Font("Segoe UI", 9f, FontStyle.Bold);
    public static readonly Font UiStrike = new Font("Malgun Gothic", 9f, FontStyle.Strikeout);
    public static readonly Font UiBold = new Font("Malgun Gothic", 9f, FontStyle.Bold); // 검색 결과의 일치 글자
    public static readonly Font UiBoldStrike = new Font("Malgun Gothic", 9f, FontStyle.Bold | FontStyle.Strikeout);
    public static readonly Font SmallNum = new Font("Segoe UI", 8.25f); // 11px. 검색 결과 날짜 배지의 "10/06"
    public static readonly Font Bang = new Font("Segoe UI", 10f, FontStyle.Bold, GraphicsUnit.Pixel); // 없는 파일 표시 "!"

    // 아이콘 글리프 글꼴(px). Segoe Fluent Icons(Win11)가 없으면 대체 글꼴로 바뀌므로 Segoe MDL2 Assets(Win10)로 다시 만든다.
    static readonly Dictionary<float, Font> icons = new Dictionary<float, Font>();
    public static Font Icons(float px)
    {
        Font f;
        if (icons.TryGetValue(px, out f)) return f;
        f = new Font("Segoe Fluent Icons", px, GraphicsUnit.Pixel);
        if (f.Name != "Segoe Fluent Icons") { f.Dispose(); f = new Font("Segoe MDL2 Assets", px, GraphicsUnit.Pixel); }
        return icons[px] = f;
    }
}

// Segoe Fluent Icons / Segoe MDL2 Assets 글리프 코드(design\deck\deck-spec.md A안)
static class Glyphs
{
    public const string Repeat = ""; // RepeatAll: 입력줄 [↻], 반복 항목 표시
    public const string Globe = "", Keyboard = "", Message = "", Copy = "", ViewAll = "",
        Back = "", Add = "", Document = "", Folder = "", Calendar = "", Check = "";
    public const string Up = "", Down = "", Cancel = ""; // 편집 창 단계 줄의 [↑] [↓] [✕]
    public const string Paste = ""; // 입력줄의 [회의 일정 붙여넣기]
    public const string Search = ""; // 검색칸 돋보기
    public const string Help = ""; // 편집 창 "인수 (선택)" 옆 [?]
}

// 할 일 한 개. 필드 이름이 schedule.json의 키 이름이 된다({"text":"...","done":false}).
// repeat은 목록에 보일 때만 만드는 반복 항목의 원래 반복(저장하지 않음). 일반 항목은 null.
class Todo
{
    public string text;
    public bool done;
    [ScriptIgnore] public Repeat repeat;
}

// 일정 검색 결과 한 줄: 항목(반복이면 그 반복의 Todo), 날짜(반복은 다음 날짜, 끝났으면 마지막 날짜), 지난 일정인지, 지난 쪽 첫 줄(위에 구분선)인지
class Hit
{
    public Todo todo;
    public DateTime day;
    public bool past, split;
}

// 반복 일정. start부터 rule대로(DeckForm.Rules), until(선택)까지 포함. skip은 지운·미룬 날짜, done은 완료한 날짜(yyyy-MM-dd).
class Repeat
{
    public string id, text, start, rule, until;
    public List<string> skip = new List<string>(), done = new List<string>();
}

static class Draw
{
    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        if (rad <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void Fill(Graphics g, RectangleF r, float rad, Color c)
    {
        using (var p = Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p);
    }

    // 테두리 1px + 아래 테두리(edgeWidth px, edge 색). 키캡 모양에 쓴다.
    public static void Box(Graphics g, Rectangle r, int rad, Color fill, Color border, Color edge, int edgeWidth)
    {
        Fill(g, r, rad, edge);
        Fill(g, new Rectangle(r.X, r.Y, r.Width, r.Height - edgeWidth), rad, border);
        Fill(g, new Rectangle(r.X + 1, r.Y + 1, r.Width - 2, r.Height - 1 - edgeWidth), rad - 1, fill);
    }

    public static void Stroke(Graphics g, Rectangle r, int rad, Color c, bool dashed)
    {
        using (var p = Round(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), rad))
        using (var pen = new Pen(c))
        {
            if (dashed) pen.DashPattern = new float[] { 4, 3 };
            g.DrawPath(pen, p);
        }
    }

    public static Graphics Begin(PaintEventArgs e, Control c)
    {
        Graphics g = e.Graphics;
        g.Clear(c.Parent != null ? c.Parent.BackColor : Theme.Cur.Bg);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        return g;
    }

    public static Color Mix(Color a, Color b, float t)
    {
        return Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }
}

// 직접 그리는 컨트롤의 공통 설정. 클릭해도 포커스를 가져가지 않는다(Selectable=false).
class DrawnControl : Control
{
    protected bool hover, pressed;

    public DrawnControl()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        SetStyle(ControlStyles.Selectable | ControlStyles.StandardDoubleClick, false);
        TabStop = false;
    }

    protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { pressed = true; Invalidate(); } base.OnMouseDown(e); }
    protected override void OnMouseUp(MouseEventArgs e) { pressed = false; Invalidate(); base.OnMouseUp(e); }
}

// 단축키 버튼(Key), 토글(ShowDot), 제목줄 [고정] 자물쇠(Lock), 제목줄 [×](CloseBox), 제목줄 [–](MinimizeBox), [추가](Primary), 아이콘 버튼(Glyph),
// 분할 버튼(SplitWidth: 오른쪽 ▾ 칸), 입력줄 [할일] 순환 토글(Meal: 켜짐이면 점심 배지 색, Dinner면 저녁 배지 색, Neutral이면 할일 회색), 일반 작은 버튼.
class DeckButton : DrawnControl
{
    public bool Key, Back, Folder, Primary, ShowDot, Lock, Plus, CloseBox, MinimizeBox, Meal, Dinner, Neutral;
    public DeckIcon Icon; // 단축키 버튼 아이콘(Render가 DeckIcons.For로 넣는다)
    public int SplitWidth; // 0보다 크면 오른쪽 이 너비만큼이 ▾ 칸
    // 단축키 버튼(80×64): 아이콘 24px(top 5), 라벨 12px 줄 간격 15로 최대 두 줄(top 31~61)
    const int IconSize = 24, IconTop = 5, LabelTop = 31, LineHeight = 15, MaxLines = 2;
    const TextFormatFlags LineFlags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
    const TextFormatFlags Center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    bool isChecked;
    string glyph;
    public bool Checked { get { return isChecked; } set { isChecked = value; Invalidate(); } }
    public string Glyph { get { return glyph; } set { glyph = value; Invalidate(); } } // 작은 버튼 가운데 아이콘(Glyphs)
    protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme t = Theme.Cur;
        Graphics g = Draw.Begin(e, this);
        Rectangle r = ClientRectangle;
        int rad = Key ? 6 : 4, edgeWidth = 1, dy = 0;
        Color fore = t.Text, face = t.Surface; // face: 버튼 바탕(자물쇠 열쇠 구멍 색)
        if (CloseBox) // 제목줄 [×]: 평소엔 바탕 없음, 호버·눌림 때 danger 바탕
        {
            if (hover || pressed) Draw.Fill(g, r, rad, pressed ? Draw.Mix(t.Danger, Color.Black, 0.15f) : t.Danger);
            float px = Width / 2f, py = Height / 2f;
            using (var p = new Pen(hover || pressed ? t.Bg : t.Text2, 1.5f))
            {
                g.DrawLine(p, px - 4.5f, py - 4.5f, px + 4.5f, py + 4.5f);
                g.DrawLine(p, px + 4.5f, py - 4.5f, px - 4.5f, py + 4.5f);
            }
            return;
        }
        if (MinimizeBox) // 제목줄 [–](트레이로 최소화): 평소엔 바탕 없음, 호버·눌림 때 hover·press 바탕
        {
            if (hover || pressed) Draw.Fill(g, r, rad, pressed ? t.Press : t.Hover);
            float px = Width / 2f, py = Height / 2f;
            using (var p = new Pen(hover || pressed ? t.Text : t.Text2, 1.5f)) g.DrawLine(p, px - 4.5f, py, px + 4.5f, py);
            return;
        }
        if (Back || Plus)
        {
            if (hover || pressed) Draw.Fill(g, r, rad, pressed ? t.Press : t.Hover);
            Draw.Stroke(g, r, rad, t.BorderStrong, true);
            fore = t.Text2;
            if (Plus) // [+] 칸: 뒤로 버튼처럼 점선 테두리에 가운데 + 글리프
            {
                TextRenderer.DrawText(g, Glyphs.Add, Fonts.Icons(20), r, hover ? t.Text : t.Text2, Center);
                return;
            }
        }
        else
        {
            Color fill = t.Surface, border = t.Border, edge = t.Edge;
            if (Key) edgeWidth = t.EdgeWidth;
            if (Primary && Enabled) // 꺼진 강조 버튼(붙여넣기 창 [저장])은 일반 버튼 바탕에 text-3 글자
            {
                // 호버: 다크는 흰색 쪽, 라이트는 검정 쪽으로 섞는다(라이트에서 흰색 쪽이면 on-accent 대비가 4.5:1 아래로 내려감)
                fill = border = edge = pressed ? Draw.Mix(t.Accent, Color.Black, 0.15f)
                    : hover ? Draw.Mix(t.Accent, t.Dark ? Color.White : Color.Black, t.Dark ? 0.15f : 0.08f) : t.Accent;
                fore = t.OnAccent;
            }
            else if (pressed)
            {
                fill = t.Press;
                fore = t.Text2;
                if (Key && edgeWidth > 1) { edgeWidth = 1; dy = 1; }
            }
            else if (!Enabled) { } // 꺼짐(검색 중 입력줄 버튼): 켜짐·호버 색 없이 surface 바탕, 글자는 아래에서 text-3
            else if (Meal && isChecked && Neutral)
            {
                fill = t.TodoBg; border = edge = t.TodoBorder; fore = t.TodoText;
            }
            else if (Meal && isChecked && Dinner)
            {
                fill = t.DinnerBg; border = edge = t.DinnerBorder; fore = t.DinnerText;
            }
            else if ((ShowDot || Lock || Meal || glyph != null) && isChecked)
            {
                fill = t.OnBg; border = edge = t.OnBorder; fore = t.OnText;
            }
            else if (hover)
            {
                fill = t.Hover;
                if (edge == border) edge = t.HoverBorder;
                border = t.HoverBorder;
            }
            Draw.Box(g, r, rad, fill, border, edge, edgeWidth);
            face = fill;
        }
        if (!Enabled) fore = t.Text3;

        if (Key)
        {
            // 아이콘: Windows 아이콘(24px로 줄여 둔 것) 또는 글리프. 글리프 색은 icon 토큰, 눌림·뒤로는 text-2, 없는 파일은 text-3.
            DeckIcon ic = Back ? new DeckIcon { Glyph = Glyphs.Back } : Icon ?? new DeckIcon { Glyph = Glyphs.Document };
            var ir = new Rectangle((Width - IconSize) / 2, IconTop + dy, IconSize, IconSize);
            if (ic.Image != null) g.DrawImage(ic.Image, ir);
            else TextRenderer.DrawText(g, ic.Glyph, Fonts.Icons(22), ir, Back || pressed ? t.Text2 : ic.Missing ? t.Text3 : t.Icon, Center);
            if (ic.Missing)
            {
                if (!pressed) fore = t.Text2;
                var dot = new Rectangle(Width - 6 - 14, 6 + dy, 14, 14);
                using (var b = new SolidBrush(t.Danger)) g.FillEllipse(b, dot);
                TextRenderer.DrawText(g, "!", Fonts.Bang, dot, t.Bg, Center);
            }

            // 라벨: 띄어쓰기 없는 한 단어가 한 줄에 안 들어가면 11px로 줄여 보고, 그래도 넘치면 …(WrapLabel)
            Func<Font, Func<string, int>> measure = f => s => TextRenderer.MeasureText(g, s, f, Size.Empty, LineFlags).Width;
            Font font = LongWord(Text, Width - 8, measure(Fonts.Ui)) ? Fonts.Small : Fonts.Ui;
            List<string> lines = WrapLabel(Text, Width - 8, measure(font));
            int ly = LabelTop + dy;
            foreach (string line in lines)
            {
                TextRenderer.DrawText(g, line, font, new Rectangle(4, ly, Width - 8, LineHeight), fore,
                    LineFlags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoClipping);
                ly += LineHeight;
            }
            if (Folder)
            {
                int x = Width - 7, y = Height - 6;
                using (var b = new SolidBrush(t.Accent))
                    g.FillPolygon(b, new PointF[] { new PointF(x - 5, y - 8), new PointF(x, y - 4), new PointF(x - 5, y) });
            }
            return;
        }

        if (Lock) // 켜짐 = 고리가 몸통에 닿은 잠긴 자물쇠(accent), 꺼짐 = 오른쪽 고리가 들린 열린 자물쇠(text-2)
        {
            Color c = isChecked ? t.Accent : t.Text2;
            float lx = Width / 2f, top = Height / 2f - 1; // top: 몸통 윗변
            float lift = isChecked ? 0 : 3;
            using (var p = new Pen(c, 1.6f))
            using (var path = new GraphicsPath())
            {
                path.AddLine(lx - 3.5f, top, lx - 3.5f, top - 3 - lift);
                path.AddArc(lx - 3.5f, top - 6.5f - lift, 7, 7, 180, 180);
                path.AddLine(lx + 3.5f, top - 3 - lift, lx + 3.5f, isChecked ? top : top - 3 - lift + 1.5f);
                g.DrawPath(p, path);
            }
            Draw.Fill(g, new RectangleF(lx - 5.5f, top, 11, 8.5f), 1.5f, c);
            using (var b = new SolidBrush(face)) g.FillEllipse(b, lx - 1.25f, top + 2.5f, 2.5f, 2.5f);
            return;
        }

        if (glyph != null) // 아이콘 버튼([달력], [추가] +, [저장] ✓): 켜짐·강조는 그 글자색, 아니면 text-2(호버 때 text)
        {
            TextRenderer.DrawText(g, glyph, Fonts.Icons(16), r, Primary || isChecked || !Enabled ? fore : hover ? t.Text : t.Text2, Center);
            return;
        }

        // 작은 버튼: [점] 글자를 가운데 정렬. 분할 버튼은 오른쪽 SplitWidth 칸에 구분선과 ▾
        var tf = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
        int area = Width - SplitWidth;
        int tw = TextRenderer.MeasureText(g, Text, Fonts.Ui, Size.Empty, tf).Width;
        int total = tw + (ShowDot ? 12 : 0);
        int cx = (area - total) / 2, cy = Height / 2;
        if (ShowDot)
        {
            if (isChecked) using (var b = new SolidBrush(t.Accent)) g.FillEllipse(b, cx, cy - 3, 6, 6);
            else using (var p = new Pen(t.Text3)) g.DrawEllipse(p, cx + 0.5f, cy - 2.5f, 5, 5);
            cx += 12;
        }
        TextRenderer.DrawText(g, Text, Fonts.Ui, new Rectangle(cx, 0, tw + 1, Height), fore, tf);
        if (SplitWidth > 0)
        {
            using (var p = new Pen(hover ? t.HoverBorder : t.Border)) g.DrawLine(p, area + 0.5f, 6, area + 0.5f, Height - 7);
            float x = area + SplitWidth / 2f;
            using (var b = new SolidBrush(t.Text2))
                g.FillPolygon(b, new PointF[] { new PointF(x - 3.5f, cy - 2), new PointF(x + 3.5f, cy - 2), new PointF(x, cy + 2) });
        }
    }

    // 띄어쓰기·\n으로 나눈 단어 가운데 한 줄(width)에 들어가지 않는 것이 있으면 true
    internal static bool LongWord(string text, int width, Func<string, int> measure)
    {
        foreach (string word in (text ?? "").Split(new[] { ' ', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries))
            if (measure(word) > width) return true;
        return false;
    }

    // 라벨을 줄 목록으로 나눈다. 사용자가 넣은 \n은 그대로 따르고, 그 안에서는 띄어쓰기 기준으로 줄을 바꾼다.
    // 한 단어가 한 줄(width)에 들어가지 않으면 그 단어 끝을 …로 줄이고, 두 줄을 넘으면 마지막 줄 끝을 …로 줄인다.
    internal static List<string> WrapLabel(string text, int width, Func<string, int> measure)
    {
        var lines = new List<string>();
        foreach (string para in (text ?? "").Replace("\r", "").Split('\n'))
        {
            string line = "";
            foreach (string word in para.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string joined = line == "" ? word : line + " " + word;
                if (measure(joined) <= width) { line = joined; continue; }
                if (line != "") lines.Add(line);
                line = Ellipsis(word, width, measure, false);
            }
            lines.Add(line);
        }
        if (lines.Count > MaxLines)
        {
            string last = lines[MaxLines - 1];
            lines.RemoveRange(MaxLines - 1, lines.Count - MaxLines + 1);
            lines.Add(Ellipsis(last, width, measure, true));
        }
        return lines;
    }

    // s가 width에 들어가지 않으면(force면 늘) 들어가는 만큼 남기고 끝에 …를 붙인다. 글자(서로게이트 쌍 포함) 단위로 줄인다.
    static string Ellipsis(string s, int width, Func<string, int> measure, bool force)
    {
        if (!force && measure(s) <= width) return s;
        if (s.EndsWith("…") && measure(s) <= width) return s;
        var si = new StringInfo(s.TrimEnd('…'));
        int n = si.LengthInTextElements;
        while (n > 0 && measure(si.SubstringByTextElements(0, n).TrimEnd() + "…") > width) n--;
        return (n > 0 ? si.SubstringByTextElements(0, n).TrimEnd() : "") + "…";
    }
}

// 닭 아이콘(🐔 느낌, 왼쪽을 봄). 이모지 글꼴은 GDI+에서 흑백이라 도형으로 그린다. 16 단위 격자에 그리고 크기에 맞춰 늘린다.
// 둥근 하얀 몸통(회색 테두리: 다크 작업 표시줄에서도 보이게), 빨간 볏 세 덩이, 주황 부리, 빨간 턱볏, 검은 눈, 회색 날개 선. 테마와 무관한 고정 색.
static class ChickenIcon
{
    static readonly Color Red = Color.FromArgb(0xE5, 0x38, 0x3B), Beak = Color.FromArgb(0xFF, 0x9F, 0x1C),
        Outline = Color.FromArgb(0x8A, 0x8A, 0x8A), Wing = Color.FromArgb(0xA8, 0xA8, 0xA8), Eye = Color.FromArgb(0x22, 0x22, 0x22);

    internal static Bitmap Render(int size)
    {
        var b = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        float k = size / 16f, line = (size <= 16 ? 1f : size <= 32 ? 1.5f : 2f) / k; // 테두리: 16→1px, 32→1.5px, 48→2px
        using (Graphics g = Graphics.FromImage(b))
        using (var red = new SolidBrush(Red))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias; // PixelOffsetMode는 기본(None): 정수 좌표가 픽셀 경계라 16px에서 눈·부리가 번지지 않는다
            g.ScaleTransform(k, k);
            g.FillEllipse(red, 4.0f, 2.5f, 2.8f, 2.8f); // 볏: 세 덩이
            g.FillEllipse(red, 5.6f, 1.4f, 3.2f, 3.2f);
            g.FillEllipse(red, 7.6f, 2.2f, 2.8f, 2.8f);
            var body = new RectangleF(2.5f, 4.5f, 12f, 10f); // 테두리 선이 16px에서 픽셀 가운데(.5)에 오게
            g.FillEllipse(Brushes.White, body);
            using (var p = new Pen(Outline, line)) g.DrawEllipse(p, body);
            using (var p = new Pen(Wing, line) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(p, 8.5f, 8f, 4f, 3.5f, 10, 160); // 날개: 아래로 둥근 짧은 선
            using (var br = new SolidBrush(Beak)) g.FillPolygon(br, new[] { new PointF(3.5f, 6.5f), new PointF(0.5f, 7.75f), new PointF(3.5f, 9f) });
            g.FillEllipse(red, 3f, 9f, 2f, 2.5f); // 턱볏
            using (var br = new SolidBrush(Eye)) g.FillEllipse(br, 5f, 6f, 2f, 2f);
        }
        return b;
    }

    [StructLayout(LayoutKind.Sequential)] struct BITMAPINFOHEADER { public int biSize, biWidth, biHeight; public short biPlanes, biBitCount; public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant; }
    [StructLayout(LayoutKind.Sequential)] struct ICONINFO { public bool fIcon; public int xHotspot, yHotspot; public IntPtr hbmMask, hbmColor; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr CreateBitmap(int w, int h, uint planes, uint bpp, byte[] bits);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr CreateIconIndirect(ref ICONINFO info);

    // HICON을 만든다. 부른 쪽이 DestroyIcon으로 해제한다.
    // Bitmap.GetHicon은 반투명 가장자리가 어둡게 번져서(미리 곱한 알파를 한 번 더 곱함), 32bpp DIB에 알파를 그대로 넣어 CreateIconIndirect로 만든다.
    internal static IntPtr Create(int size)
    {
        var buf = new byte[size * size * 4];
        using (Bitmap b = Render(size))
        {
            System.Drawing.Imaging.BitmapData d = b.LockBits(new Rectangle(0, 0, size, size), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            Marshal.Copy(d.Scan0, buf, 0, buf.Length); // BGRA, 줄 간격 = size×4
            b.UnlockBits(d);
        }
        var bmi = new BITMAPINFOHEADER { biSize = 40, biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 }; // 위에서 아래로
        IntPtr bits, color = CreateDIBSection(IntPtr.Zero, ref bmi, 0, out bits, IntPtr.Zero, 0);
        Marshal.Copy(buf, 0, bits, buf.Length);
        IntPtr mask = CreateBitmap(size, size, 1, 1, new byte[(size + 15) / 16 * 2 * size]); // 빈 마스크(알파로 그림)
        var info = new ICONINFO { fIcon = true, hbmMask = mask, hbmColor = color };
        IntPtr icon = CreateIconIndirect(ref info);
        DeleteObject(mask);
        DeleteObject(color);
        return icon;
    }
}

// 단축키 버튼 아이콘. Image가 있으면 Windows 아이콘, 없으면 Glyph. Missing은 대상 파일·폴더가 없음("!" 표시, 라벨 text-2).
class DeckIcon
{
    public Bitmap Image;
    public string Glyph;
    public bool Missing;
}

// deck-spec A안의 아이콘. 프로그램·파일·폴더는 SHGetFileInfo로 받은 Windows 아이콘을 대상별로 캐시하고, 나머지는 글리프.
// 캐시는 설정을 불러올 때(시작)와 버튼을 바꿔 저장할 때(Commit) 비운다. 비운 뒤에는 늘 바로 Render가 새 아이콘을 넣고, 옛 아이콘은 그 뒤에 해제한다.
static class DeckIcons
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct SHFILEINFO
    {
        public IntPtr hIcon;
        public int iIcon;
        public uint dwAttributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szDisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string szTypeName;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SHGetFileInfo(string path, uint attributes, ref SHFILEINFO info, uint size, uint flags);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr hIcon);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint SearchPath(string path, string file, string ext, int size, StringBuilder buffer, IntPtr filePart);
    const uint SHGFI_ICON = 0x100, SHGFI_LARGEICON = 0, SHGFI_USEFILEATTRIBUTES = 0x10, FILE_ATTRIBUTE_NORMAL = 0x80;
    const int Px = 24;

    static readonly Dictionary<string, DeckIcon> cache = new Dictionary<string, DeckIcon>();

    static readonly List<Bitmap> retired = new List<Bitmap>(); // Clear로 캐시에서 뺐지만 아직 옛 버튼이 들고 있을 수 있는 아이콘

    // 캐시를 비운다. 옛 버튼이 다시 그려져도 해제된 그림을 쓰지 않게 바로 해제하지 않고 retired에 모아 두었다가,
    // Render가 옛 버튼을 모두 새 버튼으로 바꾼 뒤 DisposeRetired로 해제한다.
    public static void Clear()
    {
        foreach (DeckIcon ic in cache.Values) if (ic.Image != null) retired.Add(ic.Image);
        cache.Clear();
    }

    public static void DisposeRetired()
    {
        foreach (Bitmap b in retired) b.Dispose();
        retired.Clear();
    }

    // 종류는 EditForm.Detect와 같게 나누되, 파일 시스템은 보지 않는다(Detect의 Directory.Exists는 네트워크 경로에서 멈출 수 있다).
    public static DeckIcon For(Dictionary<string, object> def)
    {
        if (def.ContainsKey("buttons")) return new DeckIcon { Glyph = Glyphs.ViewAll };
        object raw;
        object[] acts = def.TryGetValue("actions", out raw) ? raw as object[] : null;
        var a = acts != null && acts.Length == 1 ? acts[0] as Dictionary<string, object> : null;
        string type = a == null ? null : DeckForm.Str(a, "type");
        if (type == "keys") return new DeckIcon { Glyph = Glyphs.Keyboard };
        if (type == "text") return new DeckIcon { Glyph = Glyphs.Message };
        if (type != "open") return new DeckIcon { Glyph = Glyphs.Copy }; // 여러 동작
        string target = DeckForm.Str(a, "target") ?? "";
        if (Regex.IsMatch(target, @"^https?://", RegexOptions.IgnoreCase)) return new DeckIcon { Glyph = Glyphs.Globe };
        DeckIcon icon;
        if (!cache.TryGetValue(target, out icon)) cache[target] = icon = Load(target);
        return icon;
    }

    static DeckIcon Load(string target)
    {
        string how, path = Resolve(target, out how);
        var icon = new DeckIcon();
        if (how == Unc) // 네트워크 경로는 SHGetFileInfo가 몇 초씩 멈출 수 있어 추출하지 않는다
        {
            icon.Glyph = Regex.IsMatch(path, @"\.[^.\\/]+$") ? Glyphs.Document : Glyphs.Folder;
            return icon;
        }
        icon.Missing = path == null || !(File.Exists(path) || Directory.Exists(path));
        string name = path ?? Clean(target);
        // 없는 파일은 확장자만으로 아이콘을 받는다(파일이 없어도 .xlsx면 엑셀 아이콘). 확장자도 없으면 빈 문서 글리프.
        if (!icon.Missing || Regex.IsMatch(name, @"\.[^.\\/]+$")) icon.Image = Extract(name, icon.Missing);
        if (icon.Image == null) icon.Glyph = Glyphs.Document;
        return icon;
    }

    internal const string Unc = "UNC(추출 안 함)";

    static string Clean(string target) { return Environment.ExpandEnvironmentVariables(target ?? "").Trim().Trim('"').Trim(); }

    // 아이콘을 받을 실제 경로: 환경변수 → 전체 경로 → App Paths → SearchPath(PATH, System32 등, 확장자가 없으면 .exe를 붙여서). 못 찾으면 null.
    internal static string Resolve(string target, out string how)
    {
        string s = Clean(target);
        if (s.StartsWith(@"\\")) { how = Unc; return s; }
        try
        {
            if (s == "" || s.IndexOfAny(Path.GetInvalidPathChars()) >= 0) { how = "잘못된 경로"; return null; }
            if (Path.IsPathRooted(s)) { how = "전체 경로"; return s; }
        }
        catch (ArgumentException) { how = "잘못된 경로"; return null; }
        string app = AppPath(s) ?? (Path.HasExtension(s) ? null : AppPath(s + ".exe"));
        if (app != null) { how = "App Paths"; return app; }
        var sb = new StringBuilder(1024);
        uint n = SearchPath(null, s, ".exe", sb.Capacity, sb, IntPtr.Zero);
        if (n > 0 && n < sb.Capacity) { how = "SearchPath"; return sb.ToString(); }
        how = "찾지 못함";
        return null;
    }

    static string AppPath(string name)
    {
        if (name.IndexOfAny(new[] { '\\', '/' }) >= 0) return null;
        foreach (RegistryKey root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using (RegistryKey key = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\" + name))
            {
                string v = key == null ? null : key.GetValue("") as string;
                if (string.IsNullOrEmpty(v)) continue;
                v = Clean(v);
                if (File.Exists(v)) return v;
            }
        }
        return null;
    }

    // SHGetFileInfo의 큰 아이콘(32px)을 24px 비트맵으로 줄여 둔다. 받은 HICON은 바로 DestroyIcon으로 해제한다.
    static Bitmap Extract(string path, bool byExtension)
    {
        var info = new SHFILEINFO();
        uint flags = SHGFI_ICON | SHGFI_LARGEICON | (byExtension ? SHGFI_USEFILEATTRIBUTES : 0);
        if (SHGetFileInfo(path, byExtension ? FILE_ATTRIBUTE_NORMAL : 0, ref info, (uint)Marshal.SizeOf(info), flags) == IntPtr.Zero || info.hIcon == IntPtr.Zero)
            return null;
        try
        {
            using (Icon icon = Icon.FromHandle(info.hIcon)) // FromHandle은 핸들을 소유하지 않으므로 아래에서 직접 해제한다
            using (Bitmap big = icon.ToBitmap())
            {
                var bmp = new Bitmap(Px, Px, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.DrawImage(big, new Rectangle(0, 0, Px, Px));
                }
                return bmp;
            }
        }
        finally { DestroyIcon(info.hIcon); }
    }

    // 툴팁: "종류 · 대상". 폴더 묶음은 안의 버튼 수, 여러 동작은 동작 수, 텍스트는 첫 줄, 없는 파일은 "(찾을 수 없음)".
    internal static string Describe(Dictionary<string, object> def, DeckIcon icon)
    {
        string kind = EditForm.KindLabel(def);
        if (kind == null)
        {
            var list = def["buttons"] as List<object>;
            return "폴더 묶음 · 버튼 " + (list == null ? 0 : list.Count) + "개";
        }
        object raw;
        object[] acts = def.TryGetValue("actions", out raw) ? raw as object[] : null;
        if (kind == "여러 동작") return kind + " · 동작 " + (acts == null ? 0 : acts.Length) + "개";
        var a = (Dictionary<string, object>)acts[0];
        string type = DeckForm.Str(a, "type");
        string v = DeckForm.Str(a, type == "keys" ? "keys" : type == "text" ? "text" : "target") ?? "";
        if (type == "text")
        {
            v = v.Replace("\r", "").Split('\n')[0];
            if (v.Length > 40) v = v.Substring(0, 40) + "…";
        }
        return kind + " · " + v + (icon != null && icon.Missing ? " (찾을 수 없음)" : "");
    }
}

// 투명도 슬라이더(20~100). 숫자는 표시하지 않는다.
class Slider : DrawnControl
{
    const int Min = 20, Max = 100;
    int val = 100;
    public event EventHandler ValueChanged;

    public int Value
    {
        get { return val; }
        set
        {
            int v = Math.Max(Min, Math.Min(Max, value));
            if (v == val) return;
            val = v;
            Invalidate();
            if (ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }
    }

    int X0 { get { return 8; } } // 손잡이(지름 14)가 양 끝에서 잘리지 않을 만큼 띄운다
    int X1 { get { return Width - 8; } }

    void SetFromX(int x) { if (X1 > X0) Value = Min + (int)Math.Round((x - X0) * (Max - Min) / (double)(X1 - X0)); }
    protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); if (e.Button == MouseButtons.Left) SetFromX(e.X); }
    protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (pressed) SetFromX(e.X); }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme t = Theme.Cur;
        Graphics g = Draw.Begin(e, this);
        int cy = Height / 2;
        float tx = X0 + (val - Min) * (X1 - X0) / (float)(Max - Min);
        Draw.Fill(g, new RectangleF(X0, cy - 2, X1 - X0, 4), 2, t.Track);
        Draw.Fill(g, new RectangleF(X0, cy - 2, tx - X0, 4), 2, t.Accent);
        using (var b = new SolidBrush(t.Accent)) g.FillEllipse(b, tx - 7, cy - 7, 14, 14);
        using (var b = new SolidBrush(t.Thumb)) g.FillEllipse(b, tx - 4, cy - 4, 8, 8);
    }
}

// 직접 그린 달력. 주 보기는 선택한 날짜가 속한 주(일~토) 한 줄, 월 보기는 6주 고정.
class CalendarView : DrawnControl
{
    public static readonly string[] DayNames = { "일", "월", "화", "수", "목", "금", "토" };
    const int P = 8, Head = 26, WeekRow = 22, Row = 32, DaysTop = P + Head + 4 + WeekRow;
    public const int MarkNone = 0, MarkNormal = 1, MarkOverdue = 2, MarkDone = 3;
    public readonly Dictionary<DateTime, int> Marks = new Dictionary<DateTime, int>(); // 할 일이 있는 날짜 → 점 종류
    public readonly HashSet<DateTime> Holidays = new HashSet<DateTime>(); // 휴일: 날짜 숫자를 일요일 색(sun)으로
    public event EventHandler DateChanged, ViewChanged;
    DateTime selected = DateTime.Today;
    DateTime todayDate = DateTime.Today;
    public DateTime Today { get { return todayDate; } set { todayDate = value; Invalidate(); } } // 오늘 표시와 [오늘]. 날짜가 바뀌면 DeckForm.RefreshDay가 바꾼다
    bool monthView;
    int hot = -1; // 0 주, 1 월, 2 오늘, 3 ◀, 4 ▶
    readonly Rectangle[] hits = new Rectangle[5];

    public DateTime SelectedDate { get { return selected; } set { SelectDate(value); } }
    public bool MonthView { get { return monthView; } set { monthView = value; Invalidate(); } }
    public int PreferredHeight { get { return DaysTop + (monthView ? 6 : 1) * Row + P; } }
    public int CellCount { get { return (monthView ? 6 : 1) * 7; } } // 보이는 날짜 칸 수(FirstCell부터)
    // 할 일을 끄는 동안 놓을 날짜(accent 2px 테두리). 날짜 고르기 중이면 Pick: 날짜 칸을 누르면 고르는 대신 Pick(그 날짜).
    DateTime? target;
    public DateTime? Target { get { return target; } set { if (value == target) return; target = value; Invalidate(); } }
    public Action<DateTime> Pick;

    void SelectDate(DateTime d)
    {
        if (d.Date == selected) return;
        selected = d.Date;
        Invalidate();
        if (DateChanged != null) DateChanged(this, EventArgs.Empty);
    }

    public DateTime FirstCell
    {
        get
        {
            DateTime d = monthView ? new DateTime(selected.Year, selected.Month, 1) : selected;
            return d.AddDays(-(int)d.DayOfWeek);
        }
    }

    // 주 보기 제목은 그 주의 목요일이 속한 달로 센다(예: 9/27~10/3은 "10월 1주").
    string Title
    {
        get
        {
            if (monthView) return selected.Year + "년 " + selected.Month + "월";
            DateTime th = FirstCell.AddDays(4);
            return th.Year + "년 " + th.Month + "월 " + ((th.Day - 1) / 7 + 1) + "주";
        }
    }

    void LayoutHits()
    {
        int r = Width - P;
        hits[4] = new Rectangle(r - 26, P, 26, Head);
        hits[3] = new Rectangle(r - 52, P, 26, Head);
        hits[2] = new Rectangle(r - 92, P, 40, Head);
        hits[1] = new Rectangle(r - 126, P + 2, 26, Head - 4);
        hits[0] = new Rectangle(r - 152, P + 2, 26, Head - 4);
    }

    Rectangle Cell(int i)
    {
        float cw = (Width - 2 * P) / 7f;
        return Rectangle.Round(new RectangleF(P + (i % 7) * cw + 3, DaysTop + (i / 7) * Row + 1, cw - 6, Row - 2));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        LayoutHits();
        int h = Array.FindIndex(hits, x => x.Contains(e.Location));
        if (h != hot) { hot = h; Invalidate(); }
    }

    protected override void OnMouseLeave(EventArgs e) { hot = -1; base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        LayoutHits();
        if (hits[0].Contains(e.Location) || hits[1].Contains(e.Location))
        {
            bool month = hits[1].Contains(e.Location);
            if (month != monthView) { MonthView = month; if (ViewChanged != null) ViewChanged(this, EventArgs.Empty); }
        }
        else if (hits[2].Contains(e.Location)) SelectDate(Today);
        else if (hits[3].Contains(e.Location)) SelectDate(monthView ? selected.AddMonths(-1) : selected.AddDays(-7));
        else if (hits[4].Contains(e.Location)) SelectDate(monthView ? selected.AddMonths(1) : selected.AddDays(7));
        else
        {
            DateTime? d = DateAt(e.Location);
            if (d == null) return;
            if (Pick != null) Pick(d.Value);
            else SelectDate(d.Value);
        }
    }

    // p(달력 좌표) 아래의 날짜 칸. 칸 밖이면 null.
    public DateTime? DateAt(Point p)
    {
        for (int i = 0; i < CellCount; i++)
            if (Cell(i).Contains(p)) return FirstCell.AddDays(i);
        return null;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme t = Theme.Cur;
        Graphics g = Draw.Begin(e, this);
        Draw.Box(g, ClientRectangle, 8, t.Card, t.Border, t.Border, 1);
        LayoutHits();
        var center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;

        // 머리줄: 제목, [주|월], [오늘] [◀] [▶]
        TextRenderer.DrawText(g, Title, Fonts.Title, new Rectangle(P + 4, P, hits[0].Left - P - 4, Head), t.Text,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        Draw.Box(g, Rectangle.Union(hits[0], hits[1]), 4, t.Surface, t.Border, t.Edge, 1);
        for (int i = 0; i < 2; i++)
        {
            bool on = (i == 1) == monthView;
            if (on) Draw.Box(g, hits[i], 4, t.OnBg, t.OnBorder, t.OnBorder, 1);
            else if (hot == i) Draw.Fill(g, Rectangle.Inflate(hits[i], -1, -1), 3, t.Hover);
            TextRenderer.DrawText(g, i == 0 ? "주" : "월", Fonts.Ui, hits[i], on ? t.OnText : hot == i ? t.Text : t.Text2, center);
        }
        for (int i = 2; i < 5; i++)
        {
            if (hot == i) Draw.Fill(g, hits[i], 4, t.Hover);
            Color c = hot == i ? t.Text : t.Text2;
            if (i == 2) { TextRenderer.DrawText(g, "오늘", Fonts.Ui, hits[i], c, center); continue; }
            float x = hits[i].X + 13, y = hits[i].Y + 13;
            PointF[] pts = i == 3
                ? new PointF[] { new PointF(x + 2, y - 3.5f), new PointF(x + 2, y + 3.5f), new PointF(x - 2, y) }
                : new PointF[] { new PointF(x - 2, y - 3.5f), new PointF(x - 2, y + 3.5f), new PointF(x + 2, y) };
            using (var b = new SolidBrush(c)) g.FillPolygon(b, pts);
        }

        // 요일줄
        float cw = (Width - 2 * P) / 7f;
        for (int i = 0; i < 7; i++)
            TextRenderer.DrawText(g, DayNames[i], Fonts.Small, Rectangle.Round(new RectangleF(P + i * cw, P + Head + 4, cw, WeekRow)),
                i == 0 ? t.Sun : t.Text2, center);

        // 날짜
        DateTime first = FirstCell;
        int n = (monthView ? 6 : 1) * 7;
        for (int i = 0; i < n; i++)
        {
            DateTime d = first.AddDays(i);
            Rectangle r = Cell(i);
            int mark;
            Marks.TryGetValue(d, out mark);
            bool sel = d == selected, today = d == Today, ev = mark != MarkNone;
            Color c = monthView && d.Month != selected.Month ? t.Text3 : d.DayOfWeek == DayOfWeek.Sunday || Holidays.Contains(d) ? t.Sun : t.Text;
            if (sel) { Draw.Fill(g, r, 4, t.Accent); c = t.OnAccent; }
            else if (today) { Draw.Stroke(g, r, 4, t.Accent, false); c = t.Accent; }
            TextRenderer.DrawText(g, d.Day.ToString(), ev ? Fonts.NumBold : Fonts.Num, r, c, center);
            Color dot = sel ? t.OnAccent : mark == MarkOverdue ? t.Overdue : mark == MarkDone ? t.Text3 : t.Accent;
            if (ev) using (var b = new SolidBrush(dot)) g.FillEllipse(b, r.X + r.Width / 2f - 2, r.Bottom - 7, 4, 4);
        }
        // 끄는 중 놓을 칸: 칸 바깥쪽 2px accent 테두리(선택일의 accent 채움 위에서도 보이게)
        if (target != null && target.Value >= first && target.Value < first.AddDays(n))
        {
            Rectangle r = Cell((target.Value - first).Days);
            Draw.Stroke(g, Rectangle.Inflate(r, 1, 1), 5, t.Accent, false);
            Draw.Stroke(g, Rectangle.Inflate(r, 2, 2), 6, t.Accent, false);
        }
    }
}

// 둥근 상자 패널: 일정 카드(제목 포함), 일정 목록 테두리, 입력칸 테두리(포커스 시 아래 2px 강조선).
class Box : Panel
{
    public const int Card = 0, List = 1, Input = 2;
    readonly int kind;
    bool focused2;
    public string Title = "", Sub = "";
    public bool Focused2 { get { return focused2; } set { focused2 = value; Invalidate(); } }
    // 일정 카드 제목줄 오른쪽 끝의 [☐ 휴일](HolidayClick이 붙어 있을 때만). 목록 체크박스와 같은 모양.
    public bool Holiday;
    public bool HideHoliday; // 일정 검색 중에는 [☐ 휴일]을 숨긴다(날짜 기능)
    public event EventHandler HolidayClick;
    bool search;
    // 입력칸이 검색칸일 때: 테두리 1px accent + 아래 2px accent, 왼쪽 돋보기(12px), 오른쪽 ✕(10px, 누르면 검색 닫기)
    public bool Search { get { return search; } set { search = value; Invalidate(); } }
    const string HolidayText = "휴일";

    public Box(int kind)
    {
        this.kind = kind;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    // 체크박스 14 + 4 + "휴일", 오른쪽 여백 12. 누르는 범위는 위아래로 조금 넓힌다.
    internal Rectangle HolidayRect
    {
        get
        {
            int w = 14 + 4 + TextRenderer.MeasureText(HolidayText, Fonts.Small, Size.Empty, TextFormatFlags.NoPadding).Width;
            return new Rectangle(Width - 12 - w, 6, w, 24);
        }
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left && kind == Card && HolidayClick != null && !HideHoliday && HolidayRect.Contains(e.Location)) HolidayClick(this, EventArgs.Empty);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Theme t = Theme.Cur;
        Graphics g = Draw.Begin(e, this);
        Rectangle r = ClientRectangle;
        if (kind == Card)
        {
            Draw.Box(g, r, 8, t.Card, t.Border, t.Border, 1);
            var flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.Bottom;
            int tw = TextRenderer.MeasureText(g, Title, Fonts.Title, Size.Empty, flags).Width;
            TextRenderer.DrawText(g, Title, Fonts.Title, new Rectangle(12, 8, tw + 1, 21), t.Text, flags);
            int subRight = Width - 8;
            if (HolidayClick != null && !HideHoliday)
            {
                Rectangle h = HolidayRect;
                subRight = h.Left - 8;
                var box = new Rectangle(h.X, 11, 14, 14);
                if (Holiday)
                {
                    Draw.Fill(g, box, 3, t.Accent);
                    using (var p = new Pen(t.OnAccent, 1.6f))
                        g.DrawLines(p, new PointF[] { new PointF(box.X + 3.5f, box.Y + 7), new PointF(box.X + 6, box.Y + 9.5f), new PointF(box.X + 10.5f, box.Y + 4.5f) });
                }
                else Draw.Stroke(g, box, 3, t.Text2, false);
                // 글자 모양(잉크)의 세로 가운데를 체크박스 가운데(y 17.5)에 맞춘다: 제목 줄 기준(8)보다 3px 위
                TextRenderer.DrawText(g, HolidayText, Fonts.Small, new Rectangle(box.Right + 4, 5, h.Right - box.Right - 4, 20), Holiday ? t.Text : t.Text2,
                    flags | TextFormatFlags.EndEllipsis);
            }
            TextRenderer.DrawText(g, Sub, Fonts.Small, new Rectangle(12 + tw + 8, 8, subRight - (12 + tw + 8), 20), t.Text2, flags);
        }
        else if (kind == List) Draw.Box(g, r, 4, t.List, t.Border, t.Border, 1);
        else if (search)
        {
            Draw.Box(g, r, 4, t.Input, t.Accent, t.Accent, 2);
            var center = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding;
            TextRenderer.DrawText(g, Glyphs.Search, Fonts.Icons(12), new Rectangle(7, 7, 12, 12), t.Text2, center);
            TextRenderer.DrawText(g, Glyphs.Cancel, Fonts.Icons(10), new Rectangle(Width - 6 - 10, 8, 10, 10), t.Text2, center);
        }
        else Draw.Box(g, r, 4, t.Input, t.Border, focused2 ? t.Accent : t.InputLine, focused2 ? 2 : 1);
    }
}

// 메뉴 렌더러: 색은 MenuColors. 체크 표시(반복 규칙)는 기본 검은 그림 대신 강조색 ✓ 선으로 그리고, ▸ 화살표는 글자색으로 그린다.
class MenuRenderer : ToolStripProfessionalRenderer
{
    readonly Theme t;
    public MenuRenderer(Theme t) : base(new MenuColors(t)) { this.t = t; RoundedEdges = false; }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        Rectangle r = e.ImageRectangle;
        float x = r.X + r.Width / 2f, y = r.Y + r.Height / 2f;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var p = new Pen(t.Accent, 1.6f))
            e.Graphics.DrawLines(p, new PointF[] { new PointF(x - 4.5f, y), new PointF(x - 1.5f, y + 3), new PointF(x + 4.5f, y - 3.5f) });
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = e.Item != null && !e.Item.Enabled ? t.Text3 : t.Text2;
        base.OnRenderArrow(e);
    }
}

class MenuColors : ProfessionalColorTable
{
    readonly Theme t;
    public MenuColors(Theme t) { this.t = t; UseSystemColors = false; }
    public override Color ToolStripDropDownBackground { get { return t.Menu; } }
    public override Color MenuBorder { get { return t.Frame; } }
    public override Color MenuItemBorder { get { return t.Hover; } }
    public override Color MenuItemSelected { get { return t.Hover; } }
    public override Color MenuItemSelectedGradientBegin { get { return t.Hover; } }
    public override Color MenuItemSelectedGradientEnd { get { return t.Hover; } }
    public override Color ImageMarginGradientBegin { get { return t.Menu; } }
    public override Color ImageMarginGradientMiddle { get { return t.Menu; } }
    public override Color ImageMarginGradientEnd { get { return t.Menu; } }
    public override Color SeparatorDark { get { return t.Border; } }
    public override Color SeparatorLight { get { return t.Menu; } }
}

// 버튼 편집 창. 종류는 화면에서만 쓰고, 저장은 기존 형식(open / keys / text / delay / buttons) 그대로 한다.
class EditForm : Form
{
    // 종류: 프로그램, 폴더, 파일, 웹사이트, 단축키, 폴더 묶음, 텍스트 입력, 여러 동작(단계 목록)
    internal const int Prog = 0, Dir = 1, Doc = 2, Web = 3, Hotkey = 4, Group = 5, Typing = 6, Multi = 7;
    static readonly string[] KindNames = { "프로그램", "폴더", "파일", "웹사이트", "단축키", "폴더 묶음", "텍스트 입력", "여러 동작" };
    static readonly string[] TargetNames = { "프로그램 경로", "폴더 경로", "파일 경로", "웹 주소", "보낼 키", "", "보낼 글자 (Enter로 줄바꿈)", "" };
    // 여러 동작의 단계 종류(동작 type과 화면 이름)
    static readonly string[] StepTypes = { "open", "keys", "text", "delay" }, StepNames = { "열기", "단축키", "텍스트", "대기" };
    static readonly string[] Hints =
    {
        "예: notepad.exe, calc.exe. [찾아보기]로 .exe를 골라도 됩니다.",
        "", "",
        "예: https://www.google.com",
        "^=Ctrl, +=Shift, %=Alt, {ENTER}=Enter, {ESC}, {F5} 등\n예: ^c(복사), ^+s, %{F4}",
        "",
        "클립보드로 붙여넣습니다(Ctrl+V가 되는 프로그램에서 동작). 쓴 글자 그대로 들어가고, 원래 클립보드는 되돌립니다.",
        "",
    };
    const int W = 360, MultiW = 480, P = 12, gap = 6; // 여러 동작은 단계 줄이 들어가게 창을 넓힌다
    const int StepKindW = 72, StepBtns = 3 * 28 + 2 * 2; // 단계 줄의 [동작 종류 ▾] 너비, [↑][↓][✕] 묶음 너비

    readonly Dictionary<string, object> def;
    public Dictionary<string, object> Result;
    readonly bool locked; // 하위 버튼이 있는 폴더 묶음은 다른 종류로 바꿀 수 없다
    readonly int nameHeight, textHeight, stepTextHeight;
    int kind;
    readonly TextBox nameBox = new TextBox(), targetBox = new TextBox(), argsBox = new TextBox(), textBox = new TextBox();
    readonly Box nameFrame = new Box(Box.Input), targetFrame = new Box(Box.Input), argsFrame = new Box(Box.Input), textFrame = new Box(Box.Input);
    readonly Label nameLabel = new Label(), kindLabel = new Label(), targetLabel = new Label(), argsLabel = new Label(), hint = new Label(), notice = new Label();
    readonly DeckButton[] kindButtons = new DeckButton[8];
    readonly DeckButton browse = new DeckButton(), save = new DeckButton(), cancel = new DeckButton();
    Dictionary<string, object> single; // 단일 종류로 저장할 때 고쳐 쓸 기존 동작(알 수 없는 키 보존). 없으면 새로 만든다

    // 여러 동작: 단계 목록(넘치면 스크롤), [+ 단계 추가], 단계 줄의 메뉴
    readonly List<Step> steps = new List<Step>();
    readonly Panel stepsPanel = new Panel();
    readonly DeckButton addStep = new DeckButton();
    readonly ContextMenuStrip typeMenu = new ContextMenuStrip(), browseMenu = new ContextMenuStrip();
    readonly ToolTip tips = new ToolTip();
    // "인수 (선택)" 옆 [?]: 마우스를 올리면 인수 설명·예시(길어서 오래 보여 준다). Label이라 포커스를 받지 않는다
    readonly Label argsHelp = new Label();
    readonly ToolTip helpTip = new ToolTip { ShowAlways = true, AutoPopDelay = 20000, InitialDelay = 300 };
    internal const string ArgsHelpText =
        "인수: 프로그램을 열 때 함께 넘기는 추가 지시입니다. 비워 두면 그냥 실행됩니다.\n" +
        "예)\n" +
        " notepad.exe  →  C:\\메모\\할일.txt   (그 파일을 열고 시작)\n" +
        " chrome.exe   →  --incognito   (시크릿 창)\n" +
        " chrome.exe   →  https://mail.google.com   (그 페이지로 시작)\n" +
        " excel.exe    →  /r C:\\보고서\\주간보고.xlsx   (읽기 전용으로 열기)\n" +
        " explorer.exe →  /select,C:\\보고서\\주간보고.xlsx   (탐색기에서 그 파일 선택)\n" +
        "파일만 열려면 종류를 '파일'로, 사이트는 '웹사이트'로 고르면 인수 없이 됩니다.\n" +
        "띄어쓰기가 있는 경로는 \"따옴표\"로 감싸세요.";
    Step menuStep; // 메뉴를 띄운 단계

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);

    // 단계 한 줄: [동작 종류 ▾] [내용] [찾아보기(열기)] [↑] [↓] [✕]. Type이 null이면 알 수 없는 동작(읽기 전용, Orig를 그대로 저장).
    sealed class Step
    {
        public string Type, Args; // Args: open의 args(화면에 칸은 없고 그대로 둔다)
        public object Orig;       // 불러온 원래 동작. 같은 type으로 저장하면 이것을 고쳐 써서 알 수 없는 키를 남긴다
        public readonly Panel Row = new Panel();
        public readonly DeckButton Kind = new DeckButton(), Browse = new DeckButton(), Up = new DeckButton(), Down = new DeckButton(), Remove = new DeckButton();
        public Box Frame;
        public readonly TextBox Input = new TextBox();
        public readonly Label Unit = new Label(); // 대기의 "초"
    }

    public EditForm(Dictionary<string, object> def)
    {
        this.def = def;
        Theme t = Theme.Cur;
        Text = def == null ? "새 버튼" : "버튼 편집";
        Font = Fonts.Ui;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        BackColor = t.Bg;

        foreach (Label l in new[] { nameLabel, kindLabel, targetLabel, argsLabel, hint, notice })
        {
            l.AutoSize = false;
            l.UseMnemonic = false;
            l.BackColor = t.Bg;
            l.ForeColor = t.Text;
            Controls.Add(l);
        }
        hint.ForeColor = notice.ForeColor = t.Text2;
        hint.Font = Fonts.Small;
        nameLabel.Text = "이름 (두 줄까지, Enter로 줄바꿈)";
        kindLabel.Text = "종류";
        argsLabel.Text = "인수 (선택)";
        argsHelp.AutoSize = false;
        argsHelp.UseMnemonic = false;
        argsHelp.Font = Fonts.Icons(14);
        argsHelp.Text = Glyphs.Help;
        argsHelp.TextAlign = ContentAlignment.MiddleCenter;
        argsHelp.BackColor = t.Bg;
        argsHelp.ForeColor = t.Text2;
        argsHelp.MouseEnter += delegate { argsHelp.ForeColor = Theme.Cur.Accent; };
        argsHelp.MouseLeave += delegate { argsHelp.ForeColor = Theme.Cur.Text2; };
        helpTip.SetToolTip(argsHelp, ArgsHelpText);
        Controls.Add(argsHelp);
        argsHelp.BringToFront();

        AddInput(nameFrame, nameBox);
        AddInput(targetFrame, targetBox);
        AddInput(argsFrame, argsBox);
        AddInput(textFrame, textBox);
        nameBox.Multiline = nameBox.AcceptsReturn = true;
        nameHeight = TextRenderer.MeasureText("가\n가", Fonts.Ui).Height + 12;
        textBox.Multiline = textBox.AcceptsReturn = true;
        textHeight = TextRenderer.MeasureText("가\n가\n가\n가\n가", Fonts.Ui).Height + 12;
        stepTextHeight = TextRenderer.MeasureText("가\n가\n가", Fonts.Ui).Height + 12; // 텍스트 단계는 3줄 높이
        nameBox.KeyDown += delegate (object s, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && nameBox.Text.Contains("\n")) e.SuppressKeyPress = true;
        };

        for (int i = 0; i < kindButtons.Length; i++)
        {
            int k = i;
            var b = kindButtons[i] = new DeckButton();
            b.Text = KindNames[i];
            b.ShowDot = true;
            b.Click += delegate { ChangeKind(k); };
            Controls.Add(b);
        }
        browse.Text = "찾아보기";
        save.Text = "저장";
        save.Primary = true;
        cancel.Text = "취소";
        browse.Click += delegate { Browse(); };
        save.Click += delegate { Save(); };
        cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
        Controls.AddRange(new Control[] { browse, save, cancel });

        // 단계 목록. 스크롤 막대도 테마(다크/라이트)에 맞춘다.
        stepsPanel.AutoScroll = true;
        stepsPanel.BackColor = t.Bg;
        stepsPanel.HandleCreated += delegate { SetWindowTheme(stepsPanel.Handle, t.Dark ? "DarkMode_Explorer" : "Explorer", null); };
        addStep.Text = "+ 단계 추가";
        addStep.Click += delegate
        {
            Step s = AddStep("open", "", null, null);
            SetKind(kind);
            stepsPanel.ScrollControlIntoView(s.Row);
            s.Input.Focus();
        };
        Controls.AddRange(new Control[] { stepsPanel, addStep });
        // 동작 종류 ▾ 와 [찾아보기]의 메뉴(콤보박스 대신 직접 그린 버튼 + 테마 색 메뉴)
        for (int i = 0; i < StepTypes.Length; i++)
        {
            string type = StepTypes[i];
            typeMenu.Items.Add(StepNames[i], null, delegate { ChangeStepType(menuStep, type); });
        }
        browseMenu.Items.Add("파일 선택", null, delegate { Step s = menuStep; BeginInvoke(new MethodInvoker(delegate { BrowseFile(s.Input, false); })); });
        browseMenu.Items.Add("폴더 선택", null, delegate { Step s = menuStep; BeginInvoke(new MethodInvoker(delegate { BrowseFolder(s.Input); })); });
        foreach (ContextMenuStrip m in new[] { typeMenu, browseMenu })
        {
            m.Font = Fonts.Ui;
            m.ShowImageMargin = false;
            m.Renderer = new ToolStripProfessionalRenderer(new MenuColors(t)) { RoundedEdges = false };
            foreach (ToolStripItem item in m.Items) { item.Padding = new Padding(8, 4, 8, 4); item.ForeColor = t.Text; }
        }

        kind = def == null ? Prog : Detect(def);
        if (def != null)
        {
            nameBox.Text = Crlf(DeckForm.Str(def, "label"));
            if (kind == Multi)
            {
                object raw;
                object[] acts = def.TryGetValue("actions", out raw) ? raw as object[] : null;
                if (acts != null) foreach (object o in acts) LoadStep(o);
            }
            else if (kind != Group)
            {
                single = (Dictionary<string, object>)((object[])def["actions"])[0];
                if (kind == Typing) textBox.Text = Crlf(DeckForm.Str(single, "text"));
                else
                {
                    targetBox.Text = DeckForm.Str(single, kind == Hotkey ? "keys" : "target") ?? "";
                    argsBox.Text = DeckForm.Str(single, "args") ?? "";
                }
            }
            var children = kind == Group ? def["buttons"] as List<object> : null;
            locked = children != null && children.Count > 0;
        }
        if (locked)
        {
            notice.Text = "안에 버튼이 있는 폴더 묶음은 종류를 바꿀 수 없습니다.";
            for (int i = 0; i < kindButtons.Length; i++) kindButtons[i].Enabled = i == Group;
        }
        SetKind(kind);
    }

    void AddInput(Box frame, TextBox box)
    {
        Theme t = Theme.Cur;
        box.BorderStyle = BorderStyle.None;
        frame.BackColor = box.BackColor = t.Input;
        box.ForeColor = t.Text;
        box.GotFocus += delegate { frame.Focused2 = true; };
        box.LostFocus += delegate { frame.Focused2 = false; };
        frame.MouseDown += delegate { box.Focus(); };
        frame.Controls.Add(box);
        Controls.Add(frame);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DeckForm.PaintCaption(Handle);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; }
        else if (e.KeyCode == Keys.Enter && !nameBox.Focused && !textBox.Focused && !steps.Exists(s => s.Input.Focused && s.Input.Multiline))
        { e.SuppressKeyPress = true; Save(); }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { tips.Dispose(); helpTip.Dispose(); typeMenu.Dispose(); browseMenu.Dispose(); }
        base.Dispose(disposing);
    }

    // 종류 토글을 눌렀을 때. 단일 동작 → 여러 동작이면 지금 동작이 첫 단계가 되고,
    // 여러 동작 → 단일 종류는 단계가 1개이고 종류가 맞을 때만 그대로 옮긴다(그 밖에는 안내하고 바꾸지 않는다).
    void ChangeKind(int k)
    {
        if (k == kind) return;
        if (kind == Multi && k != Group)
        {
            string type = k == Hotkey ? "keys" : k == Typing ? "text" : "open";
            if (steps.Count > 1)
            {
                Warn("단계가 " + steps.Count + "개라서 '" + KindNames[k] + "'(으)로 바꿀 수 없습니다.\n남길 단계 하나만 두고 나머지를 ✕로 지운 뒤 다시 고르세요.");
                return;
            }
            if (steps.Count == 1)
            {
                Step s = steps[0];
                if (s.Type != type)
                {
                    Warn("이 단계(" + (s.Type == null ? "알 수 없는 동작" : StepNames[Array.IndexOf(StepTypes, s.Type)]) + ")는 '" + KindNames[k] + "'(으)로 옮길 수 없습니다.\n"
                        + "열기는 프로그램·폴더·파일·웹사이트, 단축키는 단축키, 텍스트는 텍스트 입력으로 바꿀 수 있습니다.");
                    return;
                }
                string v = s.Input.Text;
                if (k == Typing) textBox.Text = v;
                else targetBox.Text = k == Hotkey ? v : v.Trim();
                argsBox.Text = s.Args ?? "";
                single = s.Orig as Dictionary<string, object>;
            }
            ClearSteps();
        }
        else if (k == Multi)
        {
            if (kind != Group)
            {
                ClearSteps();
                string type = kind == Hotkey ? "keys" : kind == Typing ? "text" : "open";
                string v = kind == Typing ? textBox.Text : kind == Hotkey ? targetBox.Text : targetBox.Text.Trim();
                if (kind == Web && v != "" && !v.Contains("://")) v = "https://" + v;
                string a = kind == Prog ? argsBox.Text.Trim() : single != null && DeckForm.Str(single, "type") == "open" ? DeckForm.Str(single, "args") : null;
                AddStep(type, v, single != null && DeckForm.Str(single, "type") == type ? single : null, a == "" ? null : a);
            }
            else if (steps.Count == 0) AddStep("open", "", null, null);
        }
        SetKind(k);
    }

    void SetKind(int k)
    {
        kind = k;
        bool multi = kind == Multi;
        int width = multi ? MultiW : W, w = width - 2 * P, y = P;
        Place(nameLabel, ref y, w);
        nameFrame.SetBounds(P, y, w, nameHeight);
        nameBox.SetBounds(8, 6, w - 16, nameHeight - 12);
        y += nameHeight + 12;

        bool hasTarget = kind != Group && !multi, hasArgs = kind == Prog;
        Place(kindLabel, ref y, w);
        int bw = (w - 3 * gap) / 4; // 4개씩 두 줄
        for (int i = 0; i < kindButtons.Length; i++)
        {
            kindButtons[i].SetBounds(P + (i % 4) * (bw + gap), y + (i / 4) * (28 + gap), bw, 28);
            kindButtons[i].Checked = i == kind;
        }
        y += 2 * 28 + gap + 12;

        stepsPanel.Visible = addStep.Visible = multi;
        if (multi)
        {
            targetLabel.Text = "단계 (위에서부터 차례로 실행)";
            Place(targetLabel, ref y, w);
            LayoutSteps(ref y, w);
            addStep.SetBounds(P, y, 100, 28);
            y += 28 + 12;
        }

        bool typing = kind == Typing; // 텍스트 입력은 한 줄 대상칸 대신 여러 줄 입력칸을 쓴다
        targetLabel.Visible = hasTarget || multi;
        targetFrame.Visible = hasTarget && !typing;
        textFrame.Visible = typing;
        // Visible은 창을 보이기 전에는 늘 false를 돌려주므로, 배치 판단은 지역 변수로 한다.
        bool hasBrowse = hasTarget && kind <= Doc, hasHint = hasTarget && Hints[kind] != "", hasNotice = notice.Text != "";
        browse.Visible = hasBrowse;
        hint.Visible = hasHint;
        if (hasTarget)
        {
            targetLabel.Text = TargetNames[kind];
            Place(targetLabel, ref y, w);
            if (typing)
            {
                textFrame.SetBounds(P, y, w, textHeight);
                textBox.SetBounds(8, 6, w - 16, textHeight - 12);
                y += textHeight;
            }
            else
            {
                int tw = hasBrowse ? w - 72 - gap : w;
                targetFrame.SetBounds(P, y, tw, 28);
                targetBox.SetBounds(8, (28 - targetBox.Height) / 2, tw - 16, targetBox.Height);
                browse.SetBounds(P + w - 72, y, 72, 28);
                y += 28;
            }
            if (hasHint)
            {
                hint.Text = Hints[kind];
                y += 4;
                Wrap(hint, ref y, w);
            }
            y += 12;
        }

        argsLabel.Visible = argsFrame.Visible = argsHelp.Visible = hasArgs;
        if (hasArgs)
        {
            argsHelp.SetBounds(P + TextRenderer.MeasureText(argsLabel.Text, argsLabel.Font).Width + 2, y, 18, 18);
            Place(argsLabel, ref y, w);
            argsFrame.SetBounds(P, y, w, 28);
            argsBox.SetBounds(8, (28 - argsBox.Height) / 2, w - 16, argsBox.Height);
            y += 28 + 12;
        }

        notice.Visible = hasNotice;
        if (hasNotice) { Wrap(notice, ref y, w); y += 12; }

        cancel.SetBounds(P + w - 64, y, 64, 28);
        save.SetBounds(cancel.Left - gap - 64, y, 64, 28);
        ClientSize = new Size(width, y + 28 + P);
        if (Visible) // 커진 창이 화면 밖으로 나가지 않게 한다
        {
            Rectangle wa = Screen.FromControl(this).WorkingArea;
            if (Bottom > wa.Bottom) Top = Math.Max(wa.Top, wa.Bottom - Height);
            if (Right > wa.Right) Left = Math.Max(wa.Left, wa.Right - Width);
        }
    }

    // 단계 목록을 배치한다. 창이 화면 높이의 70%를 넘을 만큼 단계가 많으면 그 높이에서 멈추고 목록을 스크롤한다.
    void LayoutSteps(ref int y, int w)
    {
        int contentH = 0;
        foreach (Step s in steps) contentH += StepHeight(s) + gap;
        if (steps.Count > 0) contentH -= gap;
        int below = 8 + 28 + 12 + 28 + P; // 목록 아래: [+ 단계 추가], [저장]
        int maxClient = (int)(Screen.FromControl(this).WorkingArea.Height * 0.7) - SizeFromClientSize(Size.Empty).Height;
        int listH = Math.Min(contentH, Math.Max(maxClient - y - below, 3 * (28 + gap)));
        int rowW = contentH > listH ? w - SystemInformation.VerticalScrollBarWidth - gap : w;

        int scroll = -stepsPanel.AutoScrollPosition.Y; // 스크롤 위치를 0으로 두고 배치한 뒤 되돌린다
        stepsPanel.SuspendLayout();
        stepsPanel.AutoScrollPosition = Point.Empty;
        int ry = 0;
        for (int i = 0; i < steps.Count; i++)
        {
            Step s = steps[i];
            int h = StepHeight(s), right = rowW - StepBtns - gap; // right: 내용 칸 오른쪽 끝
            bool unknown = s.Type == null, open = s.Type == "open", delay = s.Type == "delay";
            s.Row.SetBounds(0, ry, rowW, h);
            s.Kind.Visible = !unknown;
            s.Browse.Visible = open;
            s.Unit.Visible = delay;
            s.Kind.SetBounds(0, 0, StepKindW, 28);
            if (open) { s.Browse.SetBounds(right - 72, 0, 72, 28); right -= 72 + gap; }
            int x = unknown ? 0 : StepKindW + gap, cw = delay ? 80 : right - x;
            s.Frame.SetBounds(x, 0, cw, h);
            if (s.Input.Multiline) s.Input.SetBounds(8, 6, cw - 16, h - 12);
            else s.Input.SetBounds(8, (28 - s.Input.PreferredHeight) / 2, cw - 16, s.Input.PreferredHeight);
            s.Unit.SetBounds(x + cw + gap, 0, 40, 28);
            s.Up.SetBounds(rowW - StepBtns, 0, 28, 28);
            s.Down.SetBounds(rowW - StepBtns + 30, 0, 28, 28);
            s.Remove.SetBounds(rowW - 28, 0, 28, 28);
            s.Up.Enabled = i > 0;
            s.Down.Enabled = i < steps.Count - 1;
            ry += h + gap;
        }
        stepsPanel.SetBounds(P, y, w, listH);
        stepsPanel.ResumeLayout();
        stepsPanel.AutoScrollPosition = new Point(0, scroll);
        y += listH + 8;
    }

    int StepHeight(Step s) { return s.Type == "text" ? stepTextHeight : 28; }

    // 불러온 동작 하나를 단계로 만든다. open / keys / text / delay가 아니면 알 수 없는 동작(읽기 전용).
    void LoadStep(object o)
    {
        var d = o as Dictionary<string, object>;
        string type = d == null ? null : DeckForm.Str(d, "type");
        if (Array.IndexOf(StepTypes, type) < 0) { AddStep(null, null, o, null); return; }
        string v;
        if (type == "delay") v = Seconds(d);
        else v = DeckForm.Str(d, type == "open" ? "target" : type) ?? "";
        if (type == "text") v = Crlf(v);
        AddStep(type, v, d, type == "open" ? DeckForm.Str(d, "args") : null);
    }

    // delay의 ms를 초 글자로(1000 → "1", 500 → "0.5"). 숫자가 아니면 그대로 보인다.
    static string Seconds(Dictionary<string, object> d)
    {
        object ms;
        if (!d.TryGetValue("ms", out ms) || ms == null) return "";
        try { return (Convert.ToDouble(ms, CultureInfo.InvariantCulture) / 1000).ToString("0.###", CultureInfo.InvariantCulture); }
        catch (Exception) { return ms.ToString(); }
    }

    Step AddStep(string type, string content, object orig, string args)
    {
        Theme t = Theme.Cur;
        var s = new Step { Orig = orig, Args = args };
        bool unknown = type == null;
        s.Frame = new Box(unknown ? Box.List : Box.Input);
        s.Row.BackColor = s.Unit.BackColor = t.Bg;
        s.Frame.BackColor = s.Input.BackColor = unknown ? t.List : t.Input;
        s.Input.BorderStyle = BorderStyle.None;
        s.Input.ForeColor = unknown ? t.Text2 : t.Text;
        if (unknown)
        {
            var d = orig as Dictionary<string, object>;
            string ut = d == null ? null : DeckForm.Str(d, "type");
            s.Input.Text = "알 수 없는 동작(편집 불가)" + (ut == null ? "" : " · " + ut);
            s.Input.ReadOnly = true;
            s.Input.TabStop = false;
        }
        else
        {
            s.Input.Text = content;
            s.Input.GotFocus += delegate { s.Frame.Focused2 = true; };
            s.Input.LostFocus += delegate { s.Frame.Focused2 = false; };
            s.Frame.MouseDown += delegate { s.Input.Focus(); };
            s.Input.HandleCreated += delegate { Cue(s); };
        }
        s.Frame.Controls.Add(s.Input);
        s.Unit.AutoSize = false;
        s.Unit.UseMnemonic = false;
        s.Unit.ForeColor = t.Text2;
        s.Unit.TextAlign = ContentAlignment.MiddleLeft;
        s.Unit.Text = "초";
        s.Kind.SplitWidth = 18;
        s.Kind.Click += delegate { menuStep = s; typeMenu.Show(s.Kind, new Point(0, s.Kind.Height)); };
        s.Browse.Text = "찾아보기";
        s.Browse.Click += delegate { menuStep = s; browseMenu.Show(s.Browse, new Point(0, s.Browse.Height)); };
        s.Up.Glyph = Glyphs.Up;
        s.Down.Glyph = Glyphs.Down;
        s.Remove.Glyph = Glyphs.Cancel;
        s.Up.Click += delegate { MoveStep(s, -1); };
        s.Down.Click += delegate { MoveStep(s, 1); };
        s.Remove.Click += delegate { RemoveStep(s); };
        tips.SetToolTip(s.Kind, "동작 종류");
        tips.SetToolTip(s.Up, "위로");
        tips.SetToolTip(s.Down, "아래로");
        tips.SetToolTip(s.Remove, "단계 삭제");
        s.Row.Controls.AddRange(new Control[] { s.Kind, s.Frame, s.Unit, s.Browse, s.Up, s.Down, s.Remove });
        stepsPanel.Controls.Add(s.Row);
        steps.Add(s);
        if (!unknown) SetStepType(s, type);
        return s;
    }

    // 단계의 종류를 바꾼다(내용은 그대로 둔다). 텍스트는 여러 줄 칸(Enter는 줄바꿈), 단축키는 문법 툴팁.
    void SetStepType(Step s, string type)
    {
        s.Type = type;
        s.Kind.Text = StepNames[Array.IndexOf(StepTypes, type)];
        bool lines = type == "text";
        if (s.Input.Multiline != lines) s.Input.Multiline = lines;
        s.Input.AcceptsReturn = lines;
        tips.SetToolTip(s.Input, type == "keys" ? Hints[Hotkey] : null);
        Cue(s);
    }

    void ChangeStepType(Step s, string type)
    {
        if (s == null || s.Type == type) return;
        SetStepType(s, type);
        SetKind(kind);
        s.Input.Focus();
    }

    // 빈 한 줄 칸의 안내 글(EM_SETCUEBANNER). 여러 줄 칸에는 나오지 않는다.
    static void Cue(Step s)
    {
        if (!s.Input.IsHandleCreated || s.Input.Multiline) return;
        string cue = s.Type == "open" ? "경로 또는 URL" : s.Type == "keys" ? "예: ^c, %{F4}" : s.Type == "delay" ? "예: 0.5" : "";
        SendMessage(s.Input.Handle, 0x1501, IntPtr.Zero, cue);
    }

    void MoveStep(Step s, int delta)
    {
        int i = steps.IndexOf(s), j = i + delta;
        if (i < 0 || j < 0 || j >= steps.Count) return;
        steps[i] = steps[j];
        steps[j] = s;
        SetKind(kind);
    }

    void RemoveStep(Step s)
    {
        if (!steps.Remove(s)) return;
        s.Row.Dispose();
        SetKind(kind);
    }

    void ClearSteps()
    {
        foreach (Step s in steps) s.Row.Dispose();
        steps.Clear();
    }

    // 줄바꿈 정규화: 불러온 글자(\r\n, \n, \r이 섞여 있을 수 있음)는 TextBox용 \r\n으로, 저장은 \n으로.
    internal static string Crlf(string s) { return Regex.Replace(s ?? "", "\r\n|\r|\n", "\r\n"); }
    internal static string Lf(string s) { return Regex.Replace(s ?? "", "\r\n|\r", "\n"); }

    static void Place(Label l, ref int y, int w)
    {
        l.SetBounds(P, y, w, 18);
        y += 20;
    }

    // 여러 줄 안내 글: 글자가 잘리지 않게 높이를 재서 둔다.
    static void Wrap(Label l, ref int y, int w)
    {
        int h = TextRenderer.MeasureText(l.Text, l.Font, new Size(w - 8, 0), TextFormatFlags.WordBreak).Height + 2;
        l.SetBounds(P, y, w, h);
        y += h;
    }

    void Browse()
    {
        if (kind == Dir) BrowseFolder(targetBox);
        else BrowseFile(targetBox, kind == Prog);
    }

    void BrowseFolder(TextBox box)
    {
        string cur = Environment.ExpandEnvironmentVariables(box.Text.Trim());
        using (var d = new FolderBrowserDialog())
        {
            if (Directory.Exists(cur)) d.SelectedPath = cur;
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.SelectedPath;
        }
    }

    void BrowseFile(TextBox box, bool exe)
    {
        string cur = Environment.ExpandEnvironmentVariables(box.Text.Trim());
        using (var d = new OpenFileDialog())
        {
            d.Filter = exe ? "프로그램 (*.exe)|*.exe|모든 파일 (*.*)|*.*" : "모든 파일 (*.*)|*.*";
            if (File.Exists(cur)) { d.InitialDirectory = Path.GetDirectoryName(cur); d.FileName = Path.GetFileName(cur); }
            if (d.ShowDialog(this) == DialogResult.OK) box.Text = d.FileName;
        }
    }

    void Save()
    {
        string label = Lf(nameBox.Text).Trim();
        string target = kind == Typing ? Lf(textBox.Text) : kind == Hotkey ? targetBox.Text : targetBox.Text.Trim(), args = argsBox.Text.Trim();
        if (label == "") { Warn("이름을 입력하세요."); return; }
        if (label.Split('\n').Length > 2) { Warn("이름은 두 줄까지 쓸 수 있습니다."); return; }
        object[] acts = null;
        if (kind == Multi && (acts = BuildSteps()) == null) return;
        if (kind == Typing && target.Trim() == "") { Warn("보낼 글자를 입력하세요."); return; }
        if (kind != Multi && kind != Group && target.Trim() == "") { Warn("대상(" + TargetNames[kind] + ")을 입력하세요."); return; }
        if (kind == Web && !target.Contains("://")) target = "https://" + target;
        Result = def ?? new Dictionary<string, object>();
        if (kind != Multi && kind != Group && single != null) Result["actions"] = new object[] { single };
        Apply(Result, kind, label, target, args, acts);
        DialogResult = DialogResult.OK;
    }

    // 단계를 검사하고 동작 목록으로 만든다. 잘못된 단계가 있으면 몇 번째인지 알려 주고 null(아무것도 고치지 않음).
    // 같은 type으로 불러온 동작은 그 dict를 고쳐 써서 알 수 없는 키를 남기고, 알 수 없는 동작은 원래 값 그대로 둔다.
    object[] BuildSteps()
    {
        if (steps.Count == 0) { Warn("단계를 하나 이상 추가하세요."); return null; }
        var values = new string[steps.Count];
        var ms = new int[steps.Count];
        for (int i = 0; i < steps.Count; i++)
        {
            Step s = steps[i];
            if (s.Type == null) continue;
            string v = s.Type == "text" ? Lf(s.Input.Text) : s.Type == "keys" ? s.Input.Text : s.Input.Text.Trim();
            string where = (i + 1) + "번째 단계(" + StepNames[Array.IndexOf(StepTypes, s.Type)] + ")";
            if (v.Trim() == "") { StepWarn(s, where + "의 내용을 입력하세요."); return null; }
            if (s.Type == "delay")
            {
                double sec;
                if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out sec) || double.IsNaN(sec) || double.IsInfinity(sec))
                { StepWarn(s, where + ": 초 단위 숫자를 입력하세요. 예: 0.5"); return null; }
                if (sec > 60) { StepWarn(s, where + ": 60초 이하로 입력하세요."); return null; }
                ms[i] = (int)Math.Round(sec * 1000);
                if (ms[i] <= 0) { StepWarn(s, where + ": 0초보다 큰 값을 입력하세요."); return null; }
            }
            values[i] = v;
        }
        var acts = new object[steps.Count];
        for (int i = 0; i < steps.Count; i++)
        {
            Step s = steps[i];
            if (s.Type == null) { acts[i] = s.Orig; continue; }
            var a = s.Orig as Dictionary<string, object>;
            if (a == null || DeckForm.Str(a, "type") != s.Type)
            {
                a = new Dictionary<string, object>();
                a["type"] = s.Type;
            }
            if (s.Type == "open")
            {
                a["target"] = values[i];
                if (s.Args != null) a["args"] = s.Args;
                else a.Remove("args");
            }
            else if (s.Type == "delay") a["ms"] = ms[i];
            else a[s.Type] = values[i]; // keys, text
            acts[i] = a;
        }
        return acts;
    }

    void StepWarn(Step s, string msg)
    {
        Warn(msg);
        stepsPanel.ScrollControlIntoView(s.Row);
        s.Input.Focus();
    }

    void Warn(string msg) { MessageBox.Show(this, msg, DeckForm.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information); }

    // 기존 버튼을 열 때의 종류 판별. 동작이 1개(open, keys 또는 text)가 아니면 Multi(단계 목록으로 연다).
    internal static int Detect(Dictionary<string, object> def)
    {
        if (def.ContainsKey("buttons")) return Group;
        object raw;
        object[] acts = def.TryGetValue("actions", out raw) ? raw as object[] : null;
        var a = acts != null && acts.Length == 1 ? acts[0] as Dictionary<string, object> : null;
        if (a == null) return Multi;
        string type = DeckForm.Str(a, "type");
        if (type == "keys") return Hotkey;
        if (type == "text") return Typing;
        if (type != "open") return Multi;
        string target = DeckForm.Str(a, "target") ?? "";
        if (Regex.IsMatch(target, @"^https?://", RegexOptions.IgnoreCase)) return Web;
        if (Directory.Exists(Environment.ExpandEnvironmentVariables(target))) return Dir;
        if (target.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) return Prog;
        return Doc;
    }

    // 단축키 버튼 툴팁에 보일 종류 이름. Detect와 같은 판별이고, 파일은 확장자로 나눈다. 폴더 묶음은 null.
    internal static string KindLabel(Dictionary<string, object> def)
    {
        int k = Detect(def);
        if (k == Group) return null;
        if (k == Multi) return "여러 동작";
        if (k == Typing) return "텍스트";
        if (k != Doc) return KindNames[k];
        string target = DeckForm.Str((Dictionary<string, object>)((object[])def["actions"])[0], "target") ?? "";
        switch (Regex.Match(target, @"\.[^.\\/]*$").Value.ToLowerInvariant()) // Path.GetExtension은 따옴표 등이 있으면 예외를 낸다
        {
            case ".xlsx": case ".xls": case ".xlsm": case ".csv": return "엑셀";
            case ".docx": case ".doc": return "워드";
            case ".pptx": case ".ppt": return "PPT";
            case ".pdf": return "PDF";
            case ".hwp": case ".hwpx": return "한글";
            default: return "파일";
        }
    }

    // 화면의 값을 기존 형식으로 def에 쓴다. 기존 동작의 다른 키와 버튼의 알 수 없는 키는 그대로 둔다.
    // 여러 동작은 BuildSteps가 만든 actions를 그대로 넣는다.
    internal static void Apply(Dictionary<string, object> def, int kind, string label, string target, string args, object[] actions = null)
    {
        def["label"] = label;
        if (kind == Group)
        {
            def.Remove("actions");
            if (!def.ContainsKey("buttons")) def["buttons"] = new List<object>();
            return;
        }
        def.Remove("buttons");
        if (kind == Multi)
        {
            if (actions != null) def["actions"] = actions;
            return;
        }
        string type = kind == Hotkey ? "keys" : kind == Typing ? "text" : "open";
        object raw;
        object[] acts = def.TryGetValue("actions", out raw) ? raw as object[] : null;
        var a = acts != null && acts.Length == 1 ? acts[0] as Dictionary<string, object> : null;
        if (a == null || DeckForm.Str(a, "type") != type)
        {
            a = new Dictionary<string, object>();
            a["type"] = type;
        }
        if (kind == Hotkey) a["keys"] = target;
        else if (kind == Typing) a["text"] = target;
        else
        {
            a["target"] = target;
            if (kind == Prog && args != "") a["args"] = args;
            else a.Remove("args");
        }
        def["actions"] = new object[] { a };
    }
}

// 테마 색 선택 대화상자: 안내 글 + 오른쪽에 버튼들. 누른 버튼의 번호를 돌려주고, Esc·닫기는 마지막 버튼(취소)으로 본다.
class ChoiceForm : Form
{
    const int W = 320, P = 12, gap = 6;
    public int Choice;
    internal readonly DeckButton[] Buttons;

    public ChoiceForm(string text, params string[] buttons)
    {
        Theme t = Theme.Cur;
        Text = DeckForm.AppName;
        Font = Fonts.Ui;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        BackColor = t.Bg;
        Choice = buttons.Length - 1;
        var message = new Label { AutoSize = false, UseMnemonic = false, BackColor = t.Bg, ForeColor = t.Text, Text = text };
        int h = TextRenderer.MeasureText(text, Fonts.Ui, new Size(W - 2 * P, 0), TextFormatFlags.WordBreak).Height + 4;
        message.SetBounds(P, P, W - 2 * P, h);
        Controls.Add(message);
        Buttons = new DeckButton[buttons.Length];
        int x = W - P, y = P + h + 16;
        for (int i = buttons.Length - 1; i >= 0; i--)
        {
            int k = i;
            var b = Buttons[i] = new DeckButton();
            b.Text = buttons[i];
            int bw = Math.Max(64, TextRenderer.MeasureText(buttons[i], Fonts.Ui).Width + 20);
            x -= bw;
            b.SetBounds(x, y, bw, 28);
            x -= gap;
            b.Click += delegate { Choice = k; DialogResult = DialogResult.OK; };
            Controls.Add(b);
        }
        ClientSize = new Size(W, y + 28 + P);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DeckForm.PaintCaption(Handle);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; }
        base.OnKeyDown(e);
    }

    public static int Ask(IWin32Window owner, string text, params string[] buttons)
    {
        using (var f = new ChoiceForm(text, buttons))
            return f.ShowDialog(owner) == DialogResult.OK ? f.Choice : buttons.Length - 1;
    }
}

// 회의 알림 창: 작은 제목 "회의 알림", 큰 글씨 "14:00 주간 회의", 보조 글씨 "20분 뒤 시작", 맨 아래 작은 안내 "알림창을 클릭하면 닫힙니다".
// 맨 위(TopMost)에 뜨지만 덱처럼 포커스를 가져가지 않고(WS_EX_NOACTIVATE, ShowWithoutActivation), 작업 표시줄에 나오지 않는다.
// 창 어디를 눌러도 닫힌다. 시작 시각이 되면 "시작 시각이 됐습니다"로 바꾸고 안내는 지우며(창 높이는 그대로) 5초 뒤 저절로 닫힌다.
class AlertForm : Form
{
    const int W = 280, P = 12, TitleH = 16, BigTop = P + TitleH + 4, BigH = 24, SubTop = BigTop + BigH + 2, SubH = 18, HintTop = SubTop + SubH + 4, HintH = 16;
    const TextFormatFlags Flags = TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
    internal const string Hint = "알림창을 클릭하면 닫힙니다", Started = "시작 시각이 됐습니다";
    internal readonly string Meeting;
    readonly DateTime start;
    internal string Remaining;
    bool dwmFrame;
    // 덱의 30초 확인을 기다리지 않게, 다음 시각(시작 시각, 시작 5초 뒤)에 맞춰 깨어난다.
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

    public AlertForm(string text, DateTime start, DateTime now)
    {
        Meeting = text;
        this.start = start;
        Text = "회의 알림";
        Font = Fonts.Ui;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Theme.Cur.Bg;
        ClientSize = new Size(W, HintTop + HintH + P);
        timer.Tick += delegate { UpdateRemaining(DeckForm.Now()); };
        UpdateRemaining(now);
    }

    // 남은 분(올림). 덱이 30초마다, 이 창의 타이머가 시작 시각과 시작 5초 뒤에 다시 부른다. 시작 5초 뒤가 지났으면 닫는다.
    internal void UpdateRemaining(DateTime now)
    {
        DateTime end = start.AddSeconds(5);
        if (now >= end) { timer.Stop(); if (IsHandleCreated) Close(); return; }
        int min = (int)Math.Ceiling((start - now).TotalMinutes);
        string s = min > 0 ? min + "분 뒤 시작" : Started;
        if (s != Remaining) { Remaining = s; Invalidate(); }
        timer.Interval = (int)Math.Max(1, Math.Min(60000, Math.Ceiling(((now < start ? start : end) - now).TotalMilliseconds))); // 길어도 1분마다(시계 변경 대비)
        timer.Start();
    }

    // 창 어디(제목, 내용, 안내, 빈 곳)를 눌러도 닫는다.
    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button == MouseButtons.Left) Close();
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        timer.Dispose();
        base.OnFormClosed(e);
    }

    protected override CreateParams CreateParams
    {
        get { CreateParams cp = base.CreateParams; cp.ExStyle |= 0x08000000 | 0x80; return cp; } // WS_EX_NOACTIVATE | WS_EX_TOOLWINDOW
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int round = 2; // DWMWCP_ROUND
        bool corner = DwmSetWindowAttribute(Handle, 33, ref round, 4) == 0;
        dwmFrame = DeckForm.PaintCaption(Handle) && corner;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Theme t = Theme.Cur;
        Graphics g = e.Graphics;
        TextRenderer.DrawText(g, "회의 알림", Fonts.Small, new Rectangle(P, P, W - 2 * P, TitleH), t.Accent, Flags);
        TextRenderer.DrawText(g, Meeting, Fonts.Alert, new Rectangle(P, BigTop, W - 2 * P, BigH), t.Text, Flags);
        TextRenderer.DrawText(g, Remaining, Fonts.Small, new Rectangle(P, SubTop, W - 2 * P, SubH), t.Text2, Flags);
        if (Remaining != Started) TextRenderer.DrawText(g, Hint, Fonts.Small, new Rectangle(P, HintTop, W - 2 * P, HintH), t.Text3, Flags);
        if (!dwmFrame) using (var p = new Pen(t.Frame)) g.DrawRectangle(p, 0, 0, ClientSize.Width - 1, ClientSize.Height - 1);
    }
}

// 종료일 고르기: 달력(월 보기) + 안내 + [확인][취소]. 시작일(min)보다 앞 날짜로 [확인]하면 안내를 경고색으로 바꾸고 닫지 않는다.
class DateForm : Form
{
    const int W = 300, P = 12, gap = 6;
    readonly DateTime min;
    readonly string info;
    internal readonly CalendarView Calendar = new CalendarView();
    readonly Label hint = new Label();
    internal readonly DeckButton Ok = new DeckButton(), Cancel = new DeckButton();
    public DateTime Date { get { return Calendar.SelectedDate; } }

    public DateForm(DateTime initial, DateTime min)
    {
        Theme t = Theme.Cur;
        this.min = min;
        Text = "종료일 설정";
        Font = Fonts.Ui;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        BackColor = t.Bg;
        Calendar.Today = DeckForm.Now().Date;
        Calendar.MonthView = true;
        Calendar.SelectedDate = initial;
        Calendar.ViewChanged += delegate { LayoutAll(); };
        Calendar.DateChanged += delegate { hint.Text = info; hint.ForeColor = t.Text2; };
        info = "시작일: " + min.Month + "월 " + min.Day + "일\n고른 날짜까지 반복합니다(그날 포함).";
        hint.AutoSize = false;
        hint.UseMnemonic = false;
        hint.BackColor = t.Bg;
        hint.ForeColor = t.Text2;
        hint.Font = Fonts.Small;
        hint.Text = info;
        Ok.Text = "확인";
        Ok.Primary = true;
        Cancel.Text = "취소";
        Ok.Click += delegate { Confirm(); };
        Cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
        Controls.AddRange(new Control[] { Calendar, hint, Ok, Cancel });
        LayoutAll();
    }

    void LayoutAll()
    {
        int w = W - 2 * P;
        Calendar.SetBounds(P, P, w, Calendar.PreferredHeight);
        int h = TextRenderer.MeasureText(info, Fonts.Small, new Size(w, 0), TextFormatFlags.WordBreak).Height + 2;
        hint.SetBounds(P, Calendar.Bottom + 8, w, h);
        int y = hint.Bottom + 12;
        Cancel.SetBounds(P + w - 64, y, 64, 28);
        Ok.SetBounds(Cancel.Left - gap - 64, y, 64, 28);
        ClientSize = new Size(W, y + 28 + P);
    }

    internal void Confirm()
    {
        if (Date < min)
        {
            hint.Text = "시작일(" + min.Month + "월 " + min.Day + "일)보다 앞 날짜는 고를 수 없습니다.";
            hint.ForeColor = Theme.Cur.Danger;
            return;
        }
        DialogResult = DialogResult.OK;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DeckForm.PaintCaption(Handle);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; }
        else if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Confirm(); }
        base.OnKeyDown(e);
    }
}

// 회의 일정 붙여넣기의 해석 결과. Time은 "HH:mm"(못 찾으면 null), Place는 없으면 "".
class Meeting
{
    public DateTime Date;
    public bool HasDate;
    public string Time, Title = "회의", Place = "";
    public readonly List<string> Notes = new List<string>(); // 해석 안내(요일 불일치, 날짜 못 찾음). 붙여넣기 창은 요일 불일치만 결과 줄에 짧게 보인다
}

// 메일 알림·메신저에서 복사한 글에서 날짜·시간·제목·장소를 규칙으로만 찾는다(외부 서비스·인터넷 없음).
// 찾은 조각은 같은 길이의 Mask 글자로 덮어서 다음 단계(시간 → 장소 → 제목)에 다시 걸리지 않게 한다.
static class MeetingParser
{
    const char Mask = '\u0001';
    const string DayChars = "일월화수목금토"; // DayOfWeek 순서
    // 메신저 줄 머리 "이름 (18:04:05) : " / "이름 (18:04) : ". 이 시각은 회의 시간으로 쓰지 않는다.
    static readonly Regex Head = new Regex(@"^[^\n:]{1,20}?\s*\(\s*(?:오전|오후)?\s*\d{1,2}:\d{2}(?::\d{2})?\s*\)\s*:\s*");
    static readonly Regex Banner = new Regex(@"^\s*\[[^\]\n]{2,}\]\s*"); // 첫 줄 맨 앞의 [회의 참석 요청 알림]
    static readonly Regex Stamp = new Regex(@"(?<![\d:])\d{1,2}:\d{2}:\d{2}(?![\d:])"); // 초가 있는 시각은 타임스탬프
    static readonly Regex FullDate = new Regex(@"(?<!\d)(\d{4})([-./])(\d{1,2})\2(\d{1,2})(?!\d)");
    static readonly Regex KorFullDate = new Regex(@"(?<!\d)(\d{4})\s*년\s*(\d{1,2})\s*월\s*(\d{1,2})\s*일");
    static readonly Regex ShortDate = new Regex(@"(?<![\d/.])(\d{1,2})/(\d{1,2})(?![\d/])");
    static readonly Regex KorDate = new Regex(@"(?<!\d)(\d{1,2})\s*월\s*(\d{1,2})\s*일");
    static readonly Regex Relative = new Regex(@"오늘|내일|모레");
    static readonly Regex WeekRel = new Regex(@"(이번\s*주|금주|다음\s*주|담주|차주)\s*(?:의\s*)?([일월화수목금토])(?:요일|(?![가-힣]))");
    static readonly Regex Weekday = new Regex(@"(?<![가-힣])([일월화수목금토])요일|[\[(]\s*([일월화수목금토])\s*[\])]");
    static readonly Regex Mark = new Regex(@"\G\s*(?:[\[(]\s*([일월화수목금토])(?:요일)?\s*[\])]|([일월화수목금토])요일)"); // 날짜 바로 뒤의 [금], (금), 금요일
    static readonly Regex ColonTime = new Regex(@"(?:(오전|오후|아침|낮|저녁|밤)\s*)?(?<![\d:])(\d{1,2}):(\d{2})(?![\d:])");
    // 시 앞은 숫자(2시) 또는 한글 수사(두시, 두 시). 수사는 앞에 한글이 붙으면 안 되고(오전·오후 등은 허용), 시 뒤에 한글이 붙으면 아래 조사만 허용(한시적, 세시봉 제외). 가·도도 허용하므로 "한시가 급하다" 같은 관용구는 시각으로 읽는다(사용자 결정).
    // [반]도 뒤에 조사(반에, 반까지)가 붙을 수 있다.
    const string Josa = "(?:(?:에서|에는|에|엔|부터|까지|쯤|즈음|경|께|정각|으로|로|이후|이전|전|후|예요|에요|요|은|는|가|도){1,2})?(?![가-힣])";
    static readonly Regex HourTime = new Regex(@"(?:(오전|오후|아침|낮|저녁|밤)\s*)?(?:(?<![\d:])(\d{1,2})|(?<=^|[^가-힣]|오전|오후|아침|낮|저녁|밤)(?<kor>열한|열두|다섯|여섯|일곱|여덟|아홉|한|두|세|네|열))\s*시(?!간)(?(kor)(?=\s|반|" + Josa + @"))(?:\s*(반)(?=" + Josa + @")|\s*(\d{1,2})\s*분)?");
    static readonly Regex Room = new Regex(@"(?<![\dA-Za-z\-:./])(\d{3,4}(?:-\d{1,3})?)(호)?(?![\d\-:/]|\.\d)");
    static readonly Regex Hall = new Regex(@"(?:\d{1,2}\s*층\s*)?[가-힣A-Za-z0-9]*회의실");
    static readonly Regex Chunk = new Regex(@"\([^()\n]*\)|\[[^\[\]\n]*\]");
    static readonly Regex Particle = new Regex(@"(?<=^|\s)(?:에서|에는|에|부터|까지|~|-)(?=\s|$)");
    // 남은 제목이 일정 문장(예약했습니다, 괜찮으세요 등)이면 기본값 "회의"를 쓴다.
    static readonly Regex Sentence = new Regex(@"(니다|니까|세요|해요|어요|아요|에요|예요|이요|나요|까요|래요|게요|네요|죠)[\s~!.?^]*$|\?");
    static readonly char[] TrimChars = " -–—:·,.|/~!?*#@<>\"'_=+()[]".ToCharArray();

    public static Meeting Parse(string text, DateTime today, DateTime fallback)
    {
        today = today.Date;
        var m = new Meeting { Date = fallback.Date };
        bool messenger = false;
        var lines = new List<string>();
        foreach (string raw in (text ?? "").Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            string l = raw.Replace('\t', ' ').Replace(' ', ' ').Trim();
            Match h = Head.Match(l);
            if (h.Success) { messenger = true; l = l.Substring(h.Length).Trim(); }
            if (lines.Count == 0) l = Banner.Replace(l, "");
            if (l.Length > 0) lines.Add(l);
        }
        char[] w = string.Join("\n", lines.ToArray()).ToCharArray();
        foreach (Match x in Stamp.Matches(new string(w))) Hide(w, x);

        // 날짜: 글에서 가장 앞에 나온 것. 다른 날짜 표현도 제목에 남지 않게 모두 덮는다.
        string s = new string(w);
        Match best = null;
        bool numeric = false;
        var found = new List<Match>();
        Action<Match, DateTime, bool> offer = delegate (Match x, DateTime d, bool num)
        {
            found.Add(x);
            if (best == null || x.Index < best.Index) { best = x; m.Date = d; numeric = num; }
        };
        DateTime day;
        foreach (Match x in FullDate.Matches(s)) if (Make(N(x, 1), N(x, 3), N(x, 4), out day)) offer(x, day, true);
        foreach (Match x in KorFullDate.Matches(s)) if (Make(N(x, 1), N(x, 2), N(x, 3), out day)) offer(x, day, true);
        foreach (Match x in ShortDate.Matches(s)) if (NoYear(today, N(x, 1), N(x, 2), out day)) offer(x, day, true);
        foreach (Match x in KorDate.Matches(s)) if (NoYear(today, N(x, 1), N(x, 2), out day)) offer(x, day, true);
        foreach (Match x in Relative.Matches(s)) offer(x, today.AddDays(x.Value == "오늘" ? 0 : x.Value == "내일" ? 1 : 2), false);
        foreach (Match x in WeekRel.Matches(s))
        {
            int dow = DayChars.IndexOf(x.Groups[2].Value[0]);
            bool next = !(x.Groups[1].Value.StartsWith("이번") || x.Groups[1].Value == "금주");
            // 다음주·차주: 월요일 시작 주의 이번 주 그 요일 + 7일. 이번주·금주: 아직 지나지 않은 그 요일(오늘이면 오늘)
            offer(x, next ? today.AddDays(-(((int)today.DayOfWeek + 6) % 7) + (dow + 6) % 7 + 7) : Upcoming(today, dow), false);
        }
        foreach (Match x in Weekday.Matches(s))
            offer(x, Upcoming(today, DayChars.IndexOf((x.Groups[1].Success ? x.Groups[1] : x.Groups[2]).Value[0])), false);
        if (best != null)
        {
            m.HasDate = true;
            if (numeric)
            {
                Match mk = Mark.Match(s, best.Index + best.Length);
                if (mk.Success)
                {
                    Hide(w, mk);
                    int dow = DayChars.IndexOf((mk.Groups[1].Success ? mk.Groups[1] : mk.Groups[2]).Value[0]);
                    if (dow != (int)m.Date.DayOfWeek)
                        m.Notes.Add(m.Date.Month + "월 " + m.Date.Day + "일은 " + DayChars[(int)m.Date.DayOfWeek] + "요일입니다(글에는 " + DayChars[dow] + "). 날짜를 따랐습니다");
                }
            }
            foreach (Match x in found) Hide(w, x);
        }
        else m.Notes.Add("날짜를 찾지 못해 선택한 날짜(" + m.Date.Month + "월 " + m.Date.Day + "일)를 씁니다");

        // 시간: 가장 앞에 나온 것. 다른 시간 표현(예: ~15:00)도 덮는다.
        s = new string(w);
        int first = -1;
        var times = new List<Match>();
        foreach (Regex r in new[] { ColonTime, HourTime })
            foreach (Match x in r.Matches(s))
            {
                int hour, minute;
                if (!TimeOf(x, r == ColonTime, out hour, out minute)) continue;
                times.Add(x);
                if (first < 0 || x.Index < first) { first = x.Index; m.Time = hour.ToString("00") + ":" + minute.ToString("00"); }
            }
        foreach (Match x in times) Hide(w, x);

        // 장소: 방 번호(702-1, 603호) → 없으면 "7층 대회의실"처럼 회의실 이름.
        s = new string(w);
        string room = null, hall = null;
        foreach (Match x in Room.Matches(s))
        {
            string num = x.Groups[1].Value;
            bool ho = x.Groups[2].Success;
            int end = x.Index + x.Length;
            if (!ho && end < s.Length && s[end] >= '가' && s[end] <= '힣') continue; // 1000원, 2026년 같은 숫자
            if (!ho && num.Length == 4 && (num.StartsWith("19") || num.StartsWith("20"))) continue; // 연도
            if (room == null) room = num + "호";
            Hide(w, x);
        }
        foreach (Match x in Hall.Matches(s))
        {
            if (x.Value == "회의실") continue; // "회의실 예약"처럼 이름 없는 회의실은 장소로 보지 않는다
            if (hall == null) hall = Regex.Replace(x.Value, @"\s+", " ");
            Hide(w, x);
        }
        m.Place = room ?? hall ?? "";

        // 제목: 메신저 글이 아니면 첫 줄에서 덮은 조각과 괄호 덩어리를 지우고 남은 글자.
        if (!messenger && w.Length > 0)
        {
            string t = new string(w).Split('\n')[0].Replace(Mask, ' '), prev;
            do { prev = t; t = Chunk.Replace(t, " "); } while (t != prev);
            t = Particle.Replace(t, " ");
            t = Regex.Replace(t, @"\s+", " ").Trim(TrimChars);
            if (t.Length > 0 && !Sentence.IsMatch(t)) m.Title = t;
        }
        return m;
    }

    // 저장 형식: "14:00 제목 (장소)". 시간이 없으면 "제목 (장소)", 장소가 없으면 괄호 없이.
    public static string Compose(string time, string title, string place)
    {
        string s = string.IsNullOrEmpty(time) ? title : time + " " + title;
        return string.IsNullOrEmpty(place) ? s : s + " (" + place + ")";
    }

    static void Hide(char[] w, Match x) { for (int i = x.Index; i < x.Index + x.Length; i++) if (w[i] != '\n') w[i] = Mask; }
    static int N(Match x, int g) { return int.Parse(x.Groups[g].Value); }
    static DateTime Upcoming(DateTime today, int dow) { return today.AddDays((dow - (int)today.DayOfWeek + 7) % 7); }

    static bool Make(int y, int mo, int d, out DateTime day)
    {
        day = DateTime.MinValue;
        if (y < 1 || mo < 1 || mo > 12 || d < 1 || d > DateTime.DaysInMonth(y, mo)) return false;
        day = new DateTime(y, mo, d);
        return true;
    }

    // 연도가 없으면 올해. 그 날짜가 60일 넘게 지났으면 내년.
    static bool NoYear(DateTime today, int mo, int d, out DateTime day)
    {
        if (!Make(today.Year, mo, d, out day)) return Make(today.Year + 1, mo, d, out day); // 2/29
        if (day < today.AddDays(-60)) return Make(today.Year + 1, mo, d, out day);
        return true;
    }

    // 오전/오후 표시가 없으면 1~6시는 오후, 7~11시는 오전, 12시는 정오. 09:00처럼 앞에 0을 쓴 두 자리는 그대로(24시간 표기).
    static bool TimeOf(Match x, bool colon, out int hour, out int minute)
    {
        string ampm = x.Groups[1].Value, raw = x.Groups[2].Value;
        hour = x.Groups[2].Success ? int.Parse(raw) : KorHour(x.Groups["kor"].Value);
        minute = colon ? N(x, 3) : x.Groups[3].Success ? 30 : x.Groups[4].Success ? N(x, 4) : 0;
        switch (ampm)
        {
            case "오전": case "아침": if (hour == 12) hour = 0; break;
            case "오후": case "저녁": case "밤": if (hour < 12) hour += 12; break;
            case "낮": if (hour >= 1 && hour <= 6) hour += 12; break;
            default: if (!(raw.Length == 2 && raw[0] == '0') && hour >= 1 && hour <= 6) hour += 12; break;
        }
        return hour <= 23 && minute <= 59;
    }

    // 한글 수사 시각: 한(1) ~ 열두(12)
    static int KorHour(string s) { return Array.IndexOf(new[] { "한", "두", "세", "네", "다섯", "여섯", "일곱", "여덟", "아홉", "열", "열한", "열두" }, s) + 1; }
}

// 회의 일정 붙여넣기 창(테마 대화상자, 너비 360): 여러 줄 칸 하나(약 6줄, 스크롤) / 해석 결과 한 줄 / [저장] [취소].
// 처음에는 클립보드 글자를 채우고 커서를 끝에 둔다(비어 있어도 안내 글은 없음).
// 글자를 바꿀 때마다 MeetingParser로 다시 해석해서 결과 줄을 고친다. 해석할 내용이 없으면 [저장]을 끈다.
// Enter는 줄바꿈, Ctrl+Enter는 저장, Esc는 취소.
class PasteForm : Form
{
    const int W = 360, P = 12, gap = 6, Lines = 6;
    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string app, string idList);
    readonly DateTime today, fallback;
    readonly Func<DateTime, bool> isHoliday;
    internal readonly CueTextBox Body = new CueTextBox();
    readonly Box bodyFrame = new Box(Box.Input);
    internal readonly Label Preview = new Label();
    internal readonly DeckButton Save = new DeckButton(), Cancel = new DeckButton();
    readonly ToolTip tips = new ToolTip();
    Meeting meeting;
    public DateTime Date;
    public string Result;

    public PasteForm(string text, DateTime today, DateTime fallback, Func<DateTime, bool> isHoliday)
    {
        Theme t = Theme.Cur;
        this.today = today;
        this.fallback = fallback;
        this.isHoliday = isHoliday;
        Text = "회의 일정 붙여넣기";
        Font = Fonts.Ui;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        KeyPreview = true;
        BackColor = t.Bg;
        Body.Multiline = Body.AcceptsReturn = true;
        Body.ScrollBars = ScrollBars.Vertical;
        Body.BorderStyle = BorderStyle.None;
        Body.BackColor = bodyFrame.BackColor = t.Input;
        Body.ForeColor = t.Text;
        Body.HandleCreated += delegate { SetWindowTheme(Body.Handle, t.Dark ? "DarkMode_Explorer" : "Explorer", null); }; // 스크롤바 색(일정 목록과 같게)
        Body.GotFocus += delegate { bodyFrame.Focused2 = true; };
        Body.LostFocus += delegate { bodyFrame.Focused2 = false; };
        bodyFrame.MouseDown += delegate { Body.Focus(); };
        bodyFrame.Controls.Add(Body);
        Preview.AutoSize = false;
        Preview.UseMnemonic = false;
        Preview.AutoEllipsis = true;
        Preview.TextAlign = ContentAlignment.MiddleLeft;
        Preview.BackColor = t.Bg;
        Preview.ForeColor = t.Text;
        Save.Text = "저장";
        Save.Primary = true;
        tips.SetToolTip(Save, "저장 (Ctrl+Enter)");
        Cancel.Text = "취소";
        Save.Click += delegate { Confirm(); };
        Cancel.Click += delegate { DialogResult = DialogResult.Cancel; };
        Controls.AddRange(new Control[] { bodyFrame, Preview, Save, Cancel });

        // 메신저에서 복사한 글은 줄바꿈이 \n뿐일 수 있어서, 여러 줄 칸에 줄이 나뉘어 보이게 \r\n으로 맞춘다.
        text = text ?? "";
        Body.Text = text.Trim().Length == 0 ? "" : text.Replace("\r\n", "\n").Replace('\r', '\n').Replace("\n", "\r\n");
        Body.TextChanged += delegate { UpdatePreview(); };
        int w = W - 2 * P, h = Body.Font.Height * Lines + 12;
        bodyFrame.SetBounds(P, P, w, h);
        Body.SetBounds(8, 6, w - 12, h - 12);
        Preview.SetBounds(P, bodyFrame.Bottom + 8, w, 20);
        int y = Preview.Bottom + 12;
        Cancel.SetBounds(P + w - 64, y, 64, 28);
        Save.SetBounds(Cancel.Left - gap - 64, y, 64, 28);
        ClientSize = new Size(W, y + 28 + P);
        ActiveControl = Body;
        UpdatePreview();
    }

    // 결과 줄: "→ 10월 2일(금) 14:00 MPIS 회의 (702-1호)". 날짜를 못 찾았으면 날짜 뒤에 "(선택한 날짜)",
    // 휴일이면 "· 휴일이라 알림 없음", 글의 요일이 날짜와 다르면 "· 요일이 글과 다름". 한 줄을 넘으면 뒤의 안내는 남기고
    // 그 앞의 내용을 …로 줄인다(툴팁에 전체).
    internal void UpdatePreview()
    {
        bool any = Body.Text.Trim().Length > 0;
        Save.Enabled = any;
        if (!any) { meeting = null; Preview.Text = ""; tips.SetToolTip(Preview, null); return; }
        Meeting m = meeting = MeetingParser.Parse(Body.Text, today, fallback);
        DateTime d = m.Date;
        string s = "→ " + d.Month + "월 " + d.Day + "일(" + CalendarView.DayNames[(int)d.DayOfWeek] + ")" + (m.HasDate ? "" : " (선택한 날짜)")
            + " " + MeetingParser.Compose(m.Time, m.Title, m.Place), note = "";
        if (isHoliday(d)) note += " · 휴일이라 알림 없음";
        if (m.HasDate && m.Notes.Count > 0) note += " · 요일이 글과 다름";
        tips.SetToolTip(Preview, s + note);
        int width = Preview.Width - 4;
        if (TextRenderer.MeasureText(s + note, Preview.Font).Width > width)
        {
            int n = s.Length;
            while (n > 2 && TextRenderer.MeasureText(s.Substring(0, n) + "…" + note, Preview.Font).Width > width) n--;
            s = s.Substring(0, n).TrimEnd() + "…";
        }
        Preview.Text = s + note;
    }

    // 결과 줄 그대로 저장한다. 해석할 내용이 없으면 닫지 않는다.
    internal void Confirm()
    {
        if (meeting == null) return;
        Date = meeting.Date;
        Result = MeetingParser.Compose(meeting.Time, meeting.Title, meeting.Place);
        DialogResult = DialogResult.OK;
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Body.Focus();
        Body.Select(Body.TextLength, 0);
        Body.ScrollToCaret();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        DeckForm.PaintCaption(Handle);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; DialogResult = DialogResult.Cancel; }
        else if (e.KeyCode == Keys.Enter && e.Control) { e.SuppressKeyPress = true; Confirm(); }
        base.OnKeyDown(e);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) tips.Dispose();
        base.Dispose(disposing);
    }
}

// 더블클릭하면 단어 대신 전체를 고른다(WM_LBUTTONDBLCLK를 기본 처리에 넘기지 않아 단어 선택이 덮어쓰지 않음).
class CueTextBox : TextBox
{
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x203) { SelectAll(); return; } // WM_LBUTTONDBLCLK
        base.WndProc(ref m);
    }
}
