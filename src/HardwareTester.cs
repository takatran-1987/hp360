using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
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

    public sealed class StorageHealthInfo
    {
        public string Summary;
        public string Details;
        public int Level; // 0 = unknown, 1 = good, 2 = warn, 3 = bad
    }

    public static StorageHealthInfo ReadStorageHealth()
    {
        var lines = new List<string>();
        int worstLevel = 0;

        // 1. Try Windows 10/11 Storage WMI (MSFT_PhysicalDisk + MSFT_StorageReliabilityCounter)
        try
        {
            var reliabilityById = new Dictionary<string, ManagementObject>(StringComparer.OrdinalIgnoreCase);
            try
            {
                using (var relSearcher = new ManagementObjectSearcher(
                    @"root\Microsoft\Windows\Storage",
                    "SELECT DeviceId, Temperature, Wear, PowerOnHours, ReadErrorsTotal, WriteErrorsTotal FROM MSFT_StorageReliabilityCounter"))
                using (var relResults = relSearcher.Get())
                {
                    foreach (ManagementObject rel in relResults)
                    {
                        string id = Convert.ToString(rel["DeviceId"]);
                        if (!string.IsNullOrWhiteSpace(id) && !reliabilityById.ContainsKey(id))
                            reliabilityById[id] = rel;
                        else
                            rel.Dispose();
                    }
                }
            }
            catch { }

            using (var searcher = new ManagementObjectSearcher(
                @"root\Microsoft\Windows\Storage",
                "SELECT DeviceId, FriendlyName, MediaType, BusType, HealthStatus, Size FROM MSFT_PhysicalDisk"))
            using (var results = searcher.Get())
            {
                foreach (ManagementObject disk in results)
                {
                    using (disk)
                    {
                        string id = Convert.ToString(disk["DeviceId"]);
                        string name = Convert.ToString(disk["FriendlyName"]);
                        if (string.IsNullOrWhiteSpace(name)) name = "Ổ đĩa";
                        int health = SafeInt(disk["HealthStatus"], -1);
                        int media = SafeInt(disk["MediaType"], 0);
                        string mediaText = media == 4 ? "SSD" : (media == 3 ? "HDD" : "Ổ lưu trữ");
                        ulong sizeBytes = SafeULong(disk["Size"], 0);
                        string sizeText = sizeBytes > 0 ? (sizeBytes / 1073741824.0).ToString("0") + " GiB" : "";

                        string statusText = health == 0 ? "Tốt (Healthy)"
                            : (health == 1 ? "Cảnh báo (Warning)"
                            : (health == 2 ? "Lỗi (Unhealthy)" : "Chưa rõ"));
                        int level = health == 0 ? 1 : (health == 1 ? 2 : (health == 2 ? 3 : 0));

                        var extras = new List<string>();
                        extras.Add(mediaText);
                        if (sizeText.Length > 0) extras.Add(sizeText);
                        extras.Add(statusText);

                        ManagementObject rel;
                        if (!string.IsNullOrWhiteSpace(id) && reliabilityById.TryGetValue(id, out rel))
                        {
                            int wear = SafeInt(rel["Wear"], -1);
                            if (wear >= 0 && wear <= 100)
                            {
                                int lifeLeft = 100 - wear;
                                extras.Add("Tuổi thọ: " + lifeLeft + "%");
                                if (lifeLeft < 50 && level < 3) level = 3;
                                else if (lifeLeft < 80 && level < 2) level = 2;
                            }
                            int temp = SafeInt(rel["Temperature"], -1);
                            if (temp > 0 && temp < 120) extras.Add(temp + "°C");
                            long hours = SafeLong(rel["PowerOnHours"], -1);
                            if (hours >= 0) extras.Add(hours + " giờ chạy");
                        }

                        if (level > worstLevel) worstLevel = level;
                        lines.Add(name.Trim() + " · " + string.Join(" · ", extras));
                    }
                }
            }

            foreach (var rel in reliabilityById.Values) rel.Dispose();
        }
        catch { }

        // 2. Fallback to Win32_DiskDrive if Storage namespace returned nothing
        if (lines.Count == 0)
        {
            try
            {
                using (var searcher = new ManagementObjectSearcher(
                    @"root\cimv2",
                    "SELECT Model, Size, Status FROM Win32_DiskDrive"))
                using (var results = searcher.Get())
                {
                    foreach (ManagementObject disk in results)
                    {
                        using (disk)
                        {
                            string model = Convert.ToString(disk["Model"]);
                            string status = Convert.ToString(disk["Status"]);
                            ulong sizeBytes = SafeULong(disk["Size"], 0);
                            string sizeText = sizeBytes > 0 ? (sizeBytes / 1073741824.0).ToString("0") + " GiB" : "";
                            bool ok = string.Equals(status, "OK", StringComparison.OrdinalIgnoreCase);
                            int level = ok ? 1 : 2;
                            if (level > worstLevel) worstLevel = level;
                            lines.Add((string.IsNullOrWhiteSpace(model) ? "Ổ đĩa" : model.Trim())
                                + (sizeText.Length > 0 ? " · " + sizeText : "")
                                + " · " + (ok ? "Tốt (OK)" : status));
                        }
                    }
                }
            }
            catch { }
        }

        // 3. Check SMART FailurePredictStatus if permitted
        try
        {
            using (var searcher = new ManagementObjectSearcher(
                @"root\wmi",
                "SELECT PredictFailure FROM MSStorageDriver_FailurePredictStatus"))
            using (var results = searcher.Get())
            {
                foreach (ManagementObject item in results)
                {
                    using (item)
                    {
                        if (item["PredictFailure"] is bool && (bool)item["PredictFailure"])
                        {
                            worstLevel = 3;
                            lines.Add("CẢNH BÁO SMART: Phát hiện ổ cứng có nguy cơ lỗi sớm!");
                        }
                    }
                }
            }
        }
        catch { }

        string summary = worstLevel == 1 ? "Ổ cứng: Tốt"
            : (worstLevel == 2 ? "Ổ cứng: Cảnh báo"
            : (worstLevel == 3 ? "Ổ cứng: Nguy cơ lỗi" : "Ổ cứng: Chưa rõ"));
        return new StorageHealthInfo
        {
            Summary = summary,
            Details = lines.Count > 0 ? string.Join("\r\n", lines) : "Không đọc được thông tin sức khỏe ổ cứng.",
            Level = worstLevel
        };
    }

    private static int SafeInt(object value, int fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToInt32(value); }
        catch { return fallback; }
    }

    private static long SafeLong(object value, long fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToInt64(value); }
        catch { return fallback; }
    }

    private static ulong SafeULong(object value, ulong fallback)
    {
        if (value == null) return fallback;
        try { return Convert.ToUInt64(value); }
        catch { return fallback; }
    }

    public sealed class ShowcaseData
    {
        public string Model;
        public string Subtitle;
        public string CpuTitle;
        public string CpuSub;
        public string RamTitle;
        public string RamSub;
        public string DiskTitle;
        public string DiskSub;
        public string GpuTitle;
        public string GpuSub;
        public string ScreenTitle;
        public string ScreenSub;
        public string BatteryTitle;
        public string BatterySub;
        public int BatteryLevel;
        public int? BatteryPercent;
        public string StatusBadge;
        public bool StatusOk;
        public string FooterNote;
    }

    public static string OpenLiquidGlassShowcaseHtml(ShowcaseData data, string salesPostText)
    {
        string path = Path.Combine(Path.GetTempPath(), "HP360-Showcase.html");
        int batPct = data.BatteryPercent.HasValue ? Math.Max(0, Math.Min(100, data.BatteryPercent.Value)) : 0;
        string batRingOffset = (163.36 * (1.0 - batPct / 100.0)).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);
        string batRingLabel = data.BatteryPercent.HasValue ? (batPct + "%") : "N/A";
        string model = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(data.Model) ? Environment.MachineName : data.Model);
        string sub = WebUtility.HtmlEncode(data.Subtitle ?? "");
        string cpuT = WebUtility.HtmlEncode(data.CpuTitle ?? "—");
        string cpuS = WebUtility.HtmlEncode((data.CpuSub ?? "").Replace("\r\n", " · "));
        string ramT = WebUtility.HtmlEncode(data.RamTitle ?? "—");
        string ramS = WebUtility.HtmlEncode((data.RamSub ?? "").Replace("\r\n", " · "));
        string diskT = WebUtility.HtmlEncode(data.DiskTitle ?? "—");
        string diskS = WebUtility.HtmlEncode((data.DiskSub ?? "").Replace("\r\n", " · "));
        string scrT = WebUtility.HtmlEncode(data.ScreenTitle ?? "—");
        string scrS = WebUtility.HtmlEncode((data.ScreenSub ?? "").Replace("\r\n", " · "));
        string batT = WebUtility.HtmlEncode(data.BatteryTitle ?? "—");
        string batS = WebUtility.HtmlEncode((data.BatterySub ?? "").Replace("\r\n", " · "));
        string gpuT = WebUtility.HtmlEncode(data.GpuTitle ?? "—");
        string gpuS = WebUtility.HtmlEncode((data.GpuSub ?? "").Replace("\r\n", " · "));
        string salesJs = (salesPostText ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r\n", "\\n").Replace("\n", "\\n");

        string html = "<!doctype html><html lang=\"vi\"><head><meta charset=\"utf-8\">"
            + "<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">"
            + "<title>" + model + " · HoangPhat360.Vn</title>"
            + "<style>"
            + ":root{--accent:#22d3ee;--accent-bg:rgba(34,211,238,.22);--accent-glow:rgba(34,211,238,.48);--glass:rgba(255,255,255,.05);--glass-strong:rgba(255,255,255,.1);--border:rgba(255,255,255,.15);--text:#f5f8fc;--muted:rgba(224,236,248,.76)}"
            + "body.theme-light{--accent:#2563eb;--accent-bg:rgba(37,99,235,.16);--accent-glow:rgba(37,99,235,.32);--glass:rgba(255,255,255,.78);--glass-strong:rgba(255,255,255,.95);--border:rgba(15,23,42,.12);--text:#0f172a;--muted:#475569;background:linear-gradient(145deg,#f4f7fc,#e8effa)!important}"
            + "*{box-sizing:border-box}html,body{margin:0;min-height:100vh;color:var(--text);font:14px/1.55 'Segoe UI',system-ui,sans-serif;"
            + "background-color:#03060c;background-image:radial-gradient(ellipse 62% 24% at 32% 8%,rgba(16,178,198,.62),transparent 72%),radial-gradient(ellipse 52% 22% at 88% 18%,rgba(108,58,196,.52),transparent 70%),radial-gradient(ellipse 75% 32% at 45% 24%,rgba(24,78,176,.55),transparent 75%),linear-gradient(180deg,#071929 0%,#040914 48%,#020408 100%);background-attachment:fixed}"
            + ".shell{max-width:1240px;margin:0 auto;padding:28px 36px 42px}"
            + ".topbar{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:14px;margin-bottom:22px}"
            + ".clock-group{display:flex;align-items:center;gap:16px}.clock{font-size:44px;font-weight:300;letter-spacing:1px;line-height:1}"
            + ".vdiv{width:1px;height:36px;background:var(--border)}.brand-top{font-size:12px;font-weight:700;letter-spacing:1.3px;text-transform:uppercase}.brand-date{font-size:12px;color:var(--muted)}"
            + ".top-actions{display:flex;flex-wrap:wrap;align-items:center;gap:9px}"
            + ".pill{display:inline-flex;align-items:center;height:36px;padding:0 15px;border-radius:999px;border:1px solid var(--border);background:var(--glass);backdrop-filter:blur(16px);color:var(--text);font:600 13px/1 inherit;cursor:pointer;transition:.16s}"
            + ".pill:hover{background:var(--glass-strong);border-color:var(--accent);box-shadow:0 0 18px var(--accent-glow)}.pill.accent{background:var(--accent-bg);border-color:var(--accent)}"
            + ".hero{display:flex;flex-wrap:wrap;align-items:center;gap:14px;margin-bottom:8px}.hero-title{margin:0;font-size:clamp(30px,4vw,46px);font-weight:600;line-height:1.12;outline:none}"
            + ".ok-badge{padding:6px 14px;border-radius:999px;background:rgba(29,185,107,.18);border:1px solid rgba(29,185,107,.58);color:#4ade80;font-size:12px;font-weight:700;letter-spacing:.5px}"
            + ".hero-sub{color:var(--muted);font-size:13.5px;margin-bottom:20px}"
            + ".grid-6{display:grid;grid-template-columns:repeat(3,1fr);gap:16px;margin-bottom:20px}"
            + ".gcard{position:relative;overflow:hidden;border-radius:18px;padding:20px 22px;min-height:178px;display:flex;flex-direction:column;justify-content:space-between;color:#fff;border:1px solid rgba(255,255,255,.24);backdrop-filter:blur(22px);box-shadow:inset 0 1.5px 0 rgba(255,255,255,.4),0 12px 32px rgba(0,0,0,.44)}"
            + ".gcard::before{content:'';position:absolute;inset:0 0 auto 0;height:55%;pointer-events:none;background:linear-gradient(180deg,rgba(255,255,255,.20) 0%,rgba(255,255,255,.04) 55%,transparent 100%);border-radius:18px 18px 50% 50% / 18px 18px 22px 22px}"
            + ".c-violet{background:linear-gradient(180deg,rgba(72,62,102,.52),rgba(36,24,72,.80) 52%,rgba(139,76,246,.88));border-color:rgba(182,148,255,.45)}"
            + ".c-blue{background:linear-gradient(180deg,rgba(56,76,112,.52),rgba(20,38,84,.80) 52%,rgba(45,108,238,.88));border-color:rgba(130,178,255,.45)}"
            + ".c-teal{background:linear-gradient(180deg,rgba(58,86,98,.52),rgba(16,52,68,.80) 52%,rgba(14,165,192,.88));border-color:rgba(103,232,249,.44)}"
            + ".c-coral{background:linear-gradient(180deg,rgba(96,64,78,.52),rgba(62,24,42,.80) 52%,rgba(225,74,106,.88));border-color:rgba(253,164,175,.45)}"
            + ".c-disney{background:linear-gradient(180deg,rgba(112,136,150,.58),rgba(16,96,124,.84) 50%,rgba(20,218,232,.92));border-color:rgba(135,246,255,.72);box-shadow:inset 0 1.5px 0 rgba(255,255,255,.6),0 0 34px rgba(20,218,232,.40)}"
            + ".c-emerald{background:linear-gradient(180deg,rgba(54,84,74,.52),rgba(16,52,42,.80) 52%,rgba(22,176,112,.88));border-color:rgba(110,231,183,.45)}"
            + ".gt,.gm,.gb{position:relative;z-index:1}.gt{display:flex;justify-content:space-between;align-items:center}"
            + ".cap{font-size:12.5px;font-weight:700;letter-spacing:.4px;color:rgba(255,255,255,.88)}"
            + ".gm{display:flex;justify-content:space-between;align-items:center;gap:12px;margin:8px 0 6px}"
            + ".val{font-size:clamp(19px,2vw,26px);font-weight:700;line-height:1.22;color:#fff;word-break:break-word}"
            + ".ico{width:42px;height:42px;border-radius:12px;flex-shrink:0;background:rgba(255,255,255,.15);border:1px solid rgba(255,255,255,.28);display:flex;align-items:center;justify-content:center}"
            + ".sub{font-size:12.5px;color:rgba(245,250,255,.90);line-height:1.45}"
            + ".ring{position:relative;width:66px;height:66px;flex-shrink:0}.ring svg{width:66px;height:66px;transform:rotate(-90deg)}"
            + ".rbg{fill:none;stroke:rgba(0,0,0,.28);stroke-width:6}.rfg{fill:none;stroke:#fff;stroke-width:6;stroke-linecap:round;stroke-dasharray:163.36;stroke-dashoffset:" + batRingOffset + ";filter:drop-shadow(0 0 6px rgba(255,255,255,.85))}"
            + ".rtxt{position:absolute;inset:0;display:flex;align-items:center;justify-content:center;font-size:13px;font-weight:700}"
            + ".footer{background:var(--glass);border:1px solid var(--border);border-radius:14px;padding:14px 20px;backdrop-filter:blur(16px);display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:14px;font-size:12.5px;color:var(--muted)}"
            + "body.full .shell{min-height:100vh;display:flex;flex-direction:column;justify-content:center}"
            + "@media(max-width:920px){.grid-6{grid-template-columns:repeat(2,1fr)}}"
            + "@media print{.top-actions{display:none}}"
            + "</style></head><body><div class=\"shell\">"
            + "<header class=\"topbar\"><div class=\"clock-group\"><div class=\"clock\" id=\"clk\">" + DateTime.Now.ToString("HH:mm") + "</div><div class=\"vdiv\"></div>"
            + "<div><div class=\"brand-top\">HOANGPHAT360.VN BY TRẦN QUANG VŨ</div><div class=\"brand-date\">" + DateTime.Now.ToString("dd/MM/yyyy") + " · THÔNG SỐ PHẦN CỨNG THỰC TẾ</div></div></div>"
            + "<div class=\"top-actions\"><button class=\"pill accent\" id=\"fsBtn\" onclick=\"toggleFS()\">Toàn màn hình (F11)</button>"
            + "<button class=\"pill\" onclick=\"copySales(this)\">Copy báo giá Zalo</button>"
            + "<button class=\"pill\" onclick=\"document.body.classList.toggle('theme-light')\">Đổi sáng / tối</button>"
            + "<button class=\"pill\" onclick=\"window.print()\">In / Lưu PDF</button></div></header>"
            + "<div class=\"hero\"><h1 class=\"hero-title\" contenteditable=\"true\" title=\"Bấm để sửa tên máy hoặc thêm giá bán khi quay clip\">" + model + "</h1>"
            + "<span class=\"ok-badge\">✓ HOANGPHAT360.VN · THÔNG SỐ THỰC TẾ</span></div>"
            + "<div class=\"hero-sub\">" + sub + "</div>"
            + "<div class=\"grid-6\">"
            + "<div class=\"gcard c-violet\"><div class=\"gt\"><span class=\"cap\">CPU</span></div><div class=\"gm\"><div class=\"val\">" + cpuT + "</div><div class=\"ico\"><svg width=\"22\" height=\"22\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"#fff\" stroke-width=\"2\"><rect x=\"5\" y=\"5\" width=\"14\" height=\"14\" rx=\"2\"/><rect x=\"9\" y=\"9\" width=\"6\" height=\"6\"/></svg></div></div><div class=\"gb\"><div class=\"sub\">" + cpuS + "</div></div></div>"
            + "<div class=\"gcard c-blue\"><div class=\"gt\"><span class=\"cap\">RAM</span></div><div class=\"gm\"><div class=\"val\">" + ramT + "</div><div class=\"ico\"><svg width=\"22\" height=\"22\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"#fff\" stroke-width=\"2\"><rect x=\"2\" y=\"6\" width=\"20\" height=\"12\" rx=\"2\"/><path d=\"M6 10v4M10 10v4M14 10v4M18 10v4\"/></svg></div></div><div class=\"gb\"><div class=\"sub\">" + ramS + "</div></div></div>"
            + "<div class=\"gcard c-teal\"><div class=\"gt\"><span class=\"cap\">Ổ CỨNG</span></div><div class=\"gm\"><div class=\"val\">" + diskT + "</div><div class=\"ico\"><svg width=\"22\" height=\"22\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"#fff\" stroke-width=\"2\"><ellipse cx=\"12\" cy=\"5\" rx=\"9\" ry=\"3\"/><path d=\"M3 5v14c0 1.66 4 3 9 3s9-1.34 9-3V5\"/></svg></div></div><div class=\"gb\"><div class=\"sub\">" + diskS + "</div></div></div>"
            + "<div class=\"gcard c-coral\"><div class=\"gt\"><span class=\"cap\">MÀN HÌNH</span></div><div class=\"gm\"><div class=\"val\">" + scrT + "</div><div class=\"ico\"><svg width=\"22\" height=\"22\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"#fff\" stroke-width=\"2\"><rect x=\"2\" y=\"3\" width=\"20\" height=\"14\" rx=\"2\"/><path d=\"M8 21h8M12 17v4\"/></svg></div></div><div class=\"gb\"><div class=\"sub\">" + scrS + "</div></div></div>"
            + "<div class=\"gcard c-disney\"><div class=\"gt\"><span class=\"cap\">PIN</span></div><div class=\"gm\"><div class=\"val\">" + batT + "</div><div class=\"ring\"><svg viewBox=\"0 0 60 60\"><circle class=\"rbg\" cx=\"30\" cy=\"30\" r=\"26\"/><circle class=\"rfg\" cx=\"30\" cy=\"30\" r=\"26\"/></svg><div class=\"rtxt\">" + batRingLabel + "</div></div></div><div class=\"gb\"><div class=\"sub\">" + batS + "</div></div></div>"
            + "<div class=\"gcard c-emerald\"><div class=\"gt\"><span class=\"cap\">GPU</span></div><div class=\"gm\"><div class=\"val\">" + gpuT + "</div><div class=\"ico\"><svg width=\"22\" height=\"22\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"#fff\" stroke-width=\"2\"><rect x=\"2\" y=\"5\" width=\"20\" height=\"14\" rx=\"2\"/><circle cx=\"8\" cy=\"12\" r=\"2.5\"/><circle cx=\"16\" cy=\"12\" r=\"2.5\"/></svg></div></div><div class=\"gb\"><div class=\"sub\">" + gpuS + "</div></div></div>"
            + "</div>"
            + "<div class=\"footer\"><div contenteditable=\"true\"><strong style=\"color:var(--accent)\">HOÀNG PHÁT 360 · Tổng đài: 1900.2018 · Website: hoangphat360.vn</strong><br>"
            + "CN1: 358–360 Trần Hưng Đạo, P.2, Q.5 (0707.62.1818) &nbsp;|&nbsp; CN2: 114 Tôn Thất Tùng, P. Bến Thành, Q.1 (0707.67.1818) &nbsp;|&nbsp; CN3: 485A Nguyễn Thị Thập, P. Tân Hưng, Q.7 (0907.610.620)</div>"
            + "<img width=\"64\" height=\"64\" style=\"border-radius:8px;background:#fff;padding:3px\" alt=\"QR\" src=\"https://api.qrserver.com/v1/create-qr-code/?size=140x140&amp;data=https://hoangphat360.vn\"></div>"
            + "</div><script>"
            + "setInterval(()=>{const d=new Date();document.getElementById('clk').textContent=String(d.getHours()).padStart(2,'0')+':'+String(d.getMinutes()).padStart(2,'0');},15000);"
            + "function toggleFS(){const f=!document.fullscreenElement;if(f){document.body.classList.add('full');document.documentElement.requestFullscreen().catch(()=>{});}else{document.body.classList.remove('full');document.exitFullscreen().catch(()=>{});}}"
            + "function copySales(b){navigator.clipboard.writeText(\"" + salesJs + "\").then(()=>{b.textContent='Đã copy!';setTimeout(()=>b.textContent='Copy báo giá Zalo',2000);});}"
            + "</script></body></html>";

        File.WriteAllText(path, html, Encoding.UTF8);
        Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        return path;
    }

    public static void ShowShowcase(Form owner, ShowcaseData data)
    {
        using (var form = new ShowcaseForm(data))
            form.ShowDialog(owner);
    }

    public sealed class LiquidGlassCard : Panel
    {
        public string Caption { get; set; }
        public string TagText { get; set; }
        public string ValueText { get; set; }
        public string SubText { get; set; }
        public Color TopColor { get; set; }
        public Color BottomColor { get; set; }
        public Color BorderTint { get; set; }
        public int BarPercent { get; set; }
        public bool ShowRing { get; set; }
        public int? RingPercent { get; set; }
        public int IconKind { get; set; }

        public LiquidGlassCard(string caption, Color top, Color bottom, Color borderTint, int iconKind, bool showRing = false)
        {
            Caption = caption;
            TagText = "";
            ValueText = "Đang đọc…";
            SubText = "";
            TopColor = top;
            BottomColor = bottom;
            BorderTint = borderTint;
            IconKind = iconKind;
            ShowRing = showRing;
            BarPercent = 0;
            DoubleBuffered = true;
            ResizeRedraw = true;
            BackColor = Color.Transparent;
            Margin = new Padding(0, 0, 12, 12);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            var rect = new Rectangle(1, 1, Math.Max(10, Width - 3), Math.Max(10, Height - 3));

            using (var path = RoundRectPath(rect, 16))
            using (var grad = new LinearGradientBrush(rect, TopColor, BottomColor, LinearGradientMode.Vertical))
                g.FillPath(grad, path);

            var gloss = new Rectangle(rect.X + 2, rect.Y + 2, Math.Max(6, rect.Width - 4), Math.Max(6, rect.Height / 2));
            using (var gPath = RoundRectPath(gloss, 14))
            using (var gBrush = new LinearGradientBrush(gloss, Color.FromArgb(58, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                g.FillPath(gBrush, gPath);

            using (var pen = new Pen(BorderTint, 1.3f))
                DrawRoundRect(g, pen, rect, 16);

            int pad = 16;
            using (var fCap = new Font(Font.FontFamily, 9.5f, FontStyle.Bold))
            using (var fTag = new Font(Font.FontFamily, 8.5f, FontStyle.Bold))
            using (var fVal = new Font(Font.FontFamily, 14.5f, FontStyle.Bold))
            using (var fSub = new Font(Font.FontFamily, 9.2f, FontStyle.Regular))
            using (var bCap = new SolidBrush(Color.FromArgb(228, 240, 255)))
            using (var bSub = new SolidBrush(Color.FromArgb(236, 246, 255)))
            {
                g.DrawString(Caption ?? "", fCap, bCap, pad, 13);
                if (!string.IsNullOrWhiteSpace(TagText))
                {
                    SizeF tsz = g.MeasureString(TagText, fTag);
                    int tw = (int)Math.Ceiling(tsz.Width) + 14;
                    var tRect = new Rectangle(Width - pad - tw, 10, tw, 22);
                    FillRoundRect(g, Color.FromArgb(65, 0, 0, 0), tRect, 11);
                    g.DrawString(TagText, fTag, Brushes.White, tRect.X + 7, tRect.Y + 3);
                }

                int valW = Math.Max(80, Width - pad * 2 - (ShowRing ? 74 : 56));
                g.DrawString(string.IsNullOrWhiteSpace(ValueText) ? "—" : ValueText, fVal, Brushes.White,
                    new RectangleF(pad, 40, valW, 48));

                if (ShowRing)
                {
                    int rSize = 58;
                    int rx = Width - pad - rSize;
                    int ry = 38;
                    DrawBatteryRing(g, new Rectangle(rx, ry, rSize, rSize), RingPercent, Font.FontFamily);
                }
                else
                {
                    DrawCardIcon(g, new Rectangle(Width - pad - 42, 42, 42, 42), IconKind);
                    int barY = Height - 52;
                    var barBg = new Rectangle(pad, barY, Math.Max(20, Width - pad * 2), 6);
                    FillRoundRect(g, Color.FromArgb(75, 0, 0, 0), barBg, 3);
                    int pct = Math.Max(0, Math.Min(100, BarPercent));
                    if (pct > 0)
                    {
                        int fw = Math.Max(8, (int)(barBg.Width * (pct / 100f)));
                        FillRoundRect(g, Color.White, new Rectangle(barBg.X, barBg.Y, fw, barBg.Height), 3);
                    }
                }

                int subY = ShowRing ? (Height - 54) : (Height - 40);
                g.DrawString(SubText ?? "", fSub, bSub, new RectangleF(pad, subY, Width - pad * 2, Height - subY - 8));
            }
        }
    }

    private static void DrawCardIcon(Graphics g, Rectangle box, int kind)
    {
        FillRoundRect(g, Color.FromArgb(42, 255, 255, 255), box, 10);
        using (var border = new Pen(Color.FromArgb(85, 255, 255, 255), 1.2f))
            DrawRoundRect(g, border, box, 10);

        int cx = box.X + box.Width / 2;
        int cy = box.Y + box.Height / 2;
        int s = Math.Max(14, (int)(box.Width * 0.52f));
        int x = cx - s / 2;
        int y = cy - s / 2;
        using (var pen = new Pen(Color.White, 1.8f))
        {
            if (kind == 0) // CPU chip
            {
                g.DrawRectangle(pen, x + 3, y + 3, s - 6, s - 6);
                g.DrawRectangle(pen, x + 7, y + 7, s - 14, s - 14);
                g.DrawLine(pen, x + 6, y, x + 6, y + 3);
                g.DrawLine(pen, x + s - 6, y, x + s - 6, y + 3);
                g.DrawLine(pen, x + 6, y + s - 3, x + 6, y + s);
                g.DrawLine(pen, x + s - 6, y + s - 3, x + s - 6, y + s);
                g.DrawLine(pen, x, y + 6, x + 3, y + 6);
                g.DrawLine(pen, x, y + s - 6, x + 3, y + s - 6);
                g.DrawLine(pen, x + s - 3, y + 6, x + s, y + 6);
                g.DrawLine(pen, x + s - 3, y + s - 6, x + s, y + s - 6);
            }
            else if (kind == 1) // RAM stick
            {
                g.DrawRectangle(pen, x, y + 4, s, s - 8);
                for (int k = 4; k <= s - 4; k += 5)
                    g.DrawLine(pen, x + k, y + 8, x + k, y + s - 8);
            }
            else if (kind == 2) // SSD / Drive
            {
                g.DrawEllipse(pen, x + 2, y + 1, s - 4, 6);
                g.DrawLine(pen, x + 2, y + 4, x + 2, y + s - 4);
                g.DrawLine(pen, x + s - 2, y + 4, x + s - 2, y + s - 4);
                g.DrawArc(pen, x + 2, y + s - 7, s - 4, 6, 0, 180);
            }
            else if (kind == 3) // Display / Monitor
            {
                g.DrawRectangle(pen, x, y + 2, s, s - 7);
                g.DrawLine(pen, cx, y + s - 5, cx, y + s - 1);
                g.DrawLine(pen, cx - 5, y + s - 1, cx + 5, y + s - 1);
            }
            else // GPU card
            {
                g.DrawRectangle(pen, x, y + 3, s, s - 6);
                int r = Math.Max(4, s / 4);
                g.DrawEllipse(pen, x + 3, cy - r / 2, r, r);
                g.DrawEllipse(pen, x + s - r - 3, cy - r / 2, r, r);
            }
        }
    }

    private static void DrawBatteryRing(Graphics g, Rectangle bounds, int? percent, FontFamily family)
    {
        using (var bgPen = new Pen(Color.FromArgb(75, 0, 0, 0), 6f))
            g.DrawEllipse(bgPen, bounds);
        int pct = percent.HasValue ? Math.Max(0, Math.Min(100, percent.Value)) : 0;
        if (pct > 0)
        {
            using (var fgPen = new Pen(Color.White, 6f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawArc(fgPen, bounds, -90f, 360f * pct / 100f);
        }
        string label = percent.HasValue ? (pct + "%") : "N/A";
        using (var f = new Font(family, bounds.Width >= 70 ? 12.5f : 10f, FontStyle.Bold))
        using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
            g.DrawString(label, f, Brushes.White, bounds, sf);
    }

    private sealed class ShowcaseForm : Form
    {
        private readonly ShowcaseData data;

        public ShowcaseForm(ShowcaseData data)
        {
            this.data = data;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            TopMost = true;
            DoubleBuffered = true;
            KeyPreview = true;
            BackColor = Color.FromArgb(3, 6, 12);
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape || e.KeyCode == Keys.F11) Close(); };
            MouseClick += (s, e) => { if (e.Button == MouseButtons.Right) Close(); };
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            int w = ClientSize.Width;
            int h = ClientSize.Height;
            if (w < 200 || h < 200) return;

            float scale = Math.Max(0.78f, Math.Min(1.35f, Math.Min(w / 1366f, h / 768f)));
            int pad = (int)(44 * scale);

            // Top-ribbon Teal -> Royal Blue -> Violet fading into Jet Black OLED
            using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(7, 25, 41), Color.FromArgb(2, 4, 8), 90f))
                g.FillRectangle(bg, ClientRectangle);
            PaintGlow(g, new RectangleF(-w * 0.05f, -h * 0.12f, w * 0.95f, h * 0.44f), Color.FromArgb(148, 16, 178, 198));
            PaintGlow(g, new RectangleF(w * 0.42f, -h * 0.02f, w * 0.85f, h * 0.42f), Color.FromArgb(132, 108, 58, 196));
            PaintGlow(g, new RectangleF(w * 0.05f, h * 0.04f, w * 1.05f, h * 0.50f), Color.FromArgb(118, 24, 78, 176));

            using (var fClock = new Font("Segoe UI Light", 30f * scale, FontStyle.Regular))
            using (var fBrand = new Font("Segoe UI", 11.5f * scale, FontStyle.Bold))
            using (var fDate = new Font("Segoe UI", 10.5f * scale, FontStyle.Regular))
            using (var fHero = new Font("Segoe UI", 34f * scale, FontStyle.Bold))
            using (var fHeroSub = new Font("Segoe UI", 13f * scale, FontStyle.Regular))
            using (var fCap = new Font("Segoe UI", 11.5f * scale, FontStyle.Bold))
            using (var fVal = new Font("Segoe UI", 19f * scale, FontStyle.Bold))
            using (var fSub = new Font("Segoe UI", 12.2f * scale, FontStyle.Regular))
            using (var fFooter = new Font("Segoe UI", 12.5f * scale, FontStyle.Bold))
            using (var fHint = new Font("Segoe UI", 10f * scale, FontStyle.Regular))
            using (var bMuted = new SolidBrush(Color.FromArgb(224, 236, 248)))
            using (var bWhite = new SolidBrush(Color.FromArgb(250, 252, 255)))
            using (var pDiv = new Pen(Color.FromArgb(80, 255, 255, 255), 1.2f))
            using (var pCard = new Pen(Color.FromArgb(125, 255, 255, 255), 1.4f))
            {
                int y = (int)(26 * scale);
                string clock = DateTime.Now.ToString("HH:mm");
                g.DrawString(clock, fClock, bWhite, pad, y - (int)(4 * scale));
                int divX = pad + (int)(138 * scale);
                g.DrawLine(pDiv, divX, y + 4, divX, y + (int)(40 * scale));
                g.DrawString("HOANGPHAT360.VN BY TRẦN QUANG VŨ", fBrand, bWhite, divX + (int)(16 * scale), y + 2);
                g.DrawString(DateTime.Now.ToString("dd/MM/yyyy") + "  ·  THÔNG SỐ PHẦN CỨNG THỰC TẾ", fDate, bMuted, divX + (int)(16 * scale), y + (int)(23 * scale));

                // Always show clean camera-friendly badge (no driver errors on Showcase!)
                string badgeText = "✓ HOANGPHAT360.VN · THÔNG SỐ THỰC TẾ";
                SizeF bsz = g.MeasureString(badgeText, fCap);
                int bw = (int)Math.Ceiling(bsz.Width) + (int)(28 * scale);
                int bh = (int)(36 * scale);
                var bRect = new Rectangle(w - pad - bw, y + 4, bw, bh);
                FillRoundRect(g, Color.FromArgb(24, 146, 82), bRect, bh / 2);
                g.DrawString(badgeText, fCap, Brushes.White, bRect.X + (int)(14 * scale), bRect.Y + (int)(7 * scale));

                y += (int)(56 * scale);
                string model = string.IsNullOrWhiteSpace(data.Model) ? Environment.MachineName : data.Model;
                g.DrawString(model, fHero, bWhite, new RectangleF(pad, y, w - pad * 2, 58 * scale));
                y += (int)(56 * scale);
                if (!string.IsNullOrWhiteSpace(data.Subtitle))
                {
                    g.DrawString(data.Subtitle, fHeroSub, bMuted, new RectangleF(pad, y, w - pad * 2, 28 * scale));
                    y += (int)(34 * scale);
                }
                else y += (int)(14 * scale);

                // 6 glossy Disney+ Liquid Glass cards: CPU · RAM · Ổ CỨNG / MÀN HÌNH · PIN · GPU
                int footerH = (int)(66 * scale);
                int gridH = h - y - footerH - (int)(18 * scale);
                int gap = (int)(18 * scale);
                int cardW = (w - pad * 2 - gap * 2) / 3;
                int cardH = Math.Max((int)(155 * scale), (gridH - gap) / 2);

                var cards = new[]
                {
                    new { Cap = "CPU", Val = data.CpuTitle, Sub = data.CpuSub, TopCol = Color.FromArgb(66, 56, 98), BotCol = Color.FromArgb(132, 72, 235), Ring = false },
                    new { Cap = "RAM", Val = data.RamTitle, Sub = data.RamSub, TopCol = Color.FromArgb(52, 72, 108), BotCol = Color.FromArgb(44, 106, 232), Ring = false },
                    new { Cap = "Ổ CỨNG", Val = data.DiskTitle, Sub = data.DiskSub, TopCol = Color.FromArgb(54, 82, 94), BotCol = Color.FromArgb(16, 162, 190), Ring = false },
                    new { Cap = "MÀN HÌNH", Val = data.ScreenTitle, Sub = data.ScreenSub, TopCol = Color.FromArgb(92, 60, 74), BotCol = Color.FromArgb(218, 72, 104), Ring = false },
                    new { Cap = "PIN", Val = data.BatteryTitle, Sub = data.BatterySub, TopCol = Color.FromArgb(104, 128, 142), BotCol = Color.FromArgb(20, 212, 228), Ring = true },
                    new { Cap = "GPU", Val = data.GpuTitle, Sub = data.GpuSub, TopCol = Color.FromArgb(50, 80, 70), BotCol = Color.FromArgb(22, 172, 108), Ring = false }
                };

                for (int i = 0; i < cards.Length; i++)
                {
                    int col = i % 3;
                    int row = i / 3;
                    int cx = pad + col * (cardW + gap);
                    int cy = y + row * (cardH + gap);
                    var rect = new Rectangle(cx, cy, cardW, cardH);

                    using (var path = RoundRectPath(rect, 18))
                    using (var grad = new LinearGradientBrush(rect, cards[i].TopCol, cards[i].BotCol, LinearGradientMode.Vertical))
                        g.FillPath(grad, path);

                    var glossRect = new Rectangle(cx + 2, cy + 2, cardW - 4, cardH / 2);
                    using (var gPath = RoundRectPath(glossRect, 16))
                    using (var gBrush = new LinearGradientBrush(glossRect, Color.FromArgb(66, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), LinearGradientMode.Vertical))
                        g.FillPath(gBrush, gPath);

                    DrawRoundRect(g, pCard, rect, 18);

                    int innerPad = (int)(20 * scale);
                    g.DrawString(cards[i].Cap, fCap, bMuted, cx + innerPad, cy + (int)(16 * scale));

                    int icoSize = (int)(46 * scale);
                    int valW = cards[i].Ring ? (cardW - innerPad * 2 - (int)(88 * scale)) : (cardW - innerPad * 2 - icoSize - (int)(12 * scale));
                    string valStr = string.IsNullOrWhiteSpace(cards[i].Val) ? "—" : cards[i].Val;
                    using (var fValFit = valStr.Length > 26 ? new Font("Segoe UI", 15.5f * scale, FontStyle.Bold) : new Font("Segoe UI", 19f * scale, FontStyle.Bold))
                        g.DrawString(valStr, fValFit, bWhite, new RectangleF(cx + innerPad, cy + (int)(44 * scale), valW, (int)(66 * scale)));

                    if (cards[i].Ring)
                    {
                        int rSize = (int)(74 * scale);
                        DrawBatteryRing(g, new Rectangle(cx + cardW - innerPad - rSize, cy + (int)(36 * scale), rSize, rSize), data.BatteryPercent, fVal.FontFamily);
                    }
                    else
                    {
                        DrawCardIcon(g, new Rectangle(cx + cardW - innerPad - icoSize, cy + (int)(44 * scale), icoSize, icoSize), i);
                    }

                    g.DrawString(string.IsNullOrWhiteSpace(cards[i].Sub) ? "" : cards[i].Sub, fSub, bMuted,
                        new RectangleF(cx + innerPad, cy + (int)(114 * scale), cardW - innerPad * 2, cardH - (int)(122 * scale)));
                }

                // Bottom studio footer bar
                int fy = h - footerH;
                var fRect = new Rectangle(pad, fy, w - pad * 2, (int)(48 * scale));
                FillRoundRect(g, Color.FromArgb(190, 14, 20, 30), fRect, 12);
                DrawRoundRect(g, pCard, fRect, 12);
                string foot = string.IsNullOrWhiteSpace(data.FooterNote)
                    ? "HOÀNG PHÁT 360  ·  Tổng đài: 1900.2018  ·  hoangphat360.vn  ·  CN Q.5 · CN Q.1 · CN Q.7"
                    : data.FooterNote;
                g.DrawString(foot, fFooter, bWhite, fRect.X + (int)(18 * scale), fRect.Y + (int)(12 * scale));
                string hint = "Esc / Chuột phải để thoát";
                SizeF hsz = g.MeasureString(hint, fHint);
                g.DrawString(hint, fHint, bMuted, fRect.Right - hsz.Width - (int)(16 * scale), fRect.Y + (int)(14 * scale));
            }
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

    public static void ShowTouchTest(Form owner)
    {
        using (var form = new TouchTestForm())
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

    public sealed class ReportCardData
    {
        public string AppVersion;
        public string MachineModel;
        public string Serial;
        public string Cpu;
        public string Ram;
        public string Gpu;
        public string Screen;
        public string Battery;
        public string StorageHealth;
        public string DriverSummary;
        public string TesterName;
        public string ConditionNote;
        public string FullReportText;
        public List<KeyValuePair<string, string>> Checklist;
        public List<KeyValuePair<string, int>> Badges; // text, level (1=green, 2=yellow, 3=red, 0=gray)
    }

    public static Bitmap RenderReportImage(ReportCardData data)
    {
        const int width = 920;
        const int pad = 32;

        var specRows = new List<KeyValuePair<string, string>>
        {
            new KeyValuePair<string, string>("CPU", CleanLine(data.Cpu)),
            new KeyValuePair<string, string>("RAM", CleanLine(data.Ram)),
            new KeyValuePair<string, string>("GPU", CleanLine(data.Gpu)),
            new KeyValuePair<string, string>("Màn hình", CleanLine(data.Screen)),
            new KeyValuePair<string, string>("Pin", CleanLine(data.Battery)),
            new KeyValuePair<string, string>("Ổ cứng", CleanLine(data.StorageHealth)),
            new KeyValuePair<string, string>("Driver", CleanLine(data.DriverSummary))
        };

        int checkRows = data.Checklist != null ? (int)Math.Ceiling(data.Checklist.Count / 2.0) : 0;
        int height = 220 + specRows.Count * 38 + 64 + checkRows * 42 + 224;
        if (height < 850) height = 850;

        var bmp = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;

            // Dark background
            using (var bg = new LinearGradientBrush(new Rectangle(0, 0, width, height),
                Color.FromArgb(16, 20, 32), Color.FromArgb(11, 24, 44), 35f))
                g.FillRectangle(bg, 0, 0, width, height);

            // Top accent bar
            using (var accent = new LinearGradientBrush(new Rectangle(0, 0, width, 8),
                Color.FromArgb(95, 72, 214), Color.FromArgb(18, 178, 212), 0f))
                g.FillRectangle(accent, 0, 0, width, 8);

            using (var fBrand = new Font("Segoe UI", 11f, FontStyle.Bold))
            using (var fTitle = new Font("Segoe UI", 21f, FontStyle.Bold))
            using (var fSub = new Font("Segoe UI", 11f, FontStyle.Regular))
            using (var fSection = new Font("Segoe UI", 11.5f, FontStyle.Bold))
            using (var fKey = new Font("Segoe UI", 10.5f, FontStyle.Bold))
            using (var fVal = new Font("Segoe UI", 10.5f, FontStyle.Regular))
            using (var fBadge = new Font("Segoe UI", 9.5f, FontStyle.Bold))
            using (var bAccent = new SolidBrush(Color.FromArgb(148, 134, 255)))
            using (var bMuted = new SolidBrush(Color.FromArgb(175, 185, 210)))
            using (var bWhite = new SolidBrush(Color.FromArgb(245, 247, 252)))
            using (var bSurface = new SolidBrush(Color.FromArgb(26, 31, 46)))
            using (var pBorder = new Pen(Color.FromArgb(50, 58, 82), 1f))
            {
                int y = 26;
                g.DrawString("HOANGPHAT360.VN by Trần Quang Vũ  ·  PHIẾU KIỂM ĐỊNH PHẦN CỨNG", fBrand, bAccent, pad, y);
                string dateText = DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "  ·  v" + (data.AppVersion ?? "3.1.0");
                SizeF dateSize = g.MeasureString(dateText, fSub);
                g.DrawString(dateText, fSub, bMuted, width - pad - dateSize.Width, y);

                y += 28;
                string model = string.IsNullOrWhiteSpace(data.MachineModel) ? Environment.MachineName : data.MachineModel;
                g.DrawString(model, fTitle, bWhite, new RectangleF(pad, y, width - pad * 2, 38));
                y += 40;
                if (!string.IsNullOrWhiteSpace(data.Serial))
                {
                    g.DrawString(data.Serial, fSub, bMuted, pad, y);
                    y += 24;
                }
                else
                {
                    y += 8;
                }

                // Traffic-light badges
                if (data.Badges != null && data.Badges.Count > 0)
                {
                    int bx = pad;
                    foreach (var badge in data.Badges)
                    {
                        Color bgCol = badge.Value == 1 ? Color.FromArgb(22, 118, 68)
                            : (badge.Value == 2 ? Color.FromArgb(166, 112, 18)
                            : (badge.Value == 3 ? Color.FromArgb(178, 42, 54) : Color.FromArgb(52, 58, 78)));
                        SizeF sz = g.MeasureString(badge.Key, fBadge);
                        int bw = (int)Math.Ceiling(sz.Width) + 22;
                        var rect = new Rectangle(bx, y, bw, 28);
                        FillRoundRect(g, bgCol, rect, 14);
                        g.DrawString(badge.Key, fBadge, Brushes.White, bx + 11, y + 5);
                        bx += bw + 10;
                    }
                    y += 42;
                }

                // Section 1: Specs
                g.DrawString("1. THÔNG SỐ & TÌNH TRẠNG PHẦN CỨNG", fSection, bAccent, pad, y);
                y += 28;
                int specBoxH = specRows.Count * 38 + 14;
                var specRect = new Rectangle(pad, y, width - pad * 2, specBoxH);
                FillRoundRect(g, Color.FromArgb(26, 31, 46), specRect, 12);
                DrawRoundRect(g, pBorder, specRect, 12);

                int ry = y + 8;
                for (int i = 0; i < specRows.Count; i++)
                {
                    if (i > 0) g.DrawLine(pBorder, pad + 14, ry - 3, width - pad - 14, ry - 3);
                    g.DrawString(specRows[i].Key, fKey, bMuted, pad + 16, ry + 5);
                    g.DrawString(specRows[i].Value, fVal, bWhite, new RectangleF(pad + 135, ry + 5, width - pad * 2 - 150, 28));
                    ry += 38;
                }
                y += specBoxH + 22;

                // Section 2: Checklist
                g.DrawString("2. KẾT QUẢ TEST NHANH TẠI CỬA HÀNG", fSection, bAccent, pad, y);
                y += 28;
                if (data.Checklist != null && data.Checklist.Count > 0)
                {
                    int colW = (width - pad * 2 - 14) / 2;
                    for (int i = 0; i < data.Checklist.Count; i++)
                    {
                        int col = i % 2;
                        int row = i / 2;
                        int cx = pad + col * (colW + 14);
                        int cy = y + row * 42;
                        var cardRect = new Rectangle(cx, cy, colW, 34);
                        FillRoundRect(g, Color.FromArgb(26, 31, 46), cardRect, 8);
                        DrawRoundRect(g, pBorder, cardRect, 8);

                        var item = data.Checklist[i];
                        g.DrawString(item.Key, fVal, bWhite, cx + 12, cy + 7);
                        Color pill = item.Value == "Đạt" ? Color.FromArgb(22, 128, 72)
                            : (item.Value == "Lỗi" ? Color.FromArgb(180, 44, 54) : Color.FromArgb(62, 68, 90));
                        SizeF psz = g.MeasureString(item.Value, fBadge);
                        int pw = (int)Math.Ceiling(psz.Width) + 18;
                        var pRect = new Rectangle(cx + colW - pw - 8, cy + 5, pw, 24);
                        FillRoundRect(g, pill, pRect, 12);
                        g.DrawString(item.Value, fBadge, Brushes.White, pRect.X + 9, pRect.Y + 3);
                    }
                    y += checkRows * 42 + 16;
                }

                // Footer notes
                var noteRect = new Rectangle(pad, y, width - pad * 2, 74);
                FillRoundRect(g, Color.FromArgb(22, 27, 40), noteRect, 10);
                DrawRoundRect(g, pBorder, noteRect, 10);
                string tester = string.IsNullOrWhiteSpace(data.TesterName) ? "Kỹ thuật viên HoangPhat360.Vn" : data.TesterName.Trim();
                string note = string.IsNullOrWhiteSpace(data.ConditionNote) ? "Không có ghi chú thêm." : data.ConditionNote.Trim();
                g.DrawString("Nhân viên test: " + tester, fKey, bWhite, pad + 14, y + 12);
                g.DrawString("Ghi chú ngoại hình: " + note, fVal, bMuted, new RectangleF(pad + 14, y + 38, width - pad * 2 - 28, 28));

                y += 88;
                g.DrawLine(pBorder, pad, y, width - pad, y);
                y += 12;
                using (var fSmall = new Font("Segoe UI", 9.5f, FontStyle.Regular))
                {
                    g.DrawString("HOÀNG PHÁT 360  ·  Tổng đài: 1900.2018  ·  Website: hoangphat360.vn", fKey, bAccent, pad, y);
                    g.DrawString("CN1: 358–360 Trần Hưng Đạo, P.2, Q.5 (0707.62.1818)   |   CN2: 114 Tôn Thất Tùng, P. Bến Thành, Q.1 (0707.67.1818)", fSmall, bMuted, pad, y + 24);
                    g.DrawString("CN3: 485A Nguyễn Thị Thập, P. Tân Hưng, Q.7 (0907.610.620)   ·   Bảo hành & Hỗ trợ kỹ thuật 13:00–21:00", fSmall, bMuted, pad, y + 44);
                }
            }
        }
        return bmp;
    }

    public static string SaveReportPng(ReportCardData data)
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            folder = Path.GetTempPath();
        string safeModel = SanitizeFileName(string.IsNullOrWhiteSpace(data.MachineModel) ? Environment.MachineName : data.MachineModel);
        string fullPath = Path.Combine(folder, "Phieu-Test-HP360-" + safeModel + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
        using (var bmp = RenderReportImage(data))
            bmp.Save(fullPath, ImageFormat.Png);
        return fullPath;
    }

    public static string BuildSalesPostText(ReportCardData data)
    {
        string model = string.IsNullOrWhiteSpace(data.MachineModel) ? Environment.MachineName : data.MachineModel.Trim();
        string note = string.IsNullOrWhiteSpace(data.ConditionNote) ? "Máy đẹp, đã kiểm định kỹ mọi chức năng" : data.ConditionNote.Trim();
        var lines = new List<string>
        {
            "💻 " + model,
            "• CPU: " + CleanLine(data.Cpu),
            "• RAM: " + CleanLine(data.Ram),
            "• GPU: " + CleanLine(data.Gpu),
            "• Ổ cứng: " + CleanLine(data.StorageHealth),
            "• Màn hình: " + CleanLine(data.Screen),
            "• Pin: " + CleanLine(data.Battery),
            "• Tình trạng: " + note
        };
        if (!string.IsNullOrWhiteSpace(data.Serial))
            lines.Add("• " + data.Serial.Trim());
        lines.Add("———————————————");
        lines.Add("🏪 HOÀNG PHÁT 360 · Tổng đài: 1900.2018 · hoangphat360.vn");
        lines.Add("📍 CN1: 358–360 Trần Hưng Đạo, Q.5 (0707.62.1818)");
        lines.Add("📍 CN2: 114 Tôn Thất Tùng, Q.1 (0707.67.1818)");
        lines.Add("📍 CN3: 485A Nguyễn Thị Thập, Q.7 (0907.610.620)");
        return string.Join("\r\n", lines);
    }

    public static void CopyReportImageToClipboard(ReportCardData data)
    {
        using (var bmp = RenderReportImage(data))
            Clipboard.SetImage(bmp);
    }

    private static string CleanLine(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "Chưa đọc được";
        string first = text.Replace("\r\n", " · ").Replace("\n", " · ").Trim();
        return first.Length > 105 ? first.Substring(0, 102) + "…" : first;
    }

    private static void FillRoundRect(Graphics g, Color color, Rectangle rect, int radius)
    {
        using (var path = RoundRectPath(rect, radius))
        using (var brush = new SolidBrush(color))
            g.FillPath(brush, path);
    }

    private static void DrawRoundRect(Graphics g, Pen pen, Rectangle rect, int radius)
    {
        using (var path = RoundRectPath(rect, radius))
            g.DrawPath(pen, path);
    }

    private static GraphicsPath RoundRectPath(Rectangle rect, int radius)
    {
        var path = new GraphicsPath();
        int d = radius * 2;
        path.AddArc(rect.X, rect.Y, d, d, 180, 90);
        path.AddArc(rect.Right - d, rect.Y, d, d, 270, 90);
        path.AddArc(rect.Right - d, rect.Bottom - d, d, d, 0, 90);
        path.AddArc(rect.X, rect.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static string ExportReportHtml(ReportCardData data)
    {
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            folder = Path.GetTempPath();

        string safeModel = SanitizeFileName(string.IsNullOrWhiteSpace(data.MachineModel) ? Environment.MachineName : data.MachineModel);
        string fileName = "Phieu-Test-HP360-" + safeModel + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".html";
        string fullPath = Path.Combine(folder, fileName);

        var rows = new StringBuilder();
        if (data.Checklist != null)
        {
            foreach (var item in data.Checklist)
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
        }

        string tester = string.IsNullOrWhiteSpace(data.TesterName) ? "Kỹ thuật viên HoangPhat360.Vn" : data.TesterName.Trim();
        string note = string.IsNullOrWhiteSpace(data.ConditionNote) ? "Không có ghi chú thêm." : data.ConditionNote.Trim();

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
            + ".box{background:#f7f8fc;border-left:4px solid #5940c2;padding:10px 14px;border-radius:6px;white-space:pre-wrap}"
            + ".actions{margin-top:20px;display:flex;gap:10px}.btn{background:#5940c2;color:#fff;border:0;padding:10px 18px;border-radius:8px;font-weight:700;cursor:pointer}"
            + "@media print{body{background:#fff;padding:0}.sheet{box-shadow:none;border:0;padding:0}.actions{display:none}}"
            + "</style></head><body><div class=\"sheet\">"
            + "<div class=\"top\"><div><div class=\"brand\">HOANGPHAT360.VN by Trần Quang Vũ</div><h1>Phiếu Kiểm Định Phần Cứng</h1>"
            + "<div style=\"color:#4a5568;margin-top:4px\">" + WebUtility.HtmlEncode(data.MachineModel ?? "") + "</div></div>"
            + "<div class=\"meta\">Ngày test: " + DateTime.Now.ToString("dd/MM/yyyy HH:mm") + "<br>WinDesk v" + WebUtility.HtmlEncode(data.AppVersion ?? "") + "<br>NV test: " + WebUtility.HtmlEncode(tester) + "</div></div>"
            + "<h2>1. Kết quả test nhanh tại cửa hàng</h2>"
            + "<table><thead><tr><th>Hạng mục kiểm tra</th><th>Trạng thái</th></tr></thead><tbody>" + rows + "</tbody></table>"
            + "<p style=\"margin-top:12px\"><strong>Ghi chú ngoại hình:</strong> " + WebUtility.HtmlEncode(note) + "</p>"
            + "<h2>2. Sức khỏe ổ cứng &amp; Tình trạng Driver</h2>"
            + "<div class=\"box\">" + WebUtility.HtmlEncode("Ổ cứng:\r\n" + (data.StorageHealth ?? "Chưa đọc") + "\r\n\r\nDriver:\r\n" + (data.DriverSummary ?? "Chưa quét")) + "</div>"
            + "<h2>3. Thông số hệ thống chi tiết</h2>"
            + "<pre>" + WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(data.FullReportText) ? "Chưa đọc được thông số máy." : data.FullReportText) + "</pre>"
            + "<div class=\"actions\"><button class=\"btn\" onclick=\"window.print()\">In phiếu / Lưu PDF</button></div>"
            + "<div style=\"margin-top:22px;padding-top:14px;border-top:1px solid #e6ebf5;display:flex;justify-content:space-between;align-items:center;gap:16px;font-size:12.5px;color:#4a5568\">"
            + "<div><strong style=\"color:#5940c2\">HOÀNG PHÁT 360 · Tổng đài: 1900.2018 · hoangphat360.vn</strong><br>"
            + "CN1: 358–360 Trần Hưng Đạo, P.2, Q.5 (0707.62.1818)<br>"
            + "CN2: 114 Tôn Thất Tùng, P. Bến Thành, Q.1 (0707.67.1818)<br>"
            + "CN3: 485A Nguyễn Thị Thập, P. Tân Hưng, Q.7 (0907.610.620)</div>"
            + "<img width=\"74\" height=\"74\" alt=\"QR HoangPhat360\" src=\"https://api.qrserver.com/v1/create-qr-code/?size=150x150&amp;data=https://hoangphat360.vn\"></div>"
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

    private sealed class TouchTestForm : Form
    {
        private const int Cols = 16;
        private const int Rows = 10;
        private readonly bool[,] hit = new bool[Cols, Rows];
        private bool dragging;

        public TouchTestForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
            TopMost = true;
            DoubleBuffered = true;
            BackColor = Color.FromArgb(15, 17, 26);
            KeyPreview = true;
            KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Escape) Close();
                else if (e.KeyCode == Keys.R) { Array.Clear(hit, 0, hit.Length); Invalidate(); }
            };
            MouseDown += (s, e) => { dragging = true; Mark(e.Location); };
            MouseMove += (s, e) => { if (dragging) Mark(e.Location); };
            MouseUp += (s, e) => dragging = false;
        }

        private void Mark(Point p)
        {
            if (ClientSize.Width <= 0 || ClientSize.Height <= 0) return;
            int c = Math.Max(0, Math.Min(Cols - 1, p.X * Cols / ClientSize.Width));
            int r = Math.Max(0, Math.Min(Rows - 1, p.Y * Rows / ClientSize.Height));
            if (!hit[c, r])
            {
                hit[c, r] = true;
                Invalidate();
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float cw = (float)ClientSize.Width / Cols;
            float ch = (float)ClientSize.Height / Rows;
            int count = 0;
            using (var pen = new Pen(Color.FromArgb(46, 52, 74), 1f))
            using (var green = new SolidBrush(Color.FromArgb(24, 152, 86)))
            {
                for (int c = 0; c < Cols; c++)
                {
                    for (int r = 0; r < Rows; r++)
                    {
                        var rect = new RectangleF(c * cw, r * ch, cw, ch);
                        if (hit[c, r]) { e.Graphics.FillRectangle(green, rect); count++; }
                        e.Graphics.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
                    }
                }
            }
            var box = new Rectangle(24, 24, 540, 58);
            using (var bg = new SolidBrush(Color.FromArgb(190, 15, 17, 26)))
                e.Graphics.FillRectangle(bg, box);
            using (var f1 = new Font("Segoe UI", 11, FontStyle.Bold))
            using (var f2 = new Font("Segoe UI", 9.5f))
            {
                e.Graphics.DrawString("Test Cảm ứng / Touchpad  ·  Đã tô: " + count + "/" + (Cols * Rows) + " ô", f1, Brushes.White, 38, 30);
                e.Graphics.DrawString("Giữ chuột hoặc vuốt màn hình để tô xanh từng ô  ·  Phím R: xóa  ·  Esc: thoát", f2, Brushes.LightGray, 38, 54);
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
                Text = "Bấm từng phím trên bàn phím — phím nhận tín hiệu sẽ sáng xanh.",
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
