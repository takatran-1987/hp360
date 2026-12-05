using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal sealed class WinDesk : Form
{
    private const string Origin = "https://laptop.hoangphat360.vn";
    private const string AppVersion = "4.0.2";
    private static readonly Color CanvasColor = Color.FromArgb(15, 17, 26);
    private static readonly Color SurfaceColor = Color.FromArgb(28, 31, 44);
    private static readonly Color ControlColor = Color.FromArgb(42, 46, 62);
    private static readonly Color TextColor = Color.FromArgb(245, 246, 252);
    private static readonly Color SecondaryTextColor = Color.FromArgb(186, 193, 214);
    private static readonly Color AccentColor = Color.FromArgb(89, 64, 194);
    private readonly Label status = new Label { Dock = DockStyle.Bottom, Height = 32, Padding = new Padding(18, 5, 0, 0) };
    private readonly TableLayoutPanel cards = new SmoothGrid { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top };
    private readonly Button refresh = new Button { Text = "Làm mới", AutoSize = true };
    private readonly Button update = new Button { Text = "Cập nhật app", AutoSize = true };
    private readonly Button copy = new Button { Text = "Sao chép", AutoSize = true, Enabled = false };
    private readonly Button showcase = new Button { Text = "Trình chiếu", AutoSize = true, Enabled = false };
    private readonly AppFonts appFonts = new AppFonts();
    private readonly ToolTip detailsTip = new ToolTip { InitialDelay = 400, AutoPopDelay = 12000, ShowAlways = true };
    private readonly TableLayoutPanel overviewCards = new SmoothGrid { ColumnCount = 2, AutoSize = true, Dock = DockStyle.Top };
    private readonly Label overviewStatus = new Label { Dock = DockStyle.Top, Height = 40, TextAlign = ContentAlignment.MiddleLeft,
        Padding = new Padding(5, 0, 5, 0), AutoEllipsis = true };
    private readonly Label[] metricSpecs = new Label[3];
    private readonly Label[] metricNotes = new Label[3];
    private readonly Label osFacts = new Label { Dock = DockStyle.Right, Width = 245, TextAlign = ContentAlignment.MiddleRight, AutoEllipsis = true };
    private readonly Label[] metricValues = new Label[3];
    private readonly MetricMeter[] metricBars = new MetricMeter[3];
    private readonly Label deviceName = new Label { Dock = DockStyle.Top, Height = 28, AutoEllipsis = true };
    private readonly Label deviceDetails = new Label { Dock = DockStyle.Fill, AutoEllipsis = true };
    private readonly Label batteryText = new Label { Dock = DockStyle.Fill, Padding = new Padding(16, 8, 4, 6) };
    private readonly BatteryRing batteryRing = new BatteryRing { Dock = DockStyle.Left, Width = 132 };
    private readonly Panel screenCards = new SmoothPanel { Dock = DockStyle.Top, AutoSize = true };
    private string report;
    private string lastReading = "";
    private string driverSummary = "Đang quét lỗi driver…";
    private readonly FlowLayoutPanel healthBadges = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(0, 2, 0, 8), BackColor = Color.Transparent };
    private readonly Label storageHealthText = new Label { Dock = DockStyle.Top, AutoSize = true, MaximumSize = new Size(920, 0), ForeColor = TextColor, BackColor = Color.Transparent, Padding = new Padding(14, 10, 14, 10), Text = "Đang đọc sức khỏe ổ cứng…" };
    private TextBox testerNameBox;
    private TextBox conditionNoteBox;
    private Label driverLabel;
    private CancellationTokenSource stressCts;
    private HardwareTester.StorageHealthInfo lastStorage = new HardwareTester.StorageHealthInfo { Summary = "Ổ cứng: Đang đọc", Details = "Đang đọc sức khỏe ổ cứng…", Level = 0 };
    private string lastSerial = "";
    private string lastCpu = "";
    private string lastRam = "";
    private string lastGpu = "";
    private string lastScreen = "";
    private string lastBattery = "";
    private string lastCpuTitle = "", lastCpuSub = "", lastRamTitle = "", lastRamSub = "", lastDiskTitle = "", lastDiskSub = "", lastGpuTitle = "", lastGpuSub = "", lastScreenTitle = "", lastScreenSub = "", lastBatTitle = "", lastBatSub = "";
    private int lastBatLevel = 0;
    private int lastDriverErrors = 0;
    private int? lastBatPct;
    private readonly System.Windows.Forms.Timer clockTimer = new System.Windows.Forms.Timer { Interval = 15000 };
    private readonly HardwareTester.LiquidGlassCard[] glassCards = new[]
    {
        new HardwareTester.LiquidGlassCard("CPU", Color.FromArgb(66, 56, 98), Color.FromArgb(132, 72, 235), Color.FromArgb(140, 182, 148, 255), 0),
        new HardwareTester.LiquidGlassCard("RAM", Color.FromArgb(52, 72, 108), Color.FromArgb(44, 106, 232), Color.FromArgb(140, 130, 178, 255), 1),
        new HardwareTester.LiquidGlassCard("Ổ CỨNG", Color.FromArgb(54, 82, 94), Color.FromArgb(16, 162, 190), Color.FromArgb(140, 103, 232, 249), 2),
        new HardwareTester.LiquidGlassCard("MÀN HÌNH", Color.FromArgb(92, 60, 74), Color.FromArgb(218, 72, 104), Color.FromArgb(140, 253, 164, 175), 3),
        new HardwareTester.LiquidGlassCard("PIN", Color.FromArgb(104, 128, 142), Color.FromArgb(20, 212, 228), Color.FromArgb(190, 135, 246, 255), 4, true),
        new HardwareTester.LiquidGlassCard("GPU", Color.FromArgb(50, 80, 70), Color.FromArgb(22, 172, 108), Color.FromArgb(140, 110, 231, 183), 5)
    };
    private List<KeyValuePair<string, int>> lastBadges = new List<KeyValuePair<string, int>>();
    private readonly Dictionary<string, string> testChecklist = new Dictionary<string, string>
    {
        { "Màn hình", "Chưa test" },
        { "Bàn phím", "Chưa test" },
        { "Loa", "Chưa test" },
        { "Mic & Webcam", "Chưa test" },
        { "Cổng kết nối & Wi-Fi", "Chưa test" },
        { "Ngoại hình", "Chưa test" }
    };

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x02000000;
            return cp;
        }
    }

    [STAThread]
    private static void Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(true);
        if (args != null && args.Contains("--legacy"))
        {
            Application.Run(new WinDesk());
            return;
        }
        LiquidShell.Run(AppVersion, CollectSnapshotJson, ToggleStressApi, CheckUpdateApi);
    }

    private WinDesk()
    {
        DoubleBuffered = true;
        Text = "Tổng quan hệ thống · " + AppVersion;
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
        Font = appFonts.Create();
        Disposed += (sender, args) =>
        {
            clockTimer.Stop();
            clockTimer.Dispose();
            detailsTip.Dispose();
            Font.Dispose();
            if (stressCts != null) { stressCts.Cancel(); stressCts.Dispose(); stressCts = null; }
            HardwareTester.StopSpeakerTone();
            appFonts.Dispose();
        };
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1260, 760);
        MinimumSize = new Size(860, 540);
        BackColor = CanvasColor;
        ForeColor = TextColor;
        status.ForeColor = SecondaryTextColor;
        status.BackColor = SurfaceColor;

        var header = new Panel { Dock = DockStyle.Top, Height = 88, BackColor = Color.Transparent, Padding = new Padding(24, 14, 20, 6) };
        var clockLabel = new Label
        {
            Text = DateTime.Now.ToString("HH:mm"),
            Dock = DockStyle.Left,
            Width = 118,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font(Font.FontFamily, 26, FontStyle.Regular)
        };
        var divider = new Panel { Dock = DockStyle.Left, Width = 1, Margin = new Padding(4, 12, 14, 12), BackColor = Color.FromArgb(75, 255, 255, 255) };
        var heading = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 10, 0, 0), BackColor = Color.Transparent };
        var dateLabel = new Label
        {
            Text = DateTime.Now.ToString("dd/MM/yyyy") + "  ·  TỔNG QUAN HỆ THỐNG",
            Dock = DockStyle.Top,
            Height = 20,
            ForeColor = SecondaryTextColor,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 8.8f, FontStyle.Regular)
        };
        heading.Controls.Add(dateLabel);
        heading.Controls.Add(new Label
        {
            Text = "HOANGPHAT360.VN BY TRẦN QUANG VŨ",
            Dock = DockStyle.Top,
            Height = 24,
            ForeColor = Color.White,
            BackColor = Color.Transparent,
            Font = new Font(Font.FontFamily, 10.5f, FontStyle.Bold)
        });
        clockTimer.Tick += (sender, args) =>
        {
            clockLabel.Text = DateTime.Now.ToString("HH:mm");
            dateLabel.Text = DateTime.Now.ToString("dd/MM/yyyy") + "  ·  TỔNG QUAN HỆ THỐNG";
        };
        clockTimer.Start();

        var actions = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 440, Padding = new Padding(0, 14, 0, 0),
                                             WrapContents = false, FlowDirection = FlowDirection.RightToLeft, BackColor = Color.Transparent };
        actions.Controls.AddRange(new Control[] { update, showcase, copy, refresh });
        foreach (Button action in actions.Controls)
        {
            action.Height = 34;
            StyleButton(action, action == update ? Color.FromArgb(18, 158, 184) : ControlColor);
        }
        header.Controls.Add(heading);
        header.Controls.Add(divider);
        header.Controls.Add(clockLabel);
        header.Controls.Add(actions);

        foreach (var grid in new[] { cards, overviewCards })
            for (int i = 0; i < 2; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        var shortcuts = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top };
        AddShortcut(shortcuts, "Thông tin hệ thống", "msinfo32.exe");
        AddShortcut(shortcuts, "Task Manager", "Taskmgr.exe");
        AddShortcut(shortcuts, "Device Manager", "mmc.exe", "devmgmt.msc");
        AddShortcut(shortcuts, "Disk Management", "mmc.exe", "diskmgmt.msc");
        AddShortcut(shortcuts, "Event Viewer", "mmc.exe", "eventvwr.msc");
        AddShortcut(shortcuts, "Services", "mmc.exe", "services.msc");
        AddShortcut(shortcuts, "Control Panel", "control.exe");
        AddShortcut(shortcuts, "Kết nối mạng", "control.exe", "ncpa.cpl");
        AddShortcut(shortcuts, "DxDiag", "dxdiag.exe");
        AddShortcut(shortcuts, "PowerShell", @"WindowsPowerShell\v1.0\powershell.exe");

        // Keep legacy metrics initialized for ShowUsage safety (hidden)
        CreateMetrics();

        var glassGrid = new SmoothGrid { Dock = DockStyle.Top, ColumnCount = 3, RowCount = 2, Height = 416, BackColor = Color.Transparent, Padding = new Padding(0, 6, 0, 0) };
        for (int c = 0; c < 3; c++) glassGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 33.333f));
        for (int r = 0; r < 2; r++) glassGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 50f));
        for (int i = 0; i < glassCards.Length; i++)
        {
            glassCards[i].Dock = DockStyle.Fill;
            glassCards[i].Font = Font;
            glassGrid.Controls.Add(glassCards[i], i % 3, i / 3);
        }

        var overview = new SmoothPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24, 6, 18, 12) };
        overviewStatus.ForeColor = SecondaryTextColor;
        overview.Controls.Add(overviewStatus);
        overview.Controls.Add(glassGrid);
        overview.Controls.Add(healthBadges);
        overview.Controls.Add(CreateDeviceStrip());

        var content = new SmoothPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24, 8, 18, 14) };
        var batteryCard = new MetricCard(SurfaceColor, SurfaceColor) { Dock = DockStyle.Top, Height = 180,
            Padding = new Padding(12, 12, 12, 12) };
        batteryText.ForeColor = TextColor;
        batteryText.BackColor = Color.Transparent;
        batteryText.Text = "Đang đọc thông tin pin…";
        batteryCard.Controls.Add(batteryText);
        batteryCard.Controls.Add(batteryRing);
        var storageCard = new MetricCard(SurfaceColor, SurfaceColor) { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(4, 4, 4, 4) };
        storageCard.Controls.Add(storageHealthText);
        content.Controls.Add(storageCard);
        content.Controls.Add(Heading("Sức khỏe ổ cứng (SSD / SMART)"));
        content.Controls.Add(batteryCard);
        content.Controls.Add(Heading("Pin"));
        screenCards.Controls.Add(new Label { Text = "Đang đọc thông tin màn hình…", Dock = DockStyle.Top, Height = 35 });
        content.Controls.Add(screenCards);
        content.Controls.Add(Heading("Thông số màn hình"));
        content.Controls.Add(cards);
        content.Controls.Add(Heading("Thông số phần cứng"));
        content.SizeChanged += (sender, args) => ArrangeHardwareCards(cards, content.ClientSize.Width >= 960 ? 4 : 2);

        var testPage = CreateTestPage();

        var toolsPage = new SmoothPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(24, 8, 18, 14), Visible = false };
        toolsPage.Controls.Add(shortcuts);
        toolsPage.Controls.Add(Heading("Mở nhanh công cụ"));

        // Bottom Horizontal Dock matching Web!
        var dockHost = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Color.FromArgb(10, 14, 22) };
        var dockBar = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = Color.FromArgb(18, 24, 36), Padding = new Padding(8, 7, 8, 7) };
        var tabNames = new[] { "Tổng quan", "Chi tiết máy", "Test phần cứng", "Công cụ Windows" };
        var tabs = new Button[tabNames.Length];
        for (int i = 0; i < tabNames.Length; i++)
        {
            var b = new Button { Text = tabNames[i], AutoSize = true, Height = 36, Padding = new Padding(16, 0, 16, 0), Margin = new Padding(4, 0, 4, 0) };
            StyleButton(b, Color.FromArgb(18, 24, 36));
            tabs[i] = b;
            dockBar.Controls.Add(b);
        }
        dockHost.Controls.Add(dockBar);
        dockHost.SizeChanged += (sender, args) =>
        {
            dockBar.Left = Math.Max(12, (dockHost.ClientSize.Width - dockBar.Width) / 2);
            dockBar.Top = Math.Max(4, (dockHost.ClientSize.Height - dockBar.Height) / 2);
        };

        var pages = new[] { overview, content, testPage, toolsPage };
        var workspace = new DashboardBackdrop { Dock = DockStyle.Fill };
        Action<int> selectTab = selected =>
        {
            workspace.SuspendLayout();
            for (int i = 0; i < tabs.Length; i++)
            {
                pages[i].Visible = i == selected;
                tabs[i].BackColor = i == selected ? Color.FromArgb(18, 158, 184) : Color.FromArgb(18, 24, 36);
            }
            workspace.ResumeLayout(true);
        };
        for (int i = 0; i < tabs.Length; i++)
        {
            int index = i;
            tabs[i].Click += (sender, args) => selectTab(index);
        }
        selectTab(0);

        foreach (Control panel in new Control[] { overview, content, testPage, toolsPage, header, heading, actions, overviewCards, cards, screenCards })
            panel.BackColor = Color.Transparent;
        workspace.Controls.Add(toolsPage);
        workspace.Controls.Add(testPage);
        workspace.Controls.Add(content);
        workspace.Controls.Add(overview);
        workspace.Controls.Add(header);
        Controls.Add(workspace);
        Controls.Add(dockHost);
        Controls.Add(status);

        Shown += async (sender, args) => await RefreshOverview();
        refresh.Click += async (sender, args) => await RefreshOverview();
        update.Click += async (sender, args) => await UpdateApp();
        copy.Click += (sender, args) =>
        {
            try { Clipboard.SetText(report); status.Text = "Đã sao chép thông tin máy."; }
            catch (Exception ex) { status.Text = ex.Message; }
        };
        KeyPreview = true;
        KeyDown += (sender, args) => { if (args.KeyCode == Keys.F11 && showcase.Enabled) OpenShowcase(); };
        showcase.Click += (sender, args) => OpenShowcase();
    }

    private Panel CreateTestPage()
    {
        var page = new SmoothPanel { Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(20, 12, 14, 14), Visible = false };

        var checklistFlow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Color.Transparent, Padding = new Padding(0, 4, 0, 8) };
        foreach (string itemName in testChecklist.Keys.ToList())
        {
            string key = itemName;
            var btn = new Button { Text = key + ": Chưa test", AutoSize = true, Height = 38, Padding = new Padding(12, 0, 12, 0) };
            StyleButton(btn, ControlColor);
            btn.Click += (sender, args) =>
            {
                string current = testChecklist[key];
                string next = current == "Chưa test" ? "Đạt" : (current == "Đạt" ? "Lỗi" : "Chưa test");
                testChecklist[key] = next;
                btn.Text = key + ": " + next;
                btn.BackColor = next == "Đạt" ? Color.FromArgb(24, 128, 72) : (next == "Lỗi" ? Color.FromArgb(180, 44, 54) : ControlColor);
            };
            checklistFlow.Controls.Add(btn);
        }

        var noteCard = new MetricCard(SurfaceColor, SurfaceColor) { Dock = DockStyle.Top, Height = 96, Padding = new Padding(14, 12, 14, 12) };
        var noteGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = Color.Transparent };
        noteGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 35));
        noteGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 65));
        noteGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        noteGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        noteGrid.Controls.Add(new Label { Text = "Nhân viên test:", Dock = DockStyle.Fill, ForeColor = SecondaryTextColor, BackColor = Color.Transparent }, 0, 0);
        noteGrid.Controls.Add(new Label { Text = "Ghi chú ngoại hình (trầy, cấn, đẹp 99%…):", Dock = DockStyle.Fill, ForeColor = SecondaryTextColor, BackColor = Color.Transparent }, 1, 0);
        testerNameBox = new TextBox { Dock = DockStyle.Fill, BackColor = ControlColor, ForeColor = TextColor, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 4, 12, 0) };
        conditionNoteBox = new TextBox { Dock = DockStyle.Fill, BackColor = ControlColor, ForeColor = TextColor, BorderStyle = BorderStyle.FixedSingle, Margin = new Padding(0, 4, 0, 0) };
        noteGrid.Controls.Add(testerNameBox, 0, 1);
        noteGrid.Controls.Add(conditionNoteBox, 1, 1);
        noteCard.Controls.Add(noteGrid);

        var exportBar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Color.Transparent, Padding = new Padding(0, 10, 0, 14) };
        var copyImgBtn = new Button { Text = "Copy ảnh phiếu (dán Zalo)", AutoSize = true, Height = 38, Padding = new Padding(14, 0, 14, 0) };
        StyleButton(copyImgBtn, AccentColor);
        copyImgBtn.Click += (sender, args) =>
        {
            try
            {
                HardwareTester.CopyReportImageToClipboard(BuildReportData());
                status.Text = "Đã copy ảnh phiếu test! Bấm Ctrl+V vào Zalo để gửi khách.";
                MessageBox.Show(this, "Đã copy ảnh phiếu kiểm định vào Clipboard!\r\nMở Zalo bấm Ctrl + V để gửi thẳng cho khách.", "HoangPhat360.Vn",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { status.Text = "Không copy được ảnh phiếu. " + ex.Message; }
        };

        var savePngBtn = new Button { Text = "Lưu ảnh PNG (Desktop)", AutoSize = true, Height = 38, Padding = new Padding(12, 0, 12, 0) };
        StyleButton(savePngBtn, ControlColor);
        savePngBtn.Click += (sender, args) =>
        {
            try
            {
                string path = HardwareTester.SaveReportPng(BuildReportData());
                status.Text = "Đã lưu ảnh phiếu: " + Path.GetFileName(path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { status.Text = "Không lưu được ảnh phiếu. " + ex.Message; }
        };

        var exportHtmlBtn = new Button { Text = "Xuất HTML / In PDF", AutoSize = true, Height = 38, Padding = new Padding(12, 0, 12, 0) };
        StyleButton(exportHtmlBtn, ControlColor);
        exportHtmlBtn.Click += (sender, args) =>
        {
            try
            {
                string path = HardwareTester.ExportReportHtml(BuildReportData());
                status.Text = "Đã xuất phiếu HTML: " + Path.GetFileName(path);
                Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
            }
            catch (Exception ex) { status.Text = "Không xuất được phiếu HTML. " + ex.Message; }
        };
        var salesBtn = new Button { Text = "Copy bài đăng / Báo giá Zalo", AutoSize = true, Height = 38, Padding = new Padding(12, 0, 12, 0) };
        StyleButton(salesBtn, Color.FromArgb(13, 142, 179));
        salesBtn.Click += (sender, args) =>
        {
            try
            {
                Clipboard.SetText(HardwareTester.BuildSalesPostText(BuildReportData()));
                status.Text = "Đã copy cấu hình bán hàng! Dán Ctrl+V vào Zalo / Facebook.";
                MessageBox.Show(this, "Đã copy bài đăng / báo giá chuẩn Hoàng Phát 360 vào Clipboard!\r\nMở Zalo hoặc Facebook bấm Ctrl + V để dán.", "HoangPhat360.Vn",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex) { status.Text = "Không copy được bài đăng. " + ex.Message; }
        };
        exportBar.Controls.AddRange(new Control[] { copyImgBtn, salesBtn, savePngBtn, exportHtmlBtn });

        var driverBox = new MetricCard(SurfaceColor, SurfaceColor) { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(14, 12, 14, 12) };
        driverLabel = new Label
        {
            Text = "Đang quét Device Manager…",
            Dock = DockStyle.Top,
            AutoSize = true,
            MaximumSize = new Size(920, 0),
            ForeColor = SecondaryTextColor,
            BackColor = Color.Transparent,
            Padding = new Padding(0, 8, 0, 2)
        };
        var scanBtn = new Button { Text = "Quét lại Driver", AutoSize = true, Height = 34 };
        StyleButton(scanBtn, ControlColor);
        scanBtn.Click += async (sender, args) =>
        {
            scanBtn.Enabled = false;
            driverLabel.ForeColor = SecondaryTextColor;
            driverLabel.Text = "Đang quét Device Manager…";
            var issues = await Task.Run(() => HardwareTester.CheckDriverIssues());
            ApplyDriverResult(issues);
            scanBtn.Enabled = true;
        };
        var scanWrap = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Color.Transparent };
        scanWrap.Controls.Add(scanBtn);
        driverBox.Controls.Add(driverLabel);
        driverBox.Controls.Add(scanWrap);

        var testButtons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, BackColor = Color.Transparent, Padding = new Padding(0, 2, 0, 8) };
        Action<string, Color, Action> addTest = (label, color, action) =>
        {
            var btn = new Button { Text = label, AutoSize = true, Height = 36, Padding = new Padding(10, 0, 10, 0) };
            StyleButton(btn, color);
            btn.Click += (sender, args) =>
            {
                try { action(); }
                catch (Exception ex) { status.Text = ex.Message; }
            };
            testButtons.Controls.Add(btn);
        };
        addTest("Test màn hình (7 màu)", AccentColor, () => HardwareTester.ShowScreenTest(this));
        addTest("Test bàn phím", AccentColor, () => HardwareTester.ShowKeyboardTest(this, Font));
        addTest("Test cảm ứng / Touchpad", AccentColor, () => HardwareTester.ShowTouchTest(this));
        addTest("Loa Trái", ControlColor, () => { HardwareTester.PlaySpeakerTone(-1); status.Text = "Đang phát âm thanh Loa Trái…"; });
        addTest("Loa Phải", ControlColor, () => { HardwareTester.PlaySpeakerTone(1); status.Text = "Đang phát âm thanh Loa Phải…"; });
        addTest("Cả 2 loa", ControlColor, () => { HardwareTester.PlaySpeakerTone(0); status.Text = "Đang phát âm thanh cả 2 loa…"; });
        addTest("Mở Camera", ControlColor, () => Process.Start(new ProcessStartInfo("microsoft.windows.camera:") { UseShellExecute = true }));
        addTest("Kiểm tra Mic / Âm thanh", ControlColor, () => Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }));

        var stressBtn = new Button { Text = "Stress Test CPU (30s)", AutoSize = true, Height = 36, Padding = new Padding(10, 0, 10, 0) };
        StyleButton(stressBtn, Color.FromArgb(166, 98, 22));
        stressBtn.Click += async (sender, args) => await ToggleCpuStress(stressBtn);
        testButtons.Controls.Add(stressBtn);

        page.Controls.Add(exportBar);
        page.Controls.Add(noteCard);
        page.Controls.Add(checklistFlow);
        page.Controls.Add(Heading("Checklist & Xuất phiếu kiểm định (bấm từng mục để đổi Đạt / Lỗi)"));
        page.Controls.Add(driverBox);
        page.Controls.Add(Heading("Kiểm tra lỗi Driver"));
        page.Controls.Add(testButtons);
        page.Controls.Add(Heading("Công cụ test phần cứng trực tiếp"));
        return page;
    }

    private async Task ToggleCpuStress(Button stressBtn)
    {
        if (stressCts != null)
        {
            stressCts.Cancel();
            return;
        }
        stressCts = new CancellationTokenSource();
        var token = stressCts.Token;
        stressBtn.BackColor = Color.FromArgb(180, 44, 54);
        int workers = Math.Max(1, Environment.ProcessorCount);
        var tasks = new List<Task>();
        for (int i = 0; i < workers; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                double x = 1.0001;
                while (!token.IsCancellationRequested)
                {
                    x = Math.Sqrt(x * 1.000001 + 1.0);
                    if (x > 1e9) x = 1.0001;
                }
            }, token));
        }
        try
        {
            for (int sec = 30; sec > 0; sec--)
            {
                if (token.IsCancellationRequested || IsDisposed) break;
                stressBtn.Text = "Dừng Stress (" + sec + "s)";
                status.Text = "Đang chạy Stress Test CPU (" + workers + " luồng) — lắng nghe tiếng quạt & độ ổn định… còn " + sec + "s";
                await Task.Delay(1000, token);
            }
        }
        catch (TaskCanceledException) { }
        finally
        {
            if (stressCts != null) { stressCts.Cancel(); stressCts.Dispose(); stressCts = null; }
            try { await Task.WhenAll(tasks); } catch { }
            if (!IsDisposed)
            {
                stressBtn.Text = "Stress Test CPU (30s)";
                stressBtn.BackColor = Color.FromArgb(166, 98, 22);
                status.Text = "Đã hoàn tất Stress Test CPU.";
            }
        }
    }

    private void ApplyDriverResult(List<string> issues)
    {
        if (issues == null || issues.Count == 0)
        {
            driverSummary = "Không phát hiện lỗi driver (Device Manager sạch).";
            if (driverLabel != null)
            {
                driverLabel.ForeColor = Color.FromArgb(110, 231, 160);
                driverLabel.Text = "✓ " + driverSummary;
            }
        }
        else
        {
            driverSummary = "Phát hiện " + issues.Count + " thiết bị có lỗi:\r\n- " + string.Join("\r\n- ", issues);
            if (driverLabel != null)
            {
                driverLabel.ForeColor = Color.FromArgb(255, 168, 120);
                driverLabel.Text = driverSummary;
            }
        }
    }

    private void RenderHealthBadges(int? batteryHealth, HardwareTester.StorageHealthInfo storage, int driverErrorCount, string activation)
    {
        var items = new List<KeyValuePair<string, int>>();

        if (batteryHealth.HasValue)
        {
            int lvl = batteryHealth.Value >= 85 ? 1 : (batteryHealth.Value >= 70 ? 2 : 3);
            items.Add(new KeyValuePair<string, int>("Pin: " + batteryHealth.Value + "%", lvl));
        }
        else
        {
            items.Add(new KeyValuePair<string, int>("Pin: Không có / Chưa rõ", 0));
        }

        items.Add(new KeyValuePair<string, int>(storage.Summary, storage.Level));

        if (driverErrorCount == 0)
            items.Add(new KeyValuePair<string, int>("Driver: Sạch", 1));
        else
            items.Add(new KeyValuePair<string, int>("Driver: " + driverErrorCount + " lỗi", 3));

        bool activated = !string.IsNullOrWhiteSpace(activation) && activation.IndexOf("Đã kích hoạt", StringComparison.OrdinalIgnoreCase) >= 0;
        items.Add(new KeyValuePair<string, int>(activated ? "Windows: Bản quyền" : "Windows: Kiểm tra lại", activated ? 1 : 2));

        lastBadges = items;
        healthBadges.SuspendLayout();
        healthBadges.Controls.Clear();
        foreach (var item in items)
        {
            Color bg = item.Value == 1 ? Color.FromArgb(22, 118, 68)
                : (item.Value == 2 ? Color.FromArgb(166, 112, 18)
                : (item.Value == 3 ? Color.FromArgb(178, 42, 54) : ControlColor));
            var pill = new Label
            {
                Text = "  " + item.Key + "  ",
                AutoSize = true,
                Height = 28,
                Padding = new Padding(8, 5, 8, 5),
                Margin = new Padding(0, 0, 8, 4),
                BackColor = bg,
                ForeColor = Color.White,
                Font = new Font(Font.FontFamily, 9f, FontStyle.Bold)
            };
            healthBadges.Controls.Add(pill);
        }
        healthBadges.ResumeLayout(true);
    }

    private void OpenShowcase()
    {
        string note = conditionNoteBox != null && !string.IsNullOrWhiteSpace(conditionNoteBox.Text)
            ? conditionNoteBox.Text.Trim() + "   ·   HOÀNG PHÁT 360 · Hotline: 1900.2018"
            : "";
        var data = new HardwareTester.ShowcaseData
        {
            Model = deviceName.Text,
            Subtitle = deviceDetails.Text + "   ·   " + osFacts.Text.Replace("\r\n", " · "),
            CpuTitle = lastCpuTitle,
            CpuSub = lastCpuSub,
            RamTitle = lastRamTitle,
            RamSub = lastRamSub,
            DiskTitle = lastDiskTitle,
            DiskSub = lastDiskSub,
            GpuTitle = lastGpuTitle,
            GpuSub = lastGpuSub,
            ScreenTitle = lastScreenTitle,
            ScreenSub = lastScreenSub,
            BatteryTitle = lastBatTitle,
            BatterySub = lastBatSub,
            BatteryLevel = lastBatLevel,
            BatteryPercent = lastBatPct,
            StatusBadge = lastDriverErrors == 0 ? "✓ ĐÃ KIỂM ĐỊNH · DRIVER SẠCH" : ("CẦN KIỂM TRA · " + lastDriverErrors + " LỖI DRIVER"),
            StatusOk = lastDriverErrors == 0,
            FooterNote = note
        };
        HardwareTester.OpenLiquidGlassShowcaseHtml(data, HardwareTester.BuildSalesPostText(BuildReportData()));
        status.Text = "Đã mở Trình chiếu Liquid Glass trên trình duyệt (bấm F11 để toàn màn hình).";
    }

    private HardwareTester.ReportCardData BuildReportData()
    {
        return new HardwareTester.ReportCardData
        {
            AppVersion = AppVersion,
            MachineModel = deviceName.Text,
            Serial = lastSerial,
            Cpu = lastCpu,
            Ram = lastRam,
            Gpu = lastGpu,
            Screen = lastScreen,
            Battery = lastBattery,
            StorageHealth = lastStorage != null ? lastStorage.Details : "",
            DriverSummary = driverSummary,
            TesterName = testerNameBox != null ? testerNameBox.Text : "",
            ConditionNote = conditionNoteBox != null ? conditionNoteBox.Text : "",
            FullReportText = report,
            Checklist = testChecklist.ToList(),
            Badges = lastBadges
        };
    }

    private static string FirstLine(string text)
    {
        int end = text.IndexOf('\r');
        return end < 0 ? text : text.Substring(0, end);
    }

    private Button NavigationButton(string text, string glyph)
    {
        var button = new Button { Text = text, Dock = DockStyle.Top, Height = 48,
                                  TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(36, 0, 0, 0) };
        StyleButton(button, SurfaceColor);
        var icon = new Label { Text = glyph, Font = new Font("Segoe MDL2 Assets", 14),
                               ForeColor = TextColor, BackColor = Color.Transparent, Bounds = new Rectangle(10, 14, 23, 22) };
        icon.Click += (sender, args) => button.PerformClick();
        button.Controls.Add(icon);
        return button;
    }

    private Control CreateDeviceStrip()
    {
        var strip = new MetricCard(SurfaceColor, ControlColor) { Dock = DockStyle.Top, Height = 82, Padding = new Padding(15, 13, 15, 12) };
        var icon = new Label { Text = "\uE7F4", Font = new Font("Segoe MDL2 Assets", 27), Width = 58, Dock = DockStyle.Left,
                               ForeColor = Color.FromArgb(162, 160, 255), BackColor = Color.Transparent,
                               TextAlign = ContentAlignment.MiddleLeft };
        var text = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
        deviceName.Text = Environment.MachineName;
        deviceName.Font = new Font(Font.FontFamily, 15, FontStyle.Bold);
        deviceName.ForeColor = TextColor;
        deviceName.BackColor = Color.Transparent;
        deviceDetails.Text = "Đang đọc thông tin máy…";
        deviceDetails.ForeColor = SecondaryTextColor;
        deviceDetails.BackColor = Color.Transparent;
        text.Controls.Add(deviceDetails);
        text.Controls.Add(deviceName);
        osFacts.ForeColor = SecondaryTextColor;
        osFacts.BackColor = Color.Transparent;
        strip.Controls.Add(text);
        strip.Controls.Add(osFacts);
        strip.Controls.Add(icon);
        return strip;
    }

    private static void ArrangeHardwareCards(TableLayoutPanel cards, int columns)
    {
        if (cards.ColumnCount == columns)
        {
            FitHardwareRows(cards);
            return;
        }
        cards.SuspendLayout();
        try
        {
            cards.ColumnCount = columns;
            cards.ColumnStyles.Clear();
            for (int i = 0; i < columns; i++)
                cards.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));
            for (int i = 0; i < cards.Controls.Count; i++)
                cards.SetCellPosition(cards.Controls[i], new TableLayoutPanelCellPosition(i % columns, i / columns));
        }
        finally { cards.ResumeLayout(); }
        FitHardwareRows(cards);
    }

    private Control CreateMetrics()
    {
        var metrics = new TableLayoutPanel { Dock = DockStyle.Top, ColumnCount = 3, RowCount = 1, Height = 180 };
        metrics.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        var names = new[] { "CPU", "RAM", "Ổ hệ thống" };
        var gradients = new[]
        {
            new[] { Color.FromArgb(54, 36, 98), Color.FromArgb(128, 66, 232) },
            new[] { Color.FromArgb(30, 52, 108), Color.FromArgb(44, 104, 230) },
            new[] { Color.FromArgb(24, 92, 118), Color.FromArgb(20, 198, 218) }
        };
        for (int i = 0; i < names.Length; i++)
        {
            metrics.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / names.Length));
            var tile = new MetricCard(gradients[i][0], gradients[i][1]) { Dock = DockStyle.Fill, Padding = new Padding(18, 15, 18, 17),
                                   Margin = new Padding(0, 0, 10, 13) };
            var summary = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
            var text = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Padding = new Padding(0, 8, 3, 0) };
            metricSpecs[i] = new Label { Text = "Đang đọc…", Dock = DockStyle.Fill, ForeColor = Color.White,
                                         BackColor = Color.Transparent, AutoEllipsis = true };
            text.Controls.Add(metricSpecs[i]);
            text.Controls.Add(new Label { Text = names[i], Dock = DockStyle.Top, Height = 30, ForeColor = Color.White,
                                          BackColor = Color.Transparent, Font = new Font(Font.FontFamily, 13, FontStyle.Bold) });
            var reading = new Panel { Dock = DockStyle.Right, Width = 107, BackColor = Color.Transparent };
            metricValues[i] = new Label { Text = "—", Dock = DockStyle.Top, Height = 60, ForeColor = Color.White,
                BackColor = Color.Transparent, TextAlign = ContentAlignment.MiddleRight, Font = new Font(Font.FontFamily, 28, FontStyle.Bold) };
            reading.Controls.Add(metricValues[i]);
            summary.Controls.Add(text);
            summary.Controls.Add(reading);
            summary.Controls.Add(new HardwareIcon((HardwareGlyph)i, Color.White) { Dock = DockStyle.Left, Width = 53 });
            metricBars[i] = new MetricMeter { Dock = DockStyle.Bottom, Height = 15, Visible = false };
            metricNotes[i] = new Label { Dock = DockStyle.Bottom, Height = 48, TextAlign = ContentAlignment.MiddleLeft,
                                          ForeColor = Color.White, BackColor = Color.Transparent };
            tile.Controls.Add(summary);
            tile.Controls.Add(metricBars[i]);
            tile.Controls.Add(metricNotes[i]);
            metrics.Controls.Add(tile, i, 0);
        }
        return metrics;
    }

    private static void StyleButton(Button button, Color background)
    {
        button.FlatStyle = FlatStyle.Flat;
        button.FlatAppearance.BorderSize = 0;
        button.FlatAppearance.MouseOverBackColor = ControlColor;
        button.BackColor = background;
        button.ForeColor = TextColor;
        button.Cursor = Cursors.Hand;
    }

    private sealed class SmoothPanel : Panel
    {
        public SmoothPanel()
        {
            DoubleBuffered = true;
        }
    }

    private sealed class SmoothGrid : TableLayoutPanel
    {
        public SmoothGrid()
        {
            DoubleBuffered = true;
        }
    }

    private sealed class DashboardBackdrop : Panel
    {
        private Bitmap backdrop;
        private Bitmap scaledBackdrop;

        public DashboardBackdrop()
        {
            ResizeRedraw = true;
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            if (Width <= 0 || Height <= 0) return;
            if (backdrop == null) backdrop = RenderBackdrop();
            if (scaledBackdrop == null || scaledBackdrop.Width != Width || scaledBackdrop.Height != Height)
            {
                if (scaledBackdrop != null) scaledBackdrop.Dispose();
                scaledBackdrop = new Bitmap(Width, Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                using (var g = Graphics.FromImage(scaledBackdrop))
                {
                    g.InterpolationMode = InterpolationMode.Bilinear;
                    g.DrawImage(backdrop, 0, 0, Width, Height);
                }
            }
            var oldMode = e.Graphics.CompositingMode;
            e.Graphics.CompositingMode = CompositingMode.SourceCopy;
            e.Graphics.DrawImageUnscaled(scaledBackdrop, 0, 0);
            e.Graphics.CompositingMode = oldMode;
        }

        private static Bitmap RenderBackdrop()
        {
            const int width = 960;
            const int height = 640;
            var result = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            var bounds = new Rectangle(0, 0, width, height);
            using (var graphics = Graphics.FromImage(result))
            {
                using (var baseGradient = new LinearGradientBrush(bounds, Color.FromArgb(7, 25, 41),
                    Color.FromArgb(2, 4, 8), 90f))
                    graphics.FillRectangle(baseGradient, bounds);
                PaintGlow(graphics, new RectangleF(-width * .05f, -height * .12f, width * .95f, height * .46f),
                    Color.FromArgb(148, 16, 178, 198));
                PaintGlow(graphics, new RectangleF(width * .42f, -height * .02f, width * .85f, height * .44f),
                    Color.FromArgb(132, 108, 58, 196));
                PaintGlow(graphics, new RectangleF(width * .05f, height * .04f, width * 1.05f, height * .52f),
                    Color.FromArgb(118, 24, 78, 176));
            }
            return result;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (scaledBackdrop != null) { scaledBackdrop.Dispose(); scaledBackdrop = null; }
                if (backdrop != null) { backdrop.Dispose(); backdrop = null; }
            }
            base.Dispose(disposing);
        }

        private static void PaintGlow(Graphics graphics, RectangleF bounds, Color color)
        {
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(bounds);
                using (var brush = new PathGradientBrush(path))
                {
                    brush.CenterColor = color;
                    brush.SurroundColors = new[] { Color.FromArgb(0, color) };
                    graphics.FillPath(brush, path);
                }
            }
        }
    }

    private sealed class MetricCard : Panel
    {
        private readonly Color start;
        private readonly Color end;
        private readonly Color border;

        public MetricCard(Color start, Color end, Color border = default(Color))
        {
            this.start = start;
            this.end = end;
            this.border = border;
            BackColor = Color.Transparent;
            ResizeRedraw = true;
            DoubleBuffered = true;
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (Width < 24 || Height < 24) return;
            const int corner = 24;
            using (var path = new GraphicsPath())
            using (var fill = new LinearGradientBrush(ClientRectangle, start, end, 28f))
            {
                path.AddArc(0, 0, corner, corner, 180, 90);
                path.AddArc(Width - corner - 1, 0, corner, corner, 270, 90);
                path.AddArc(Width - corner - 1, Height - corner - 1, corner, corner, 0, 90);
                path.AddArc(0, Height - corner - 1, corner, corner, 90, 90);
                path.CloseFigure();
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                e.Graphics.FillPath(fill, path);
                if (!border.IsEmpty)
                    using (var pen = new Pen(border, 1.25f))
                        e.Graphics.DrawPath(pen, path);
            }
        }
    }

    private enum HardwareGlyph { Cpu, Ram, Drive, Gpu, Windows }

    private sealed class HardwareIcon : Control
    {
        private readonly HardwareGlyph kind;

        public HardwareIcon(HardwareGlyph kind, Color color)
        {
            this.kind = kind;
            ForeColor = color;
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 30 || Height < 40) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var state = e.Graphics.Save();
            float scale = Math.Min(1f, (Width - 4) / 44f);
            e.Graphics.TranslateTransform((Width - 44 * scale) / 2f, 6);
            e.Graphics.ScaleTransform(scale, scale);
            using (var pen = new Pen(ForeColor, 2.5f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (kind)
                {
                    case HardwareGlyph.Cpu:
                        e.Graphics.DrawRectangle(pen, 8, 8, 26, 26);
                        e.Graphics.DrawRectangle(pen, 15, 15, 12, 12);
                        for (int pin = 12; pin <= 30; pin += 6)
                        {
                            e.Graphics.DrawLine(pen, pin, 3, pin, 8);
                            e.Graphics.DrawLine(pen, pin, 34, pin, 39);
                            e.Graphics.DrawLine(pen, 3, pin, 8, pin);
                            e.Graphics.DrawLine(pen, 34, pin, 39, pin);
                        }
                        break;
                    case HardwareGlyph.Ram:
                        e.Graphics.DrawRectangle(pen, 3, 11, 37, 19);
                        for (int chip = 8; chip < 34; chip += 9)
                            e.Graphics.DrawRectangle(pen, chip, 16, 5, 8);
                        for (int pin = 8; pin < 39; pin += 5)
                            e.Graphics.DrawLine(pen, pin, 30, pin, 35);
                        break;
                    case HardwareGlyph.Drive:
                        using (var outline = new GraphicsPath())
                        {
                            outline.AddLines(new[] { new PointF(5, 23), new PointF(10, 11) });
                            outline.AddBezier(10, 11, 11, 9, 13, 8, 16, 8);
                            outline.AddLine(16, 8, 28, 8);
                            outline.AddBezier(28, 8, 31, 8, 33, 9, 34, 11);
                            outline.AddLines(new[] { new PointF(34, 11), new PointF(39, 23), new PointF(39, 32) });
                            outline.AddArc(33, 29, 6, 6, 0, 90);
                            outline.AddArc(5, 29, 6, 6, 90, 90);
                            outline.CloseFigure();
                            e.Graphics.DrawPath(pen, outline);
                        }
                        e.Graphics.DrawLine(pen, 5, 23, 39, 23);
                        e.Graphics.DrawLine(pen, 11, 29, 19, 29);
                        using (var indicator = new SolidBrush(ForeColor))
                            e.Graphics.FillEllipse(indicator, 31, 27, 4, 4);
                        break;
                    case HardwareGlyph.Gpu:
                        e.Graphics.DrawRectangle(pen, 6, 10, 34, 23);
                        e.Graphics.DrawLine(pen, 3, 7, 3, 36);
                        e.Graphics.DrawLine(pen, 3, 15, 6, 15);
                        e.Graphics.DrawLine(pen, 3, 28, 6, 28);
                        e.Graphics.DrawLine(pen, 15, 34, 15, 37);
                        e.Graphics.DrawLine(pen, 15, 37, 25, 37);
                        foreach (int x in new[] { 16, 30 })
                        {
                            e.Graphics.DrawEllipse(pen, x - 5, 16, 10, 10);
                            e.Graphics.DrawLine(pen, x - 2, 19, x + 2, 23);
                            e.Graphics.DrawLine(pen, x + 2, 19, x - 2, 23);
                        }
                        break;
                    case HardwareGlyph.Windows:
                        using (var pane = new SolidBrush(ForeColor))
                        {
                            e.Graphics.FillRectangle(pane, 5, 5, 15, 15);
                            e.Graphics.FillRectangle(pane, 23, 5, 15, 15);
                            e.Graphics.FillRectangle(pane, 5, 23, 15, 15);
                            e.Graphics.FillRectangle(pane, 23, 23, 15, 15);
                        }
                        break;
                }
            }
            e.Graphics.Restore(state);
        }
    }

    private sealed class MetricMeter : Control
    {
        private int value;

        public int Value
        {
            get { return value; }
            set { this.value = value; Invalidate(); }
        }

        public MetricMeter()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            DoubleBuffered = true;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Width < 2 || Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new SolidBrush(Color.FromArgb(71, Color.White)))
            using (var fill = new SolidBrush(Color.FromArgb(238, Color.White)))
            {
                FillCapsule(e.Graphics, track, Width - 1, Height - 1);
                if (value > 0) FillCapsule(e.Graphics, fill, Math.Max(1, (Width - 1) * value / 100f), Height - 1);
            }
        }
    }

    private static void FillCapsule(Graphics graphics, Brush brush, float width, float height)
    {
        float corner = Math.Min(width, height);
        using (var shape = new GraphicsPath())
        {
            shape.AddArc(0, 0, corner, height, 90, 180);
            shape.AddArc(width - corner, 0, corner, height, 270, 180);
            shape.CloseFigure();
            graphics.FillPath(brush, shape);
        }
    }

    private static int? UsagePercent(object available, object capacity)
    {
        if (available == null || capacity == null || Convert.ToDouble(capacity) <= 0) return null;
        return (int)Math.Round(100 * (1 - Convert.ToDouble(available) / Convert.ToDouble(capacity)));
    }

    private static string FormatCapacity(object free, object total, double unitsPerGiB)
    {
        if (!UsagePercent(free, total).HasValue) return "";
        double available = Convert.ToDouble(free) / unitsPerGiB;
        double capacity = Convert.ToDouble(total) / unitsPerGiB;
        return string.Format("{0:N1} GiB dùng · {1:N1} GiB trống", capacity - available, available);
    }

    private Label Heading(string text)
    {
        return new Label { Text = text, Dock = DockStyle.Top, Height = 40, Padding = new Padding(0, 6, 0, 0),
                           Font = new Font(Font.FontFamily, 14, FontStyle.Bold) };
    }

    private void AddShortcut(Control container, string label, string file, string arguments = "")
    {
        var button = new Button { Text = label, AutoSize = true, Height = 34 };
        StyleButton(button, ControlColor);
        button.Click += (sender, args) =>
        {
            try { Process.Start(Path.Combine(Environment.SystemDirectory, file), arguments); }
            catch (Exception ex) { status.Text = ex.Message; }
        };
        container.Controls.Add(button);
    }

    private async Task RefreshOverview()
    {
        refresh.Enabled = false;
        status.Text = lastReading.Length == 0 ? "Đang đọc thông tin máy…" : "Đang làm mới · " + lastReading;
        try
        {
            var usage = await Task.Run(() => HardwareDetails.ReadUsage());
            for (int i = 0; i < usage.Length; i++) ShowUsage(i, usage[i]);
            var snapshot = await Task.Run(() =>
            {
                var processors = Read("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,LoadPercentage,CurrentClockSpeed,MaxClockSpeed FROM Win32_Processor",
                    row => new { Name = Convert.ToString(row["Name"]).Trim(), Cores = row["NumberOfCores"],
                                 Threads = row["NumberOfLogicalProcessors"], Load = row["LoadPercentage"] as ushort?,
                                 Clock = Convert.ToUInt32(row["CurrentClockSpeed"]), MaxClock = Convert.ToUInt32(row["MaxClockSpeed"]) });
                var loads = processors.Where(cpu => cpu.Load.HasValue).Select(cpu => (int)cpu.Load.Value).ToArray();
                int? cpuUsage = loads.Length == 0 ? usage[0] : Math.Max(0, Math.Min(100, (int)Math.Round(loads.Average())));
                var memory = Read("SELECT TotalVisibleMemorySize,FreePhysicalMemory,Caption,BuildNumber,OSArchitecture FROM Win32_OperatingSystem",
                    row => new { Total = row["TotalVisibleMemorySize"], Free = row["FreePhysicalMemory"],
                                 Caption = Convert.ToString(row["Caption"]), Build = Convert.ToString(row["BuildNumber"]),
                                 Architecture = Convert.ToString(row["OSArchitecture"]) }).FirstOrDefault();
                string systemDrive = Path.GetPathRoot(Environment.SystemDirectory);
                var drives = Read("SELECT DeviceID,FreeSpace,Size FROM Win32_LogicalDisk WHERE DriveType=3",
                    row => new { Name = Convert.ToString(row["DeviceID"]), Free = row["FreeSpace"], Total = row["Size"] });
                var disk = drives.FirstOrDefault(drive => string.Equals(drive.Name + @"\", systemDrive, StringComparison.OrdinalIgnoreCase));
                int? ramUsage = (memory == null ? null : UsagePercent(memory.Free, memory.Total)) ?? usage[1];
                int? diskUsage = (disk == null ? null : UsagePercent(disk.Free, disk.Total)) ?? usage[2];
                string ramNotes = memory == null ? "" : FormatCapacity(memory.Free, memory.Total, 1048576);
                string diskNotes = disk == null ? "" : FormatDiskCapacity(disk.Free, disk.Total);
                var computers = Read("SELECT Manufacturer,Model FROM Win32_ComputerSystem",
                    row => new { Brand = Convert.ToString(row["Manufacturer"]).Trim(), Model = Convert.ToString(row["Model"]).Trim() });
                var computer = computers.FirstOrDefault(item => IsDeviceSerial(item.Model) &&
                    !string.Equals(item.Model, "System Product Name", StringComparison.OrdinalIgnoreCase));
                string model = computer == null ? "" : FormatMachineName(computer.Brand, computer.Model);
                bool dell5510 = computer != null && computer.Brand.StartsWith("Dell", StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(computer.Model, "Latitude 5510", StringComparison.OrdinalIgnoreCase);
                string windows = memory == null ? "" : memory.Caption;
                string windowsFacts = memory == null ? "" : string.Join("  ·  ", new[] { memory.Architecture,
                    string.IsNullOrEmpty(memory.Build) ? "" : "Build " + memory.Build }.Where(value => !string.IsNullOrEmpty(value)));

                var modules = Read("SELECT Capacity,SMBIOSMemoryType,ConfiguredClockSpeed,FormFactor FROM Win32_PhysicalMemory",
                    row => new { Capacity = Convert.ToUInt64(row["Capacity"]), Type = Convert.ToInt32(row["SMBIOSMemoryType"]),
                                 Speed = Convert.ToUInt32(row["ConfiguredClockSpeed"]), FormFactor = Convert.ToInt32(row["FormFactor"]) });
                double ramGiB = modules.Sum(module => (double)module.Capacity) / 1073741824;
                if (ramGiB == 0 && memory != null) ramGiB = Convert.ToDouble(memory.Total) / 1048576;
                var ramTypes = modules.Select(module => MemoryType(module.Type)).Where(type => type != "").Distinct().ToArray();
                var ramSpeeds = modules.Select(module => module.Speed).Where(speed => speed != 0)
                    .Distinct().OrderBy(speed => speed).ToArray();
                string ramSpec = ramGiB > 0 ? ramGiB.ToString("0.#") + " GiB" : "";
                if (ramTypes.Length > 0) ramSpec += " " + string.Join(" / ", ramTypes);
                var memoryArrays = Read("SELECT MemoryDevices,MaxCapacity,MaxCapacityEx FROM Win32_PhysicalMemoryArray WHERE Use=3",
                    row => new { Slots = Convert.ToInt32(row["MemoryDevices"]),
                                 MaximumKiB = MemoryLimitKiB(row["MaxCapacity"], row["MaxCapacityEx"]) });
                int totalSlots = memoryArrays.Sum(array => array.Slots);
                double maxRam = memoryArrays.Sum(array => (double)array.MaximumKiB) / 1048576;
                bool fixedRam = modules.Count > 0 && modules.Count == totalSlots &&
                    modules.All(module => module.FormFactor == 14 || module.FormFactor == 21 || module.FormFactor == 22);
                double extraRam = Math.Max(0, maxRam - ramGiB);
                string ramUpgrade = dell5510 ? "Có thể nâng cấp tối đa 32 GB DDR4 (Dell)" : fixedRam ? "RAM hàn theo BIOS · Không thấy khe nâng cấp"
                    : memoryArrays.Count > 0 && memoryArrays.All(array => array.MaximumKiB > 0) && maxRam >= ramGiB
                        ? (extraRam >= 1
                            ? "Có thể nâng cấp tối đa " + maxRam.ToString("0.#") + " GB (thêm +" + extraRam.ToString("0.#") + " GB)"
                            : "Đã đạt mức tối đa " + maxRam.ToString("0.#") + " GB (BIOS)")
                        : "Nâng cấp RAM: chưa xác định theo BIOS";
                bool lpddr = ramTypes.Any(t => t.StartsWith("LPDDR", StringComparison.OrdinalIgnoreCase));
                string ramSlots = (fixedRam || (lpddr && modules.Count >= 4))
                    ? "RAM hàn onboard · Không có khe rời"
                    : (modules.Count == 0 ? "" : "Đã gắn " + modules.Count + " khe" + (totalSlots >= modules.Count ? " · Còn trống " + (totalSlots - modules.Count) + " khe" : " · Khe trống: chưa rõ"));
                string ramModules = ramSlots;
                if (ramSpeeds.Length > 0) ramModules += " · " + string.Join(" / ", ramSpeeds) + " MT/s";

                var diskModels = disk == null ? new List<string>() : ReadSystemDriveModels(disk.Name);
                string diskSpec = disk == null ? "" : disk.Name + " · " + (Convert.ToDouble(disk.Total) / 1000000000).ToString("0.#") + " GB";
                if (diskModels.Count > 0) diskSpec = string.Join(" / ", diskModels) + " · " + diskSpec;
                var video = ReadAllGpus().Select(g => g.DisplayLine).ToList();
                string serial = Read("SELECT SerialNumber FROM Win32_BIOS",
                    row => Convert.ToString(row["SerialNumber"]).Trim()).FirstOrDefault(IsDeviceSerial);
                if (serial == null)
                    serial = Read("SELECT IdentifyingNumber FROM Win32_ComputerSystemProduct",
                        row => Convert.ToString(row["IdentifyingNumber"]).Trim()).FirstOrDefault(IsDeviceSerial);
                string serialLabel = computer != null && computer.Brand.StartsWith("Dell", StringComparison.OrdinalIgnoreCase)
                    ? "Service Tag: " : "Serial: ";
                var battery = ReadBattery();
                var screens = HardwareDetails.ReadScreens();
                var storageHealth = HardwareTester.ReadStorageHealth();
                var driverIssues = HardwareTester.CheckDriverIssues();
                string activation = ReadWindowsActivation();
                // Dell Latitude 5510 Setup and Specifications, Storage specifications.
                string diskUpgrade = dell5510 ? "Nâng cấp: tối đa 1 TB (Dell)" : "Nâng cấp ổ: chưa xác định theo model";
                string diskUpgradeDetails = dell5510 ? "Dell công bố: NVMe 2280 1 TB · NVMe 2230 512 GB · SATA 2,5″ 1 TB" : "";
                var boards = Read("SELECT Manufacturer,Product FROM Win32_BaseBoard",
                    row => row["Manufacturer"] + " " + row["Product"]);
                var chipsets = Read("SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%Chipset%'",
                    row => Convert.ToString(row["Name"])).Distinct();
                var bios = Read("SELECT Manufacturer,SMBIOSBIOSVersion,ReleaseDate FROM Win32_BIOS", row =>
                    row["Manufacturer"] + " " + row["SMBIOSBIOSVersion"] + "\r\n" + FormatBiosDate(row["ReleaseDate"]));
                var windowsLines = new[] { windows, windowsFacts, activation }.Where(value => !string.IsNullOrWhiteSpace(value));
                var details = new[]
                {
                    Card("CPU", processors.Select(cpu =>
                    {
                        string gen = CpuGenerationYear(cpu.Name);
                        string line2 = (gen != "" ? gen + " · " : "") + cpu.Cores + " nhân · " + cpu.Threads + " luồng";
                        return string.Format("{0}\r\n{1}\r\nXung hiện tại: {2}\r\nTối đa theo BIOS: {3}",
                            cpu.Name, line2, FormatClock(cpu.Clock), FormatClock(cpu.MaxClock));
                    })),
                    Card("RAM", new[] { ramSpec, ramModules, ramUpgrade }),
                    Card("GPU", video),
                    Card("Ổ lưu trữ hệ thống", new[] { diskSpec, diskNotes, diskUpgrade, diskUpgradeDetails }),
                    Card("Bo mạch chủ", boards),
                    Card("Chipset", chipsets),
                    Card("BIOS", bios),
                    Card("Hệ điều hành", windowsLines)
                };
                var extraDetails = new[]
                {
                    Card("Máy", new[] { Environment.MachineName, serial == null ? "" : serialLabel + serial }.Concat(new[] { model })),
                    Card("Các ổ đĩa", drives.Select(drive => drive.Name + " · " + FormatDiskCapacity(drive.Free, drive.Total))),
                    Card("Mạng", Read("SELECT Description,IPAddress FROM Win32_NetworkAdapterConfiguration WHERE IPEnabled=True",
                        row => row["Description"] + "\r\n" + string.Join(", ", row["IPAddress"] as string[] ?? new string[0])))
                };
                return new { Details = details, ExtraDetails = extraDetails, Metrics = new[] { cpuUsage, ramUsage, diskUsage },
                    Specs = new[] { string.Join(" / ", processors.Select(cpu => cpu.Name).Distinct()), ramSpec, diskSpec },
                    DeviceSerial = serial == null ? "" : serialLabel + serial, Battery = battery, Screens = screens,
                    Notes = new[] { cpuUsage.HasValue ? string.Format("Sử dụng {0}% · Còn trống {1}%", cpuUsage, 100 - cpuUsage.Value) : "", ramNotes, diskNotes },
                    Windows = windows, WindowsFacts = windowsFacts, Activation = activation,
                    Model = model, RamUpgrade = ramUpgrade, RamSlots = ramSlots, DiskUpgrade = diskUpgrade,
                    StorageHealth = storageHealth, DriverIssues = driverIssues, GpuSummary = string.Join(" / ", video.Select(FirstLine)),
                    DiskNotes = diskNotes,
                    CpuOverview = string.Join("\r\n", processors.Select(cpu =>
                    {
                        string gen = CpuGenerationYear(cpu.Name);
                        return (gen != "" ? gen + "\r\n" : "") + cpu.Cores + " nhân · " + cpu.Threads + " luồng";
                    })) };
            });

            var data = snapshot.Details;
            deviceName.Text = snapshot.Model.Length > 0 ? snapshot.Model : Environment.MachineName;
            detailsTip.SetToolTip(deviceName, deviceName.Text + " · " + Environment.MachineName);
            deviceDetails.Text = string.IsNullOrWhiteSpace(snapshot.Windows) ? "Chưa đọc được thông tin hệ điều hành." : snapshot.Windows;
            if (snapshot.DeviceSerial != "") deviceDetails.Text += "  ·  " + snapshot.DeviceSerial;
            osFacts.Text = snapshot.Activation + "\r\n" + snapshot.WindowsFacts;
            var primaryScreen = snapshot.Screens.FirstOrDefault(screen => screen.Name.EndsWith(" (chính)", StringComparison.Ordinal))
                ?? snapshot.Screens.FirstOrDefault();
            var quickStatus = new[] { FirstLine(snapshot.Battery.Text),
                primaryScreen == null ? "" : "Màn hình: " + primaryScreen.Resolution + " · " + primaryScreen.Refresh };
            overviewStatus.Text = string.Join("     |     ", quickStatus.Where(value => value.Length > 0));
            detailsTip.SetToolTip(overviewStatus, overviewStatus.Text);
            detailsTip.SetToolTip(deviceDetails, deviceDetails.Text);
            batteryText.Text = snapshot.Battery.Text;
            batteryRing.Health = snapshot.Battery.Health;
            lastStorage = snapshot.StorageHealth;
            storageHealthText.Text = lastStorage.Details;
            ApplyDriverResult(snapshot.DriverIssues);
            RenderHealthBadges(snapshot.Battery.Health, snapshot.StorageHealth, snapshot.DriverIssues.Count, snapshot.Activation);
            lastSerial = snapshot.DeviceSerial;
            lastCpu = snapshot.Specs[0] + (string.IsNullOrWhiteSpace(snapshot.CpuOverview) ? "" : " (" + snapshot.CpuOverview.Replace("\r\n", " · ") + ")");
            lastRam = snapshot.Specs[1] + (snapshot.RamSlots != "" ? " · " + snapshot.RamSlots : "");
            lastGpu = snapshot.GpuSummary;
            lastScreen = primaryScreen == null ? "" : primaryScreen.Resolution + " · " + primaryScreen.Refresh;
            lastBattery = FirstLine(snapshot.Battery.Text) + (snapshot.Battery.Health.HasValue ? " · Sức khỏe " + snapshot.Battery.Health.Value + "%" : "");
            string screensReport = RenderScreens(snapshot.Screens);
            for (int i = 0; i < snapshot.Metrics.Length; i++)
            {
                ShowUsage(i, snapshot.Metrics[i]);
                metricSpecs[i].Text = string.IsNullOrWhiteSpace(snapshot.Specs[i]) ? "Chưa đọc được thông tin" : snapshot.Specs[i];
                detailsTip.SetToolTip(metricSpecs[i], metricSpecs[i].Text);
                metricNotes[i].Text = string.IsNullOrWhiteSpace(snapshot.Notes[i]) ? "Chưa xác định" : snapshot.Notes[i];
            }

            RenderHardwareCards(overviewCards, data, new Dictionary<string, string> {
                { "CPU", snapshot.CpuOverview },
                { "Hệ điều hành", string.Join("\r\n", new[] { snapshot.Activation, snapshot.WindowsFacts }.Where(value => !string.IsNullOrWhiteSpace(value))) },
                { "RAM", string.Join("\r\n", new[] { snapshot.RamSlots, snapshot.RamUpgrade }.Where(value => value != "")) },
                { "Ổ lưu trữ hệ thống", string.Join("\r\n", new[] { snapshot.DiskNotes, snapshot.DiskUpgrade, snapshot.StorageHealth.Summary }.Where(value => !string.IsNullOrWhiteSpace(value))) }
            });
            RenderHardwareCards(cards, data, null);
            report = string.Join("\r\n\r\n", data.Concat(snapshot.ExtraDetails).Select(item => item.Key + "\r\n" + item.Value));
            report += "\r\n\r\nSức khỏe ổ cứng\r\n" + snapshot.StorageHealth.Details + "\r\n\r\nThông số màn hình\r\n" + screensReport + "\r\n\r\nPin\r\n" + snapshot.Battery.Text;
            lastCpuTitle = snapshot.Specs[0].Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
            lastCpuSub = snapshot.CpuOverview;
            lastRamTitle = snapshot.Specs[1];
            lastRamSub = string.Join("\r\n", new[] { snapshot.RamSlots, snapshot.RamUpgrade }.Where(v => !string.IsNullOrWhiteSpace(v)));
            lastDiskTitle = snapshot.Specs[2];
            lastDiskSub = string.Join("\r\n", new[] { snapshot.DiskNotes, snapshot.StorageHealth.Summary }.Where(v => !string.IsNullOrWhiteSpace(v)));
            lastGpuTitle = snapshot.GpuSummary.Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
            lastGpuSub = "Card đồ họa tích hợp / rời";
            lastScreenTitle = primaryScreen == null ? "Chưa đọc được" : primaryScreen.Resolution + " · " + primaryScreen.Refresh;
            lastScreenSub = primaryScreen == null ? "" : primaryScreen.Description;
            lastBatLevel = snapshot.Battery.Health.HasValue ? (snapshot.Battery.Health.Value >= 85 ? 1 : (snapshot.Battery.Health.Value >= 70 ? 2 : 3)) : 1;
            lastBatTitle = snapshot.Battery.Health.HasValue ? ("Sức khỏe Pin: " + snapshot.Battery.Health.Value + "%") : FirstLine(snapshot.Battery.Text);
            lastBatSub = snapshot.Battery.Text;
            lastDriverErrors = snapshot.DriverIssues.Count;
            lastBatPct = snapshot.Battery.Health;
            glassCards[0].TagText = snapshot.Metrics[0].HasValue ? ("Tải " + snapshot.Metrics[0].Value + "%") : "CPU";
            glassCards[0].ValueText = lastCpuTitle;
            glassCards[0].SubText = lastCpuSub;
            glassCards[0].BarPercent = snapshot.Metrics[0].GetValueOrDefault(35);

            glassCards[1].TagText = snapshot.Metrics[1].HasValue ? ("Dùng " + snapshot.Metrics[1].Value + "%") : "Bộ nhớ";
            glassCards[1].ValueText = lastRamTitle;
            glassCards[1].SubText = lastRamSub;
            glassCards[1].BarPercent = snapshot.Metrics[1].GetValueOrDefault(50);

            glassCards[2].TagText = snapshot.StorageHealth.Summary;
            glassCards[2].ValueText = lastDiskTitle;
            glassCards[2].SubText = lastDiskSub;
            glassCards[2].BarPercent = snapshot.Metrics[2].GetValueOrDefault(40);

            glassCards[3].TagText = primaryScreen == null ? "Màn hình" : primaryScreen.Refresh;
            glassCards[3].ValueText = lastScreenTitle;
            glassCards[3].SubText = lastScreenSub;
            glassCards[3].BarPercent = 100;

            glassCards[4].TagText = snapshot.Battery.Health.HasValue ? "Sức khỏe Pin" : "Nguồn";
            glassCards[4].ValueText = lastBatTitle;
            glassCards[4].SubText = FirstLine(snapshot.Battery.Text);
            glassCards[4].RingPercent = snapshot.Battery.Health;

            glassCards[5].TagText = "Đồ họa";
            glassCards[5].ValueText = lastGpuTitle;
            glassCards[5].SubText = lastGpuSub;
            glassCards[5].BarPercent = 100;
            foreach (var gc in glassCards) gc.Invalidate();

            copy.Enabled = true;
            showcase.Enabled = true;
            lastReading = "Cập nhật lúc " + DateTime.Now.ToString("HH:mm:ss");
            status.Text = lastReading;
        }
        catch (Exception ex) { status.Text = "Làm mới thất bại. " + (lastReading.Length == 0 ? ex.Message : lastReading); }
        finally { refresh.Enabled = true; }
    }

    private void ShowUsage(int index, int? value)
    {
        int percent = Math.Max(0, Math.Min(100, value.GetValueOrDefault()));
        metricValues[index].Text = value.HasValue ? percent + "%" : "—";
        metricBars[index].Value = percent;
        metricBars[index].Visible = value.HasValue;
    }

    private static string FormatMachineName(string brand, string model)
    {
        if (brand.StartsWith("Dell", StringComparison.OrdinalIgnoreCase)) brand = "Dell";
        if (model.StartsWith(brand + " ", StringComparison.OrdinalIgnoreCase) || brand.Length == 0) return model;
        return brand + " " + model;
    }

    private void RenderHardwareCards(TableLayoutPanel cards, KeyValuePair<string, string>[] data, Dictionary<string, string> summaries)
    {
        bool compact = summaries != null;
        var hardwareIcons = new[] { "\uE950", "\uE964", "\uE7F4", "\uEDA2", "\uE8B7", "\uE950", "\uE950", "\uE782" };
        var hardwareColors = new[] { Color.FromArgb(183, 162, 255), Color.FromArgb(142, 199, 255),
            Color.FromArgb(131, 230, 164), Color.FromArgb(255, 151, 149), Color.FromArgb(183, 162, 255),
            Color.FromArgb(142, 199, 255), Color.FromArgb(250, 210, 117), Color.FromArgb(125, 204, 255) };
        var customIcons = new Dictionary<string, HardwareGlyph>
        {
            { "GPU", HardwareGlyph.Gpu }, { "Ổ lưu trữ hệ thống", HardwareGlyph.Drive }, { "Hệ điều hành", HardwareGlyph.Windows }
        };
        cards.SuspendLayout();
        try
        {
            foreach (Control control in cards.Controls.Cast<Control>().ToArray())
            {
                foreach (Control child in control.Controls)
                    foreach (Control label in child.Controls) detailsTip.SetToolTip(label, null);
                control.Dispose();
            }
            for (int i = 0; i < data.Length; i++)
            {
                var item = data[i];
                var card = new MetricCard(Color.FromArgb(43, 47, 64), Color.FromArgb(28, 31, 43), Color.FromArgb(74, 80, 101))
                {
                    Dock = DockStyle.Fill, MinimumSize = new Size(0, 84),
                    Padding = new Padding(14, 12, 14, 10), Margin = new Padding(0, 0, 12, 12)
                };
                var caption = new Label { Text = item.Key, Dock = DockStyle.Top, Height = 24, BackColor = Color.Transparent,
                                          Font = new Font(Font.FontFamily, 10, FontStyle.Bold),
                                          ForeColor = Color.FromArgb(190, 176, 254) };
                var lines = item.Value.Split(new[] { "\r\n" }, StringSplitOptions.None);
                var primary = new Label { Text = lines[0], Dock = DockStyle.Top, Height = 44, BackColor = Color.Transparent,
                                          ForeColor = TextColor,
                                          Font = new Font(Font.FontFamily, 11, FontStyle.Bold) };
                string secondaryText;
                if (!compact) secondaryText = string.Join("\r\n", lines.Skip(1));
                else if (!summaries.TryGetValue(item.Key, out secondaryText)) secondaryText = lines.Skip(1).FirstOrDefault() ?? "";
                var secondary = new Label { Text = secondaryText.Replace(" · ", "\r\n"), Dock = DockStyle.Top,
                    BackColor = Color.Transparent, ForeColor = SecondaryTextColor, Font = new Font(Font.FontFamily, 9) };
                var cardText = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
                detailsTip.SetToolTip(primary, item.Value);
                detailsTip.SetToolTip(secondary, item.Value);
                cardText.Controls.Add(secondary);
                cardText.Controls.Add(primary);
                cardText.Controls.Add(caption);
                card.Controls.Add(cardText);
                HardwareGlyph glyph;
                if (customIcons.TryGetValue(item.Key, out glyph))
                    card.Controls.Add(new HardwareIcon(glyph, hardwareColors[i]) { Width = 42, Dock = DockStyle.Left });
                else
                    card.Controls.Add(new Label { Text = hardwareIcons[i], Width = 31, Dock = DockStyle.Left,
                        Font = new Font("Segoe MDL2 Assets", 16), BackColor = Color.Transparent, ForeColor = hardwareColors[i] });
                cards.Controls.Add(card, i % cards.ColumnCount, i / cards.ColumnCount);
            }
        }
        finally { cards.ResumeLayout(); }
        FitHardwareRows(cards);
    }

    private static void FitHardwareRows(TableLayoutPanel grid)
    {
        if (grid.ClientSize.Width <= 0 || grid.Controls.Count == 0) return;
        int rowCount = (grid.Controls.Count + grid.ColumnCount - 1) / grid.ColumnCount;
        var heights = new int[rowCount];
        grid.SuspendLayout();
        try
        {
            for (int i = 0; i < grid.Controls.Count; i++)
            {
                var card = grid.Controls[i];
                var text = card.Controls[0];
                int width = Math.Max(20, grid.ClientSize.Width / grid.ColumnCount - card.Margin.Horizontal -
                    card.Padding.Horizontal - card.Controls[1].Width - 2);
                int height = card.Padding.Vertical;
                foreach (Label label in text.Controls)
                {
                    label.Height = label.Text.Length == 0 ? 0 : label.GetPreferredSize(new Size(width, 0)).Height + 3;
                    height += label.Height;
                }
                int row = i / grid.ColumnCount;
                heights[row] = Math.Max(heights[row], Math.Max(height, card.MinimumSize.Height) + card.Margin.Vertical);
            }
            grid.RowCount = rowCount;
            while (grid.RowStyles.Count < rowCount) grid.RowStyles.Add(new RowStyle(SizeType.Absolute));
            while (grid.RowStyles.Count > rowCount) grid.RowStyles.RemoveAt(grid.RowStyles.Count - 1);
            for (int row = 0; row < rowCount; row++)
            {
                grid.RowStyles[row].SizeType = SizeType.Absolute;
                grid.RowStyles[row].Height = heights[row];
            }
        }
        finally { grid.ResumeLayout(); }
    }

    private string RenderScreens(List<HardwareDetails.ScreenDetails> screens)
    {
        screenCards.SuspendLayout();
        try
        {
            foreach (Control control in screenCards.Controls.Cast<Control>().ToArray()) control.Dispose();
            if (screens.Count == 0)
            {
                screenCards.Controls.Add(new Label { Text = "Chưa đọc được màn hình.", Dock = DockStyle.Top, Height = 35 });
                return "Chưa đọc được màn hình.";
            }

            foreach (var screen in screens.AsEnumerable().Reverse())
            {
                var card = new MetricCard(Color.FromArgb(43, 47, 64), SurfaceColor, Color.FromArgb(74, 80, 101))
                { Dock = DockStyle.Top, Height = 102, Padding = new Padding(16, 12, 16, 10) };
                var text = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent };
                text.Controls.Add(new Label { Text = screen.Description, Dock = DockStyle.Fill,
                    BackColor = Color.Transparent, ForeColor = SecondaryTextColor });
                text.Controls.Add(new Label { Text = screen.Name, Dock = DockStyle.Top, Height = 26,
                    BackColor = Color.Transparent, ForeColor = TextColor, Font = new Font(Font.FontFamily, 11, FontStyle.Bold) });
                card.Controls.Add(text);
                card.Controls.Add(new Label { Text = "\uE7F4", Dock = DockStyle.Left, Width = 54, TextAlign = ContentAlignment.MiddleLeft,
                    BackColor = Color.Transparent, ForeColor = Color.FromArgb(142, 199, 255), Font = new Font("Segoe MDL2 Assets", 27) });
                screenCards.Controls.Add(card);
            }
            return string.Join("\r\n\r\n", screens.Select(screen => screen.Name + "\r\n" + screen.Description));
        }
        finally { screenCards.ResumeLayout(); }
    }

    private static string CpuGenerationYear(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        var ultra = Regex.Match(name, @"Core(?:\(TM\))?\s+Ultra\s+\d+\s+(\d)\d{2}", RegexOptions.IgnoreCase);
        if (ultra.Success)
        {
            string s = ultra.Groups[1].Value;
            if (s == "1") return "Core Ultra Đời 1 (2024)";
            if (s == "2") return "Core Ultra Đời 2 (2024–2025)";
            return "Core Ultra Đời " + s + " (2025+)";
        }
        var intel = Regex.Match(name, @"i[3579]-(\d{4,5})", RegexOptions.IgnoreCase);
        if (intel.Success)
        {
            string num = intel.Groups[1].Value;
            int gen = num.Length == 5 ? int.Parse(num.Substring(0, 2)) : int.Parse(num.Substring(0, 1));
            var years = new Dictionary<int, string>
            {
                { 4, "2013–2014" }, { 5, "2015" }, { 6, "2015–2016" }, { 7, "2016–2017" },
                { 8, "2017–2018" }, { 9, "2018–2019" }, { 10, "2019–2020" }, { 11, "2020–2021" },
                { 12, "2022" }, { 13, "2023" }, { 14, "2023–2024" }
            };
            string yr;
            return years.TryGetValue(gen, out yr) ? ("Đời " + gen + " (" + yr + ")") : ("Đời " + gen);
        }
        var coreSeries = Regex.Match(name, @"Core(?:\(TM\))?\s+[357]\s+(\d)\d{2}[A-Z]", RegexOptions.IgnoreCase);
        if (coreSeries.Success)
        {
            string s = coreSeries.Groups[1].Value;
            return s == "1" ? "Core Series 1 (2024)" : ("Core Series " + s + " (2025+)");
        }
        var ryzenAi = Regex.Match(name, @"Ryzen\s+AI\s+\d+.*?(\d)\d{2}", RegexOptions.IgnoreCase);
        if (ryzenAi.Success)
            return "Ryzen AI " + ryzenAi.Groups[1].Value + "00 (2024–2025)";
        var ryzen = Regex.Match(name, @"Ryzen\s+[3579]\s+(?:PRO\s+)?(\d)\d{3}", RegexOptions.IgnoreCase);
        if (ryzen.Success)
        {
            string s = ryzen.Groups[1].Value;
            var years = new Dictionary<string, string>
            {
                { "2", "2018" }, { "3", "2019" }, { "4", "2020" }, { "5", "2021" },
                { "6", "2022" }, { "7", "2023" }, { "8", "2024" }, { "9", "2024–2025" }
            };
            string yr;
            return years.TryGetValue(s, out yr) ? ("Ryzen " + s + "000 (" + yr + ")") : ("Ryzen " + s + "000");
        }
        return "";
    }

    private static string FormatClock(uint mhz)
    {
        return mhz == 0 ? "chưa đọc được" : (mhz / 1000d).ToString("0.##") + " GHz";
    }

    private static ulong MemoryLimitKiB(object standard, object extended)
    {
        ulong max = Convert.ToUInt64(extended);
        if (max > 0) return max;
        max = Convert.ToUInt64(standard);
        return max == 0x80000000 ? 0 : max;
    }

    private static string ReadWindowsActivation()
    {
        var status = Read("SELECT LicenseStatus FROM SoftwareLicensingProduct WHERE ApplicationID='55c92734-d682-4d71-983e-d6ec3f16059f'" +
            " AND PartialProductKey IS NOT NULL AND LicenseIsAddon = FALSE", row => row["LicenseStatus"] as uint?)
            .Where(value => value.HasValue).Select(value => value.Value).ToList();
        if (status.Contains(1U)) return "Đã kích hoạt";
        if (status.Count > 0) return "Chưa kích hoạt";
        return "Kích hoạt: chưa xác định";
    }

    private static bool IsDeviceSerial(string value)
    {
        return !string.IsNullOrWhiteSpace(value) &&
            !Regex.IsMatch(value, @"\A(?:0+|none|unknown|default string|system serial number|to be filled by o\.e\.m\.|not specified|n/a)\z",
                RegexOptions.IgnoreCase);
    }

    private static string FormatDiskCapacity(object free, object total)
    {
        if (!UsagePercent(free, total).HasValue) return "";
        double available = Convert.ToDouble(free) / 1000000000d;
        double capacity = Convert.ToDouble(total) / 1000000000d;
        return string.Format("Tổng {0:N1} GB · Dùng {1:N1} GB · Trống {2:N1} GB", capacity, capacity - available, available);
    }

    private sealed class BatteryDetails
    {
        public string Text;
        public int? Health;
    }

    private static BatteryDetails ReadBattery()
    {
        var power = SystemInformation.PowerStatus;
        if ((power.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) != 0 &&
            power.BatteryChargeStatus != BatteryChargeStatus.Unknown)
            return new BatteryDetails { Text = "Máy không có pin." };

        const string scope = @"root\wmi";
        var designed = Read("SELECT * FROM BatteryStaticData", row => new {
            Id = Convert.ToString(row["InstanceName"]),
            Active = Convert.ToBoolean(row["Active"]),
            Design = Convert.ToUInt32(row["DesignedCapacity"]),
            Relative = (Convert.ToUInt32(row["Capabilities"]) & 0x40000000U) != 0
        }, scope).Where(row => row.Active && row.Id != "").GroupBy(row => row.Id, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First()).ToList();
        var full = Read("SELECT * FROM BatteryFullChargedCapacity", row => new {
            Id = Convert.ToString(row["InstanceName"]), Capacity = Convert.ToUInt32(row["FullChargedCapacity"])
        }, scope).ToLookup(row => row.Id, StringComparer.OrdinalIgnoreCase);
        var cycles = Read("SELECT * FROM BatteryCycleCount", row => new {
            Id = Convert.ToString(row["InstanceName"]), Count = row["CycleCount"] as uint?
        }, scope).ToLookup(row => row.Id, StringComparer.OrdinalIgnoreCase);
        var matched = designed.Select(row => new {
            row.Design, row.Relative, Full = full[row.Id].Select(item => item.Capacity).FirstOrDefault(),
            Cycles = cycles[row.Id].Select(item => item.Count).FirstOrDefault()
        }).ToList();

        bool complete = matched.Count > 0 && matched.All(row => row.Design > 0 && row.Design < uint.MaxValue &&
            row.Full > 0 && row.Full < uint.MaxValue);
        bool absolute = matched.Count > 0 && matched.All(row => !row.Relative);
        long design = matched.Sum(row => (long)row.Design);
        long fullCharge = matched.Sum(row => (long)row.Full);
        int? health = complete && (absolute || matched.Count == 1)
            ? Math.Min(100, (int)Math.Round(100d * fullCharge / design)) : (int?)null;

        float charge = power.BatteryLifePercent;
        int seconds = power.BatteryLifeRemaining;
        string remaining = seconds >= 0 ? string.Format("{0} giờ {1:00} phút", seconds / 3600, (seconds / 60) % 60)
            : power.PowerLineStatus == PowerLineStatus.Online ? "đang cắm nguồn" : "chưa có ước tính";
        string chargeText = power.BatteryChargeStatus != BatteryChargeStatus.Unknown && charge >= 0 && charge <= 1
            ? charge.ToString("P0") : "chưa đọc được";
        string designText = absolute && matched.All(row => row.Design > 0 && row.Design < uint.MaxValue)
            ? design.ToString("N0") + " mWh" : "chưa đọc được";
        string fullText = absolute && matched.All(row => row.Full > 0 && row.Full < uint.MaxValue)
            ? fullCharge.ToString("N0") + " mWh" : "chưa đọc được";
        string cycleText = matched.Count > 0 && matched.All(row => row.Cycles.HasValue && row.Cycles.Value < uint.MaxValue)
            ? string.Join(" / ", matched.Select(row => row.Cycles.Value.ToString("N0"))) : "chưa đọc được";
        return new BatteryDetails {
            Health = health,
            Text = "Pin hiện tại: " + chargeText + "  ·  Còn khoảng: " + remaining + "\r\n" +
                "Dung lượng thiết kế: " + designText + "\r\n" +
                "Sạc đầy hiện tại: " + fullText + "\r\n" +
                "Độ chai: " + (health.HasValue ? (100 - health.Value) + "%" : "chưa đọc được") + "\r\n" +
                "Chu kỳ sạc: " + cycleText
        };
    }

    private sealed class BatteryRing : Control
    {
        private int? health;
        public int? Health { set { health = value; Invalidate(); } }

        public BatteryRing()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.ResizeRedraw, true);
            DoubleBuffered = true;
            BackColor = Color.Transparent;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            int size = Math.Min(Width, Height) - 22;
            if (size <= 0) return;
            var bounds = new Rectangle((Width - size) / 2, (Height - size) / 2, size, size);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var track = new Pen(ControlColor, 9))
            using (var fill = new Pen(Color.FromArgb(125, 220, 174), 9))
            {
                e.Graphics.DrawEllipse(track, bounds);
                if (health.HasValue && health.Value > 0)
                    e.Graphics.DrawArc(fill, bounds, -90, health.Value * 3.6f);
            }
            var valueBounds = new Rectangle(bounds.X, bounds.Y + size / 4, size, size / 3);
            using (var valueFont = new Font(Font.FontFamily, 18, FontStyle.Bold))
                TextRenderer.DrawText(e.Graphics, health.HasValue ? health.Value + "%" : "—", valueFont, valueBounds, TextColor,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var captionBounds = new Rectangle(bounds.X, valueBounds.Bottom, size, size / 4);
            TextRenderer.DrawText(e.Graphics, "Sức khỏe pin", Font, captionBounds, SecondaryTextColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    private static string MemoryType(int type)
    {
        switch (type)
        {
            case 24: return "DDR3";
            case 26: return "DDR4";
            case 29: return "LPDDR3";
            case 30: return "LPDDR4";
            case 34: return "DDR5";
            case 35: return "LPDDR5";
            default: return "";
        }
    }

    private static string FormatBiosDate(object value)
    {
        string raw = Convert.ToString(value);
        DateTime date;
        if (raw.Length >= 8 && DateTime.TryParseExact(raw.Substring(0, 8), "yyyyMMdd",
            System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out date))
            return date.ToString("dd/MM/yyyy");
        return "";
    }

    private static List<string> ReadSystemDriveModels(string drive)
    {
        if (!Regex.IsMatch(drive, @"\A[A-Z]:\z", RegexOptions.IgnoreCase)) return new List<string>();
        var partitions = Read("ASSOCIATORS OF {Win32_LogicalDisk.DeviceID='" + drive +
            "'} WHERE AssocClass=Win32_LogicalDiskToPartition", row => Convert.ToString(row["__RELPATH"]));
        return partitions.Where(partition => !string.IsNullOrWhiteSpace(partition))
            .SelectMany(partition => Read("ASSOCIATORS OF {" + partition +
                "} WHERE AssocClass=Win32_DiskDriveToDiskPartition", row => Convert.ToString(row["Model"])))
            .Where(model => !string.IsNullOrWhiteSpace(model)).Distinct().ToList();
    }

    private static KeyValuePair<string, string> Card(string title, IEnumerable<string> values)
    {
        string body = string.Join("\r\n", values.Where(value => !string.IsNullOrWhiteSpace(value)));
        return new KeyValuePair<string, string>(title, string.IsNullOrWhiteSpace(body) ? "Chưa đọc được dữ liệu" : body);
    }

    private static List<T> Read<T>(string query, Func<ManagementObject, T> format, string scope = @"root\cimv2")
    {
        var lines = new List<T>();
        try
        {
            var options = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(4), ReturnImmediately = true, Rewindable = false };
            using (var searcher = new ManagementObjectSearcher(new ManagementScope(scope), new ObjectQuery(query), options))
            using (var results = searcher.Get())
                foreach (ManagementObject row in results)
                    using (row) lines.Add(format(row));
        }
        catch (ManagementException) { }
        catch (UnauthorizedAccessException) { }
        catch (System.Runtime.InteropServices.COMException) { }
        return lines;
    }

    private async Task UpdateApp()
    {
        update.Enabled = false;
        update.Text = "Đang kiểm tra…";
        status.Text = "Đang kiểm tra bản mới…";
        try
        {
            string result = await Task.Run(() => DownloadUpdate());
            if (result == null)
            {
                status.Text = "Bạn đang dùng bản mới nhất (" + AppVersion + ").";
                MessageBox.Show(this, "Bạn đang dùng bản mới nhất (v" + AppVersion + ").", "Cập nhật ứng dụng",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            status.Text = "Đã tải bản mới, đang khởi động lại…";
            Process.Start(result);
            Close();
        }
        catch (Exception ex)
        {
            status.Text = "Không cập nhật được ứng dụng. " + ex.Message;
            MessageBox.Show(this, "Không cập nhật được ứng dụng:\r\n" + ex.Message, "Lỗi cập nhật",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            if (!IsDisposed)
            {
                update.Text = "Cập nhật app";
                update.Enabled = true;
            }
        }
    }

    private static string DownloadUpdate()
    {
        ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
        using (var web = new ReleaseClient())
        {
            string bust = "?t=" + DateTime.UtcNow.Ticks;
            string hash = web.DownloadString(Origin + "/WinDesk.sha256" + bust).Trim().ToLowerInvariant();
            if (!Regex.IsMatch(hash, "\\A[0-9a-f]{64}\\z")) throw new InvalidDataException("Checksum không hợp lệ.");
            if (FileHash(Application.ExecutablePath) == hash) return null;

            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinDesk");
            Directory.CreateDirectory(folder);
            string target = Path.Combine(folder, "WinDesk-" + hash + ".exe");
            if (File.Exists(target) && FileHash(target) == hash) return target;

            string temporary = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                web.DownloadFile(Origin + "/WinDesk.exe" + bust, temporary);
                if (FileHash(temporary) != hash) throw new InvalidDataException("File tải về chưa khớp checksum. Hãy thử lại.");
                if (File.Exists(target)) File.Replace(temporary, target, null);
                else File.Move(temporary, target);
                return target;
            }
            finally { File.Delete(temporary); }
        }
    }

    private static string FileHash(string path)
    {
        using (var stream = File.OpenRead(path))
        using (var hash = SHA256.Create())
            return BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", "").ToLowerInvariant();
    }

    private sealed class ReleaseClient : WebClient
    {
        protected override WebRequest GetWebRequest(Uri address)
        {
            var request = (HttpWebRequest)base.GetWebRequest(address);
            request.Timeout = 15000;
            request.ReadWriteTimeout = 15000;
            request.CachePolicy = new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            return request;
        }
    }

    private static CancellationTokenSource apiStressCts;
    private static volatile bool apiStressActive;

    private static string ToggleStressApi()
    {
        if (apiStressCts != null)
        {
            apiStressCts.Cancel();
            return "{\"active\":false}";
        }
        apiStressCts = new CancellationTokenSource();
        apiStressActive = true;
        var token = apiStressCts.Token;
        int workers = Math.Max(1, Environment.ProcessorCount);
        var tasks = new List<Task>();
        for (int i = 0; i < workers; i++)
        {
            tasks.Add(Task.Run(() =>
            {
                double x = 1.0001;
                while (!token.IsCancellationRequested)
                {
                    x = Math.Sqrt(x * 1.000001 + 1.0);
                    if (x > 1e9) x = 1.0001;
                }
            }, token));
        }
        Task.Run(async () =>
        {
            try { await Task.Delay(30000, token); }
            catch (TaskCanceledException) { }
            finally
            {
                apiStressActive = false;
                if (apiStressCts != null) { apiStressCts.Cancel(); apiStressCts.Dispose(); apiStressCts = null; }
                try { await Task.WhenAll(tasks); } catch { }
            }
        });
        return "{\"active\":true}";
    }

    private static string CheckUpdateApi()
    {
        try
        {
            string result = DownloadUpdate();
            if (result == null)
                return "{\"restarting\":false,\"message\":\"Bạn đang dùng bản mới nhất (v" + AppVersion + ").\"}";
            Process.Start(result);
            return "{\"restarting\":true,\"message\":\"Đã tải bản mới, đang khởi động lại WinDesk…\"}";
        }
        catch (Exception ex)
        {
            return "{\"restarting\":false,\"message\":\"" + LiquidShell.JsonEsc("Không cập nhật được: " + ex.Message) + "\"}";
        }
    }

    private sealed class GpuInfo
    {
        public string RawName;
        public string CleanName;
        public string Driver;
        public ulong VramBytes;
        public bool IsDiscrete;
        public string DisplayLine;
    }

    private static string NormalizeGpuKey(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        return Regex.Replace(name.Replace("(R)", "").Replace("(TM)", ""), @"\s+", " ").Trim().ToLowerInvariant();
    }

    private static bool IsVirtualGpu(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return true;
        string n = name.ToLowerInvariant();
        return n.Contains("microsoft basic") || n.Contains("parsec") || n.Contains("virtual display") || n.Contains("citrix") || n.Contains("remote display");
    }

    private static bool LooksDiscreteGpu(string name, ulong vramBytes)
    {
        if (vramBytes >= 1610612736UL) return true; // >= 1.5 GiB dedicated VRAM
        string n = (name ?? "").ToLowerInvariant();
        return n.Contains("nvidia") || n.Contains("geforce") || n.Contains("rtx") || n.Contains("gtx")
            || n.Contains("quadro") || n.Contains("radeon rx") || n.Contains("radeon pro")
            || n.Contains("arc a") || n.Contains("arc b");
    }

    private static string CleanCpuRetail(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "CPU";
        string s = raw.Replace("(R)", "").Replace("(TM)", "").Replace("CPU", "").Replace("@", "");
        s = Regex.Replace(s, @"^\d+(st|nd|rd|th)\s+Gen\s+", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\bIntel\s+", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\bAMD\s+", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\bwith\s+Radeon.*$", "", RegexOptions.IgnoreCase);
        s = Regex.Replace(s, @"\s+", " ").Trim();
        return s;
    }

    private static string RoundRetailGb(double gb)
    {
        if (gb <= 0) return "";
        if (gb >= 3600) return "4TB";
        if (gb >= 1750) return "2TB";
        if (gb >= 880) return "1TB";
        if (gb >= 440 && gb <= 540) return "512GB";
        if (gb >= 220 && gb <= 275) return "256GB";
        if (gb >= 110 && gb <= 140) return "128GB";
        return Math.Round(gb).ToString("0") + "GB";
    }

    private static string RoundVramGb(ulong bytes)
    {
        if (bytes < 1073741824UL) return "";
        double gb = bytes / 1073741824d;
        int[] std = new[] { 1, 2, 3, 4, 6, 8, 10, 12, 16, 20, 24, 32, 48 };
        foreach (int v in std)
            if (Math.Abs(gb - v) <= 0.35) return v + "GB";
        return Math.Round(gb, 1).ToString("0.#") + "GB";
    }

    private static string ShortScreenLabel(string res, string refresh)
    {
        if (string.IsNullOrWhiteSpace(res)) return "Chưa đọc được";
        string tag = res;
        if (res.Contains("3840 × 2160") || res.Contains("3840 × 2400")) tag = "4K UHD";
        else if (res.Contains("2880 × 1800") || res.Contains("2560 × 1600") || res.Contains("2560 × 1440")) tag = "2K QHD";
        else if (res.Contains("1920 × 1200")) tag = "FHD+";
        else if (res.Contains("1920 × 1080")) tag = "Full HD";
        else if (res.Contains("1366 × 768")) tag = "HD";
        return string.IsNullOrWhiteSpace(refresh) ? tag : (tag + " · " + refresh);
    }

    private static List<GpuInfo> ReadAllGpus()
    {
        var dxgi = HardwareDetails.ReadVideoMemory();
        var reg = HardwareDetails.ReadRegistryVideoMemory();

        Func<string, ulong> findVram = raw =>
        {
            ulong b;
            if (dxgi.TryGetValue(raw, out b) && b > 0) return b;
            if (reg.TryGetValue(raw, out b) && b > 0) return b;
            string key = NormalizeGpuKey(raw);
            foreach (var kv in dxgi)
                if (NormalizeGpuKey(kv.Key) == key && kv.Value > 0) return kv.Value;
            foreach (var kv in reg)
                if (NormalizeGpuKey(kv.Key) == key && kv.Value > 0) return kv.Value;
            return 0;
        };

        var wmiList = Read("SELECT Name,DriverVersion,AdapterRAM FROM Win32_VideoController", row =>
        {
            string raw = Convert.ToString(row["Name"]).Trim();
            string clean = Regex.Replace(raw.Replace("(R)", "").Replace("(TM)", ""), @"\s+", " ").Trim();
            string driver = Convert.ToString(row["DriverVersion"]).Trim();
            ulong vram = findVram(raw);
            if (vram == 0 && row["AdapterRAM"] != null)
            {
                try
                {
                    ulong wmiRam = Convert.ToUInt64(row["AdapterRAM"]);
                    if (wmiRam > 0 && wmiRam < 4293918720UL) vram = wmiRam;
                }
                catch { }
            }
            bool discrete = LooksDiscreteGpu(clean, vram);
            string vramText = vram >= 1073741824UL
                ? Math.Round(vram / 1073741824d, 1).ToString("0.#") + " GB VRAM riêng"
                : (vram >= 134217728UL ? Math.Round(vram / 1048576d, 0).ToString("0") + " MB VRAM riêng" : "VRAM tích hợp / chia sẻ");
            return new GpuInfo
            {
                RawName = raw,
                CleanName = clean,
                Driver = driver,
                VramBytes = vram,
                IsDiscrete = discrete,
                DisplayLine = clean + "\r\n" + vramText + (string.IsNullOrEmpty(driver) ? "" : " · Driver " + driver)
            };
        });

        // Also include any DXGI discrete adapter that WMI missed
        foreach (var kv in dxgi)
        {
            if (IsVirtualGpu(kv.Key)) continue;
            string key = NormalizeGpuKey(kv.Key);
            if (!wmiList.Any(g => NormalizeGpuKey(g.RawName) == key))
            {
                string clean = Regex.Replace(kv.Key.Replace("(R)", "").Replace("(TM)", ""), @"\s+", " ").Trim();
                bool discrete = LooksDiscreteGpu(clean, kv.Value);
                string vramText = kv.Value >= 1073741824UL
                    ? Math.Round(kv.Value / 1073741824d, 1).ToString("0.#") + " GB VRAM riêng"
                    : "VRAM tích hợp / chia sẻ";
                wmiList.Add(new GpuInfo
                {
                    RawName = kv.Key,
                    CleanName = clean,
                    Driver = "",
                    VramBytes = kv.Value,
                    IsDiscrete = discrete,
                    DisplayLine = clean + "\r\n" + vramText
                });
            }
        }

        var real = wmiList.Where(g => !IsVirtualGpu(g.RawName)).ToList();
        var list = real.Count > 0 ? real : wmiList;
        return list
            .OrderByDescending(g => g.IsDiscrete ? 1 : 0)
            .ThenByDescending(g => g.VramBytes)
            .ToList();
    }

    private static string CollectSnapshotJson()
    {
        var usage = HardwareDetails.ReadUsage();
        var processors = Read("SELECT Name,NumberOfCores,NumberOfLogicalProcessors,LoadPercentage,CurrentClockSpeed,MaxClockSpeed FROM Win32_Processor",
            row => new { Name = Convert.ToString(row["Name"]).Trim(), Cores = row["NumberOfCores"],
                         Threads = row["NumberOfLogicalProcessors"], Load = row["LoadPercentage"] as ushort?,
                         Clock = Convert.ToUInt32(row["CurrentClockSpeed"]), MaxClock = Convert.ToUInt32(row["MaxClockSpeed"]) });
        var loads = processors.Where(cpu => cpu.Load.HasValue).Select(cpu => (int)cpu.Load.Value).ToArray();
        int? cpuUsage = loads.Length == 0 ? usage[0] : Math.Max(0, Math.Min(100, (int)Math.Round(loads.Average())));

        var memory = Read("SELECT TotalVisibleMemorySize,FreePhysicalMemory,Caption,BuildNumber,OSArchitecture FROM Win32_OperatingSystem",
            row => new { Total = row["TotalVisibleMemorySize"], Free = row["FreePhysicalMemory"],
                         Caption = Convert.ToString(row["Caption"]), Build = Convert.ToString(row["BuildNumber"]),
                         Architecture = Convert.ToString(row["OSArchitecture"]) }).FirstOrDefault();
        string systemDrive = Path.GetPathRoot(Environment.SystemDirectory);
        var drives = Read("SELECT DeviceID,FreeSpace,Size FROM Win32_LogicalDisk WHERE DriveType=3",
            row => new { Name = Convert.ToString(row["DeviceID"]), Free = row["FreeSpace"], Total = row["Size"] });
        var disk = drives.FirstOrDefault(drive => string.Equals(drive.Name + @"\", systemDrive, StringComparison.OrdinalIgnoreCase));
        int? ramUsage = (memory == null ? null : UsagePercent(memory.Free, memory.Total)) ?? usage[1];
        int? diskUsage = (disk == null ? null : UsagePercent(disk.Free, disk.Total)) ?? usage[2];
        string diskNotes = disk == null ? "" : FormatDiskCapacity(disk.Free, disk.Total);

        var computers = Read("SELECT Manufacturer,Model FROM Win32_ComputerSystem",
            row => new { Brand = Convert.ToString(row["Manufacturer"]).Trim(), Model = Convert.ToString(row["Model"]).Trim() });
        var computer = computers.FirstOrDefault(item => IsDeviceSerial(item.Model) &&
            !string.Equals(item.Model, "System Product Name", StringComparison.OrdinalIgnoreCase));
        string model = computer == null ? Environment.MachineName : FormatMachineName(computer.Brand, computer.Model);
        bool dell5510 = computer != null && computer.Brand.StartsWith("Dell", StringComparison.OrdinalIgnoreCase) &&
            string.Equals(computer.Model, "Latitude 5510", StringComparison.OrdinalIgnoreCase);

        string windows = memory == null ? "Windows" : memory.Caption;
        string windowsFacts = memory == null ? "" : string.Join(" · ", new[] { memory.Architecture,
            string.IsNullOrEmpty(memory.Build) ? "" : "Build " + memory.Build }.Where(v => !string.IsNullOrEmpty(v)));

        var modules = Read("SELECT Capacity,SMBIOSMemoryType,ConfiguredClockSpeed,FormFactor FROM Win32_PhysicalMemory",
            row => new { Capacity = Convert.ToUInt64(row["Capacity"]), Type = Convert.ToInt32(row["SMBIOSMemoryType"]),
                         Speed = Convert.ToUInt32(row["ConfiguredClockSpeed"]), FormFactor = Convert.ToInt32(row["FormFactor"]) });
        double ramGiB = modules.Sum(m => (double)m.Capacity) / 1073741824;
        if (ramGiB == 0 && memory != null) ramGiB = Convert.ToDouble(memory.Total) / 1048576;
        var ramTypes = modules.Select(m => MemoryType(m.Type)).Where(t => t != "").Distinct().ToArray();
        var ramSpeeds = modules.Select(m => m.Speed).Where(s => s != 0).Distinct().OrderBy(s => s).ToArray();
        string ramSpec = ramGiB > 0 ? ramGiB.ToString("0.#") + " GiB" : "RAM";
        if (ramTypes.Length > 0) ramSpec += " " + string.Join(" / ", ramTypes);

        var memoryArrays = Read("SELECT MemoryDevices,MaxCapacity,MaxCapacityEx FROM Win32_PhysicalMemoryArray WHERE Use=3",
            row => new { Slots = Convert.ToInt32(row["MemoryDevices"]), MaximumKiB = MemoryLimitKiB(row["MaxCapacity"], row["MaxCapacityEx"]) });
        int totalSlots = memoryArrays.Sum(a => a.Slots);
        double maxRam = memoryArrays.Sum(a => (double)a.MaximumKiB) / 1048576;
        bool fixedRam = modules.Count > 0 && modules.Count == totalSlots &&
            modules.All(m => m.FormFactor == 14 || m.FormFactor == 21 || m.FormFactor == 22);
        bool lpddr = ramTypes.Any(t => t.StartsWith("LPDDR", StringComparison.OrdinalIgnoreCase));
        string ramSlots = (fixedRam || (lpddr && modules.Count >= 4))
            ? "RAM hàn onboard · Không có khe rời"
            : (modules.Count == 0 ? "" : "Đã gắn " + modules.Count + " khe" + (totalSlots >= modules.Count ? " · Còn trống " + (totalSlots - modules.Count) + " khe" : ""));
        double extraRam = Math.Max(0, maxRam - ramGiB);
        string ramUpgrade = dell5510 ? "Có thể nâng cấp tối đa 32 GB DDR4 (Dell)" : (fixedRam || lpddr) ? "Không nâng cấp được"
            : memoryArrays.Count > 0 && memoryArrays.All(a => a.MaximumKiB > 0) && maxRam >= ramGiB
                ? (extraRam >= 1 ? "Nâng cấp tối đa " + maxRam.ToString("0.#") + " GB (+" + extraRam.ToString("0.#") + " GB)" : "Đã đạt tối đa " + maxRam.ToString("0.#") + " GB")
                : "";

        var diskModels = disk == null ? new List<string>() : ReadSystemDriveModels(disk.Name);
        string diskSpec = disk == null ? "" : disk.Name + " · " + (Convert.ToDouble(disk.Total) / 1000000000).ToString("0.#") + " GB";
        if (diskModels.Count > 0) diskSpec = string.Join(" / ", diskModels) + " · " + diskSpec;

        var gpus = ReadAllGpus();
        var video = gpus.Select(g => g.DisplayLine).ToList();

        string serial = Read("SELECT SerialNumber FROM Win32_BIOS", row => Convert.ToString(row["SerialNumber"]).Trim()).FirstOrDefault(IsDeviceSerial)
            ?? Read("SELECT IdentifyingNumber FROM Win32_ComputerSystemProduct", row => Convert.ToString(row["IdentifyingNumber"]).Trim()).FirstOrDefault(IsDeviceSerial);
        var battery = ReadBattery();
        var screens = HardwareDetails.ReadScreens();
        var primaryScreen = screens.FirstOrDefault(s => s.Name.EndsWith(" (chính)", StringComparison.Ordinal)) ?? screens.FirstOrDefault();
        var storageHealth = HardwareTester.ReadStorageHealth();
        var driverIssues = HardwareTester.CheckDriverIssues();
        string activation = ReadWindowsActivation();

        string cpuRaw = string.Join(" / ", processors.Select(c => c.Name)).Replace("(R)", "").Replace("(TM)", "").Replace("  ", " ").Trim();
        string cpuTitle = string.Join(" / ", processors.Select(c => CleanCpuRetail(c.Name)));
        string cpuSub = string.Join(" · ", processors.Select(c =>
        {
            string gen = CpuGenerationYear(c.Name).Replace("Đời ", "Thế hệ ");
            return (gen != "" ? gen + " · " : "") + c.Cores + " nhân " + c.Threads + " luồng";
        }));
        string ramTitle = (ramGiB > 0 ? Math.Round(ramGiB).ToString("0") + "GB" : "RAM") + (ramTypes.Length > 0 ? " " + string.Join("/", ramTypes) : "");
        string ramSub = string.Join(" · ", new[] { ramSlots, ramUpgrade, ramSpeeds.Length > 0 ? string.Join("/", ramSpeeds) + " MHz" : "" }.Where(v => !string.IsNullOrWhiteSpace(v)));
        double diskTotalGb = disk == null ? 0 : (Convert.ToDouble(disk.Total) / 1000000000.0);
        double diskFreeGb = disk == null ? 0 : (Convert.ToDouble(disk.Free) / 1000000000.0);
        bool isNvme = (diskSpec + " " + storageHealth.Details).IndexOf("NVMe", StringComparison.OrdinalIgnoreCase) >= 0;
        bool isHdd = storageHealth.Details.IndexOf("HDD", StringComparison.OrdinalIgnoreCase) >= 0 && storageHealth.Details.IndexOf("SSD", StringComparison.OrdinalIgnoreCase) < 0;
        string diskType = isNvme ? "SSD NVMe" : (isHdd ? "HDD" : "SSD");
        string diskTitle = (diskTotalGb > 0 ? RoundRetailGb(diskTotalGb) + " " + diskType : diskSpec);
        string diskSub = (diskTotalGb > 0 ? ("Trống " + Math.Round(diskFreeGb) + "GB / " + Math.Round(diskTotalGb) + "GB · ") : "") + storageHealth.Summary;
        string scrTitle = primaryScreen == null ? "Chưa đọc được" : ShortScreenLabel(primaryScreen.Resolution, primaryScreen.Refresh);
        string scrSub = primaryScreen == null ? "" : string.Join(" · ", new[] {
            primaryScreen.Resolution,
            (primaryScreen.Panel != "chưa xác định" && !string.IsNullOrWhiteSpace(primaryScreen.Panel)) ? primaryScreen.Panel : "",
            !string.IsNullOrWhiteSpace(primaryScreen.Gamut) ? primaryScreen.Gamut.Replace(" (ước tính từ EDID)", "") : ""
        }.Where(v => !string.IsNullOrWhiteSpace(v)));
        string batTitle = battery.Health.HasValue ? ("Pin " + battery.Health.Value + "%") : FirstLine(battery.Text);
        string batSub = FirstLine(battery.Text);
        string gpuVramShort = gpus.Count > 0 ? RoundVramGb(gpus[0].VramBytes) : "";
        string gpuClean = gpus.Count > 0 ? Regex.Replace(gpus[0].CleanName, @"^(NVIDIA|AMD)\s+", "", RegexOptions.IgnoreCase) : "GPU";
        string gpuTitle = gpus.Count > 0 ? (gpuClean + (gpuVramShort != "" ? " " + gpuVramShort : "")) : "GPU";
        string gpuSub = gpus.Count > 1
            ? ("Card rời + " + string.Join(" + ", gpus.Skip(1).Select(g => g.CleanName)))
            : (gpus.Count == 1 ? (gpus[0].IsDiscrete ? "Card đồ họa rời" : "Đồ họa tích hợp") : "");

        // Badges
        var badges = new List<string>();
        if (battery.Health.HasValue)
        {
            string bCls = battery.Health.Value >= 85 ? "ok" : (battery.Health.Value >= 70 ? "warn" : "bad");
            badges.Add("{\"cls\":\"" + bCls + "\",\"text\":\"Pin: " + battery.Health.Value + "%\"}");
        }
        string sCls = storageHealth.Level == 1 ? "ok" : (storageHealth.Level == 2 ? "warn" : (storageHealth.Level == 3 ? "bad" : ""));
        badges.Add("{\"cls\":\"" + sCls + "\",\"text\":\"" + LiquidShell.JsonEsc(storageHealth.Summary) + "\"}");
        badges.Add("{\"cls\":\"" + (driverIssues.Count == 0 ? "ok" : "bad") + "\",\"text\":\"" + (driverIssues.Count == 0 ? "Driver: Sạch" : "Driver: " + driverIssues.Count + " lỗi") + "\"}");
        bool winOk = !string.IsNullOrWhiteSpace(activation) && activation.IndexOf("Đã kích hoạt", StringComparison.OrdinalIgnoreCase) >= 0;
        badges.Add("{\"cls\":\"" + (winOk ? "ok" : "warn") + "\",\"text\":\"" + LiquidShell.JsonEsc(windows + " · " + activation) + "\"}");
        if (!string.IsNullOrWhiteSpace(serial))
            badges.Add("{\"cls\":\"\",\"text\":\"Serial: " + LiquidShell.JsonEsc(serial) + "\"}");

        // Details grid
        var details = new List<string>();
        Action<string, string> addDet = (k, v) =>
            details.Add("{\"k\":\"" + LiquidShell.JsonEsc(k) + "\",\"v\":\"" + LiquidShell.JsonEsc(v) + "\"}");
        addDet("CPU", cpuTitle + "\n" + cpuSub);
        addDet("RAM", ramSpec + "\n" + ramSub);
        addDet("Ổ cứng & Sức khỏe SMART", diskSpec + "\n" + diskNotes + "\n" + storageHealth.Details);
        addDet("GPU (Đồ họa)", string.Join("\n\n", video));
        addDet("Màn hình", string.Join("\n\n", screens.Select(s => s.Name + "\n" + s.Description)));
        addDet("Pin & Nguồn", battery.Text);
        addDet("Hệ điều hành & Serial", windows + "\n" + windowsFacts + "\n" + activation + (string.IsNullOrWhiteSpace(serial) ? "" : "\nSerial: " + serial));
        addDet("Tình trạng Driver", driverIssues.Count == 0 ? "Không phát hiện lỗi driver (Device Manager sạch)." : string.Join("\n", driverIssues));

        string salesPost = string.Join("\r\n", new[]
        {
            "💻 " + model,
            "• CPU: " + cpuTitle + " (" + cpuSub + ")",
            "• RAM: " + ramSpec + (ramSlots != "" ? " · " + ramSlots : ""),
            "• Ổ cứng: " + diskSpec + " (" + storageHealth.Summary + ")",
            "• Màn hình: " + scrTitle,
            "• GPU: " + gpuTitle,
            "• Pin: " + batTitle + " · " + batSub,
            string.IsNullOrWhiteSpace(serial) ? "" : "• Serial: " + serial,
            "———————————————",
            "🏪 HOÀNG PHÁT 360 · Tổng đài: 1900.2018 · hoangphat360.vn",
            "📍 CN1: 358–360 Trần Hưng Đạo, Q.5 (0707.62.1818)",
            "📍 CN2: 114 Tôn Thất Tùng, Q.1 (0707.67.1818)",
            "📍 CN3: 485A Nguyễn Thị Thập, Q.7 (0907.610.620)"
        }.Where(x => !string.IsNullOrEmpty(x)));

        string rawReport = string.Join("\r\n\r\n", new[]
        {
            model + (string.IsNullOrWhiteSpace(serial) ? "" : " · Serial: " + serial),
            "CPU: " + cpuTitle + " (" + cpuSub + ")",
            "RAM: " + ramSpec + " · " + ramSub,
            "Ổ cứng: " + diskSpec + "\r\n" + storageHealth.Details,
            "Màn hình: " + scrTitle + "\r\n" + scrSub,
            "Pin: " + battery.Text,
            "GPU: " + gpuSub,
            "Hệ điều hành: " + windows + " · " + windowsFacts + " · " + activation
        });

        var sb = new System.Text.StringBuilder();
        sb.Append("{");
        sb.Append("\"model\":\"").Append(LiquidShell.JsonEsc(model)).Append("\",");
        sb.Append("\"cpuPct\":").Append(cpuUsage.HasValue ? cpuUsage.Value.ToString() : "null").Append(",");
        sb.Append("\"cpuTitle\":\"").Append(LiquidShell.JsonEsc(cpuTitle)).Append("\",");
        sb.Append("\"cpuSub\":\"").Append(LiquidShell.JsonEsc(cpuSub)).Append("\",");
        sb.Append("\"ramPct\":").Append(ramUsage.HasValue ? ramUsage.Value.ToString() : "null").Append(",");
        sb.Append("\"ramTitle\":\"").Append(LiquidShell.JsonEsc(ramTitle)).Append("\",");
        sb.Append("\"ramSub\":\"").Append(LiquidShell.JsonEsc(ramSub)).Append("\",");
        sb.Append("\"diskPct\":").Append(diskUsage.HasValue ? diskUsage.Value.ToString() : "null").Append(",");
        sb.Append("\"diskBadge\":\"").Append(LiquidShell.JsonEsc(storageHealth.Summary)).Append("\",");
        sb.Append("\"diskTitle\":\"").Append(LiquidShell.JsonEsc(diskTitle)).Append("\",");
        sb.Append("\"diskSub\":\"").Append(LiquidShell.JsonEsc(diskSub)).Append("\",");
        sb.Append("\"scrBadge\":\"").Append(LiquidShell.JsonEsc(primaryScreen == null ? "" : primaryScreen.Refresh)).Append("\",");
        sb.Append("\"scrTitle\":\"").Append(LiquidShell.JsonEsc(scrTitle)).Append("\",");
        sb.Append("\"scrSub\":\"").Append(LiquidShell.JsonEsc(scrSub)).Append("\",");
        sb.Append("\"batPct\":").Append(battery.Health.HasValue ? battery.Health.Value.ToString() : "null").Append(",");
        sb.Append("\"batTitle\":\"").Append(LiquidShell.JsonEsc(batTitle)).Append("\",");
        sb.Append("\"batSub\":\"").Append(LiquidShell.JsonEsc(batSub)).Append("\",");
        sb.Append("\"gpuTitle\":\"").Append(LiquidShell.JsonEsc(gpuTitle)).Append("\",");
        sb.Append("\"gpuSub\":\"").Append(LiquidShell.JsonEsc(gpuSub)).Append("\",");
        sb.Append("\"stressActive\":").Append(apiStressActive ? "true" : "false").Append(",");
        sb.Append("\"badges\":[").Append(string.Join(",", badges)).Append("],");
        sb.Append("\"details\":[").Append(string.Join(",", details)).Append("],");
        sb.Append("\"salesPost\":\"").Append(LiquidShell.JsonEsc(salesPost)).Append("\",");
        sb.Append("\"rawReport\":\"").Append(LiquidShell.JsonEsc(rawReport)).Append("\"");
        sb.Append("}");
        return sb.ToString();
    }

}
