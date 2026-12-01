using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Management;
using System.Media;
using System.Net;
using System.Text;
using System.Windows.Forms;

internal static class HardwareTester
{
    private static SoundPlayer activePlayer;
    private static MemoryStream activeStream;

    public static void ShowScreenTest(Form owner)
    {
        using (var form = new ScreenTestForm())
            form.ShowDialog(owner);
    }

    public static void ShowKeyboardTest(Form owner, Font baseFont)
    {
        using (var form = new KeyboardTestForm(baseFont))
            form.ShowDialog(owner);
    }

    public static void PlaySpeakerTone(int channel)
    {
        StopSpeakerTone();
        activeStream = BuildToneWav(channel);
        activePlayer = new SoundPlayer(activeStream);
        activePlayer.Play();
    }

    public static void StopSpeakerTone()
    {
        if (activePlayer != null)
        {
            try { activePlayer.Stop(); } catch { }
            activePlayer.Dispose();
            activePlayer = null;
        }
        if (activeStream != null)
        {
            activeStream.Dispose();
            activeStream = null;
        }
    }

    public static List<string> CheckDriverIssues()
    {
        var issues = new List<string>();
        try
        {
            using (var searcher = new ManagementObjectSearcher(
                @"root\cimv2",
                "SELECT Name, ConfigManagerErrorCode FROM Win32_PnPEntity WHERE ConfigManagerErrorCode != 0"))
            using (var results = searcher.Get())
            {
                foreach (ManagementObject item in results)
                {
                    using (item)
                    {
                        string name = Convert.ToString(item["Name"]);
                        string code = Convert.ToString(item["ConfigManagerErrorCode"]);
                        if (string.IsNullOrWhiteSpace(name)) name = "Thiết bị chưa xác định";
                        issues.Add(name.Trim() + " (Mã lỗi " + code + ")");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            issues.Add("Không đọc được danh sách driver: " + ex.Message);
        }
        return issues;
    }

    public static string ExportReportHtml(
        string appVersion,
        string machineModel,
        string reportText,
        IEnumerable<KeyValuePair<string, string>> checklist,
        string driverSummary)
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            folder = Path.GetTempPath();

        string safeModel = SanitizeFileName(string.IsNullOrWhiteSpace(machineModel) ? Environment.MachineName : machineModel);
        string fileName = "Phieu-Test-HP360-" + safeModel + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".html";
        string fullPath = Path.Combine(folder, fileName);

        var rows = new StringBuilder();
        foreach (var item in checklist)
        {
            string badgeClass = item.Value == "Đạt" ? "pass" : (item.Value == "Lỗi" ? "fail" : "pending");
            rows.Append("<tr><td>")
                .Append(WebUtility.HtmlEncode(item.Key))
                .Append("</td><td><span class=\"badge ")
                .Append(badgeClass)
                .Append("\">")
                .Append(WebUtility.HtmlEncode(item.Value))
                .Append("</span></td></tr>");
        }

        string html = "<!doctype html><html lang=\"vi\"><head><meta charset=\"utf-8\">"
            + "<title>Phiếu Kiểm Định Máy · HoangPhat360.Vn</title><style>"
            + "*{box-sizing:border-box}body{margin:0;padding:24px;background:#f3f5fa;color:#17223b;font:14px/1.6 'Segoe UI',system-ui,sans-serif}"
            + ".sheet{max-width:860px;margin:0 auto;background:#fff;border:1px solid #dce2f0;border-top:6px solid #5940c2;border-radius:12px;padding:28px 32px;box-shadow:0 8px 30px rgba(23,34,59,.08)}"
            + ".top{display:flex;justify-content:space-between;align-items:flex-start;gap:16px;border-bottom:1px solid #e6ebf5;padding-bottom:16px;margin-bottom:20px}"
            + "h1{margin:0;font-size:22px;color:#17223b}h2{font-size:15px;margin:22px 0 10px;color:#5940c2;text-transform:uppercase;letter-spacing:.4px}"
            + ".brand{font-weight:700;color:#5940c2;font-size:13px;letter-spacing:.3px}.meta{color:#5c6680;font-size:13px;text-align:right}"
            + "table{width:100%;border-collapse:collapse;margin-top:8px}th,td{text-align:left;padding:9px 12px;border-bottom:1px solid #edf0f7}"
            + "th{background:#f7f8fc;color:#4a5568;font-size:13px}.badge{display:inline-block;padding:2px 10px;border-radius:999px;font-weight:700;font-size:12px}"
            + ".pass{background:#dcfce7;color:#166534}.fail{background:#fee2e2;color:#991b1b}.pending{background:#e2e8f0;color:#475569}"
            + "pre{background:#f7f8fc;border:1px solid #e2e8f0;border-radius:8px;padding:14px;white-space:pre-wrap;font:13px/1.55 Consolas,'Courier New',monospace;margin:0}"
            + ".driver{background:#f7f8fc;border-left:4px solid #5940c2;padding:10px 14px;border-radius:6px;white-space:pre-wrap}"
            + ".actions{margin-top:20px;display:flex;gap:10px}.btn{background:#5940c2;color:#fff;border:0;padding:10px 18px;border-radius:8px;font-weight:700;cursor:pointer}"
            + "@media print{body{background:#fff;padding:0}.sheet{box-shadow:none;border:0;padding:0}.actions{display:none}}"
            + "</style></head><body><div class=\"sheet\">"
            + "<div class=\"top\"><div><div class=\"brand\">HOANGPHAT360.VN</div><h1>Phiếu Kiểm Định Phần Cứng</h1>"
            + "<div style=\"color:#4a5568;margin-top:4px\">" + WebUtility.HtmlEncode(machineModel) + "</div></div>"
            + "<div class=\"meta\">Ngày test: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "<br>WinDesk v" + WebUtility.HtmlEncode(appVersion) + "</div></div>"
            + "<h2>1. Kết quả test nhanh tại cửa hàng</h2>"
            + "<table><thead><tr><th>Hạng mục kiểm tra</th><th>Trạng thái</th></tr></thead><tbody>" + rows + "</tbody></table>"
            + "<h2>2. Tình trạng Driver (Device Manager)</h2>"
            + "<div class=\"driver\">" + WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(driverSummary) ? "Chưa quét driver." : driverSummary) + "</div>"
            + "<h2>3. Thông số hệ thống chi tiết</h2>"
            + "<pre>" + WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(reportText) ? "Chưa đọc được thông số máy." : reportText) + "</pre>"
            + "<div class=\"actions\"><button class=\"btn\" onclick=\"window.print()\">In phiếu / Lưu PDF</button></div>"
            + "</div></body></html>";

        File.WriteAllText(fullPath, html, Encoding.UTF8);
        return fullPath;
    }

    private static string SanitizeFileName(string text)
    {
        var sb = new StringBuilder();
        foreach (char c in text)
        {
            if (char.IsLetterOrDigit(c) || c == '-' || c == '_') sb.Append(c);
            else if (char.IsWhiteSpace(c)) sb.Append('-');
        }
        string clean = sb.ToString().Trim('-');
        if (clean.Length > 32) clean = clean.Substring(0, 32);
        return clean.Length == 0 ? "PC" : clean;
    }

    private static MemoryStream BuildToneWav(int channel)
    {
        const int sampleRate = 44100;
        const int channels = 2;
        const int bitsPerSample = 16;
        double durationSec = 1.2;
        int totalSamples = (int)(sampleRate * durationSec);
        int dataBytes = totalSamples * channels * (bitsPerSample / 8);

        var stream = new MemoryStream(44 + dataBytes);
        var writer = new BinaryWriter(stream, Encoding.ASCII, true);
        writer.Write(Encoding.ASCII.GetBytes("RIFF"));
        writer.Write(36 + dataBytes);
        writer.Write(Encoding.ASCII.GetBytes("WAVE"));
        writer.Write(Encoding.ASCII.GetBytes("fmt "));
        writer.Write(16);
        writer.Write((short)1);
        writer.Write((short)channels);
        writer.Write(sampleRate);
        writer.Write(sampleRate * channels * (bitsPerSample / 8));
        writer.Write((short)(channels * (bitsPerSample / 8)));
        writer.Write((short)bitsPerSample);
        writer.Write(Encoding.ASCII.GetBytes("data"));
        writer.Write(dataBytes);

        for (int i = 0; i < totalSamples; i++)
        {
            double t = (double)i / sampleRate;
            double freq = t < 0.55 ? 523.25 : 659.25;
            double envelope = 1.0;
            if (t < 0.03) envelope = t / 0.03;
            else if (t > durationSec - 0.08) envelope = Math.Max(0, (durationSec - t) / 0.08);
            else if (t > 0.52 && t < 0.58) envelope = 0.25;

            short sample = (short)(Math.Sin(2.0 * Math.PI * freq * t) * 14000 * envelope);
            short left = channel <= 0 ? sample : (short)0;
            short right = channel >= 0 ? sample : (short)0;
            writer.Write(left);
            writer.Write(right);
        }

        writer.Dispose();
        stream.Position = 0;
        return stream;
    }

    private sealed class ScreenTestForm : Form
    {
        private readonly Color[] colors = new[]
        {
            Color.FromArgb(255, 0, 0),
            Color.FromArgb(0, 255, 0),
            Color.FromArgb(0, 0, 255),
            Color.White,
            Color.Black,
            Color.FromArgb(128, 128, 128),
            Color.Transparent
        };
        private readonly string[] labels = new[]
        {
            "1/7 · ĐỎ (Soi điểm chết / đốm tối)",
            "2/7 · XANH LÁ (Soi điểm chết / ám màu)",
            "3/7 · XANH DƯƠNG (Soi điểm chết)",
            "4/7 · TRẮNG (Soi ám vàng / đốm sáng / bụi màn)",
            "5/7 · ĐEN (Soi hở sáng viền / điểm sáng)",
            "6/7 · XÁM 50% (Soi bóng mờ / lưu ảnh)",
            "7/7 · DẢI MÀU (Soi chuyển sắc)"
        };
        private int index;
        private bool showHint = true;

        public ScreenTestForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            Cursor = Cursors.Hand;

            Click += (s, e) => NextStep();
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.Left || e.KeyCode == Keys.Back) PrevStep();
                else if (e.KeyCode == Keys.H) { showHint = !showHint; Invalidate(); }
                else NextStep();
            };
        }

        private void NextStep()
        {
            if (index + 1 >= colors.Length) { Close(); return; }
            index++;
            Invalidate();
        }

        private void PrevStep()
        {
            if (index > 0) { index--; Invalidate(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (index == colors.Length - 1)
            {
                using (var brush = new LinearGradientBrush(ClientRectangle, Color.Red, Color.Blue, LinearGradientMode.Horizontal))
                {
                    var blend = new ColorBlend
                    {
                        Colors = new[] { Color.Red, Color.Yellow, Color.Lime, Color.Cyan, Color.Blue, Color.Magenta, Color.White, Color.Black },
                        Positions = new[] { 0f, 0.15f, 0.30f, 0.45f, 0.60f, 0.75f, 0.88f, 1f }
                    };
                    brush.InterpolationColors = blend;
                    e.Graphics.FillRectangle(brush, ClientRectangle);
                }
            }
            else
            {
                using (var brush = new SolidBrush(colors[index]))
                    e.Graphics.FillRectangle(brush, ClientRectangle);
            }

            if (showHint)
            {
                var box = new Rectangle(24, 24, 520, 62);
                using (var bg = new SolidBrush(Color.FromArgb(170, 15, 17, 26)))
                    e.Graphics.FillRectangle(bg, box);
                using (var font = new Font("Segoe UI", 11, FontStyle.Bold))
                using (var subFont = new Font("Segoe UI", 9.5f))
                {
                    e.Graphics.DrawString(labels[index], font, Brushes.White, 38, 32);
                    e.Graphics.DrawString("Click / Space: màu tiếp  ·  Phím H: ẩn chữ  ·  Esc: thoát", subFont, Brushes.LightGray, 38, 56);
                }
            }
        }
    }

    private sealed class KeyboardTestForm : Form
    {
        private readonly Dictionary<Keys, Label> keyLabels = new Dictionary<Keys, Label>();
        private readonly HashSet<Keys> tested = new HashSet<Keys>();
        private readonly Label infoLabel;
        private readonly Color bgIdle = Color.FromArgb(42, 46, 62);
        private readonly Color bgActive = Color.FromArgb(89, 64, 194);
        private readonly Color bgTested = Color.FromArgb(24, 128, 72);

        public KeyboardTestForm(Font baseFont)
        {
            Text = "Test bàn phím · HoangPhat360.Vn";
            Font = baseFont;
            BackColor = Color.FromArgb(15, 17, 26);
            ForeColor = Color.FromArgb(245, 246, 252);
            ClientSize = new Size(920, 410);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            KeyPreview = true;

            var topBar = new Panel { Dock = DockStyle.Top, Height = 52, Padding = new Padding(16, 10, 16, 8), BackColor = Color.FromArgb(28, 31, 44) };
            infoLabel = new Label
            {
                Text = "Bấm từng phím trên bàn phím — phím nhận tín hiệu sẽ sáng xanh. (Esc để đóng hoặc bấm nút Đóng)",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Color.FromArgb(186, 193, 214)
            };
            var resetBtn = new Button
            {
                Text = "Đặt lại",
                Dock = DockStyle.Right,
                Width = 90,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(42, 46, 62),
                ForeColor = Color.White,
                TabStop = false
            };
            resetBtn.FlatAppearance.BorderSize = 0;
            resetBtn.Click += (s, e) => ResetKeys();

            topBar.Controls.Add(infoLabel);
            topBar.Controls.Add(resetBtn);
            Controls.Add(topBar);

            var board = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 14, 16, 14) };
            Controls.Add(board);
            board.BringToFront();

            BuildRows(board);
        }

        private void BuildRows(Panel board)
        {
            var rows = new[]
            {
                new[] { K(Keys.Escape, "Esc", 52), K(Keys.F1, "F1", 48), K(Keys.F2, "F2", 48), K(Keys.F3, "F3", 48), K(Keys.F4, "F4", 48), K(Keys.F5, "F5", 48), K(Keys.F6, "F6", 48), K(Keys.F7, "F7", 48), K(Keys.F8, "F8", 48), K(Keys.F9, "F9", 48), K(Keys.F10, "F10", 52), K(Keys.F11, "F11", 52), K(Keys.F12, "F12", 52), K(Keys.Delete, "Del", 58) },
                new[] { K(Keys.Oemtilde, "`", 46), K(Keys.D1, "1", 48), K(Keys.D2, "2", 48), K(Keys.D3, "3", 48), K(Keys.D4, "4", 48), K(Keys.D5, "5", 48), K(Keys.D6, "6", 48), K(Keys.D7, "7", 48), K(Keys.D8, "8", 48), K(Keys.D9, "9", 48), K(Keys.D0, "0", 48), K(Keys.OemMinus, "-", 48), K(Keys.Oemplus, "=", 48), K(Keys.Back, "Backspace", 104) },
                new[] { K(Keys.Tab, "Tab", 72), K(Keys.Q, "Q", 48), K(Keys.W, "W", 48), K(Keys.E, "E", 48), K(Keys.R, "R", 48), K(Keys.T, "T", 48), K(Keys.Y, "Y", 48), K(Keys.U, "U", 48), K(Keys.I, "I", 48), K(Keys.O, "O", 48), K(Keys.P, "P", 48), K(Keys.OemOpenBrackets, "[", 48), K(Keys.Oem6, "]", 48), K(Keys.Oem5, "\\", 78) },
                new[] { K(Keys.CapsLock, "Caps", 86), K(Keys.A, "A", 48), K(Keys.S, "S", 48), K(Keys.D, "D", 48), K(Keys.F, "F", 48), K(Keys.G, "G", 48), K(Keys.H, "H", 48), K(Keys.J, "J", 48), K(Keys.K, "K", 48), K(Keys.L, "L", 48), K(Keys.Oem1, ";", 48), K(Keys.Oem7, "'", 48), K(Keys.Enter, "Enter", 118) },
                new[] { K(Keys.ShiftKey, "Shift", 114), K(Keys.Z, "Z", 48), K(Keys.X, "X", 48), K(Keys.C, "C", 48), K(Keys.V, "V", 48), K(Keys.B, "B", 48), K(Keys.N, "N", 48), K(Keys.M, "M", 48), K(Keys.Oemcomma, ",", 48), K(Keys.OemPeriod, ".", 48), K(Keys.OemQuestion, "/", 48), K(Keys.Up, "↑", 54), K(Keys.Home, "Home", 64), K(Keys.End, "End", 54) },
                new[] { K(Keys.ControlKey, "Ctrl", 74), K(Keys.LWin, "Win", 60), K(Keys.Menu, "Alt", 60), K(Keys.Space, "Space", 276), K(Keys.Left, "←", 54), K(Keys.Down, "↓", 54), K(Keys.Right, "→", 54), K(Keys.PageUp, "PgUp", 64), K(Keys.PageDown, "PgDn", 64) }
            };

            int y = 14;
            foreach (var row in rows)
            {
                int x = 16;
                foreach (var def in row)
                {
                    var lbl = new Label
                    {
                        Text = def.Text,
                        Left = x,
                        Top = y,
                        Width = def.Width,
                        Height = 46,
                        BackColor = bgIdle,
                        ForeColor = Color.White,
                        TextAlign = ContentAlignment.MiddleCenter
                    };
                    board.Controls.Add(lbl);
                    if (!keyLabels.ContainsKey(def.Key))
                        keyLabels[def.Key] = lbl;
                    x += def.Width + 6;
                }
                y += 54;
            }
        }

        private static KeyDef K(Keys key, string text, int width)
        {
            return new KeyDef { Key = key, Text = text, Width = width };
        }

        private void ResetKeys()
        {
            tested.Clear();
            foreach (var lbl in keyLabels.Values) lbl.BackColor = bgIdle;
            infoLabel.Text = "Đã đặt lại. Bấm từng phím để kiểm tra.";
        }

        private void MarkKey(Keys key, bool down)
        {
            if (key == Keys.LShiftKey || key == Keys.RShiftKey) key = Keys.ShiftKey;
            else if (key == Keys.LControlKey || key == Keys.RControlKey) key = Keys.ControlKey;
            else if (key == Keys.LMenu || key == Keys.RMenu) key = Keys.Menu;

            tested.Add(key);
            Label lbl;
            if (keyLabels.TryGetValue(key, out lbl))
                lbl.BackColor = down ? bgActive : bgTested;
            infoLabel.Text = "Phím vừa bấm: " + key + "  ·  Đã test: " + tested.Count + " phím";
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode;
            MarkKey(key, true);
            return true;
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            MarkKey(e.KeyCode, true);
            e.Handled = true;
            e.SuppressKeyPress = true;
            base.OnKeyDown(e);
        }

        protected override void OnKeyUp(KeyEventArgs e)
        {
            MarkKey(e.KeyCode, false);
            e.Handled = true;
            base.OnKeyUp(e);
        }

        private sealed class KeyDef
        {
            public Keys Key;
            public string Text;
            public int Width;
        }
    }
}
