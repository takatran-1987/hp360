using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

internal static class LiquidShell
{
    private static HttpListener listener;
    private static NotifyIcon trayIcon;
    private static string baseUrl;
    private static Func<string> getInfoJson;
    private static Func<string> toggleStressJson;
    private static Func<string> checkUpdateJson;

    public static void Run(
        string appVersion,
        Func<string> infoProvider,
        Func<string> stressHandler,
        Func<string> updateHandler)
    {
        getInfoJson = infoProvider;
        toggleStressJson = stressHandler;
        checkUpdateJson = updateHandler;

        int port = FindFreePort();
        baseUrl = "http://127.0.0.1:" + port + "/";

        listener = new HttpListener();
        listener.Prefixes.Add(baseUrl);
        listener.Start();

        Task.Run(() => ServeLoop(appVersion));

        Icon appIcon = SystemIcons.Application;
        try { appIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? SystemIcons.Application; } catch { }

        var menu = new ContextMenuStrip();
        menu.Items.Add("Mở WinDesk " + appVersion, null, (s, e) => OpenAppWindow());
        menu.Items.Add("Thoát WinDesk", null, (s, e) => ExitApp());

        trayIcon = new NotifyIcon
        {
            Icon = appIcon,
            Text = "WinDesk " + appVersion + " · HoangPhat360.Vn",
            ContextMenuStrip = menu,
            Visible = true
        };
        trayIcon.DoubleClick += (s, e) => OpenAppWindow();

        OpenAppWindow();
        Application.Run();
    }

    private static void ExitApp()
    {
        try { if (trayIcon != null) { trayIcon.Visible = false; trayIcon.Dispose(); } } catch { }
        try { if (listener != null) listener.Stop(); } catch { }
        Application.Exit();
    }

    private static int FindFreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    private static void OpenAppWindow()
    {
        string[] candidates = new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Microsoft\Edge\Application\msedge.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), @"Google\Chrome\Application\chrome.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Google\Chrome\Application\chrome.exe")
        };

        foreach (string exe in candidates)
        {
            if (File.Exists(exe))
            {
                try
                {
                    Process.Start(new ProcessStartInfo(exe, "--app=\"" + baseUrl + "\" --window-size=1280,800")
                    {
                        UseShellExecute = false
                    });
                    return;
                }
                catch { }
            }
        }

        try { Process.Start(new ProcessStartInfo(baseUrl) { UseShellExecute = true }); } catch { }
    }

    private static void ServeLoop(string appVersion)
    {
        while (listener != null && listener.IsListening)
        {
            HttpListenerContext ctx = null;
            try { ctx = listener.GetContext(); }
            catch { break; }

            var context = ctx;
            Task.Run(() => HandleRequest(context, appVersion));
        }
    }

    private static void HandleRequest(HttpListenerContext ctx, string appVersion)
    {
        try
        {
            string path = ctx.Request.Url.AbsolutePath.ToLowerInvariant();
            if (path == "/" || path == "/index.html")
            {
                WriteResponse(ctx, "text/html; charset=utf-8", BuildHtml(appVersion));
            }
            else if (path == "/api/info")
            {
                WriteResponse(ctx, "application/json; charset=utf-8", getInfoJson());
            }
            else if (path == "/api/stress")
            {
                WriteResponse(ctx, "application/json; charset=utf-8", toggleStressJson());
            }
            else if (path == "/api/update")
            {
                string json = checkUpdateJson();
                WriteResponse(ctx, "application/json; charset=utf-8", json);
                if (json.Contains("\"restarting\":true"))
                {
                    Task.Delay(600).ContinueWith(_ => ExitApp());
                }
            }
            else if (path == "/api/tool")
            {
                string id = ctx.Request.QueryString["id"] ?? "";
                string err = LaunchTool(id);
                WriteResponse(ctx, "application/json; charset=utf-8",
                    err == null ? "{\"ok\":true}" : "{\"ok\":false,\"error\":\"" + JsonEsc(err) + "\"}");
            }
            else if (path == "/fonts/regular.ttf")
            {
                WriteEmbeddedFont(ctx, "BeVietnamPro-Regular.ttf");
            }
            else if (path == "/fonts/bold.ttf")
            {
                WriteEmbeddedFont(ctx, "BeVietnamPro-Bold.ttf");
            }
            else if (path == "/api/quit")
            {
                WriteResponse(ctx, "application/json; charset=utf-8", "{\"ok\":true}");
                Task.Delay(250).ContinueWith(_ => ExitApp());
            }
            else
            {
                ctx.Response.StatusCode = 404;
                ctx.Response.Close();
            }
        }
        catch
        {
            try { ctx.Response.StatusCode = 500; ctx.Response.Close(); } catch { }
        }
    }

    private static void WriteResponse(HttpListenerContext ctx, string contentType, string body)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(body ?? "");
        ctx.Response.ContentType = contentType;
        ctx.Response.Headers["Cache-Control"] = "no-store";
        ctx.Response.ContentLength64 = bytes.Length;
        ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
        ctx.Response.OutputStream.Close();
    }

    private static void WriteEmbeddedFont(HttpListenerContext ctx, string resourceName)
    {
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
        {
            if (stream == null) { ctx.Response.StatusCode = 404; ctx.Response.Close(); return; }
            using (var ms = new MemoryStream())
            {
                stream.CopyTo(ms);
                byte[] bytes = ms.ToArray();
                ctx.Response.ContentType = "font/ttf";
                ctx.Response.Headers["Cache-Control"] = "public, max-age=86400";
                ctx.Response.ContentLength64 = bytes.Length;
                ctx.Response.OutputStream.Write(bytes, 0, bytes.Length);
                ctx.Response.OutputStream.Close();
            }
        }
    }


    private static string LaunchTool(string id)
    {
        try
        {
            switch (id)
            {
                case "msinfo32": Process.Start(new ProcessStartInfo("msinfo32.exe") { UseShellExecute = true }); break;
                case "taskmgr": Process.Start(new ProcessStartInfo("Taskmgr.exe") { UseShellExecute = true }); break;
                case "devmgmt": Process.Start(new ProcessStartInfo("mmc.exe", "devmgmt.msc") { UseShellExecute = true }); break;
                case "diskmgmt": Process.Start(new ProcessStartInfo("mmc.exe", "diskmgmt.msc") { UseShellExecute = true }); break;
                case "eventvwr": Process.Start(new ProcessStartInfo("mmc.exe", "eventvwr.msc") { UseShellExecute = true }); break;
                case "services": Process.Start(new ProcessStartInfo("mmc.exe", "services.msc") { UseShellExecute = true }); break;
                case "control": Process.Start(new ProcessStartInfo("control.exe") { UseShellExecute = true }); break;
                case "ncpa": Process.Start(new ProcessStartInfo("control.exe", "ncpa.cpl") { UseShellExecute = true }); break;
                case "dxdiag": Process.Start(new ProcessStartInfo("dxdiag.exe") { UseShellExecute = true }); break;
                case "powershell": Process.Start(new ProcessStartInfo(@"WindowsPowerShell\v1.0\powershell.exe") { UseShellExecute = true }); break;
                case "camera": Process.Start(new ProcessStartInfo("microsoft.windows.camera:") { UseShellExecute = true }); break;
                case "sound": Process.Start(new ProcessStartInfo("ms-settings:sound") { UseShellExecute = true }); break;
                default: return "Không tìm thấy công cụ: " + id;
            }
            return null;
        }
        catch (Exception ex) { return ex.Message; }
    }

    public static string JsonEsc(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            if (c == '\\') sb.Append("\\\\");
            else if (c == '"') sb.Append("\\\"");
            else if (c == '\r') sb.Append("\\r");
            else if (c == '\n') sb.Append("\\n");
            else if (c == '\t') sb.Append("\\t");
            else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private static string BuildHtml(string appVersion)
    {
        return @"<!doctype html>
<html lang=""vi"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width,initial-scale=1"">
<title>WinDesk " + appVersion + @" · HoangPhat360.Vn</title>
<style>
:root{
  --accent:#22d3ee;--accent-bg:rgba(34,211,238,.22);--accent-glow:rgba(34,211,238,.48);
  --glass:rgba(255,255,255,.05);--glass-strong:rgba(255,255,255,.10);--border:rgba(255,255,255,.15);
  --text:#f5f8fc;--muted:rgba(224,236,248,.76);--green:#1db96b;--amber:#d99018;--red:#e04452;
}
body.theme-light{
  --accent:#2563eb;--accent-bg:rgba(37,99,235,.16);--accent-glow:rgba(37,99,235,.32);
  --glass:rgba(255,255,255,.78);--glass-strong:rgba(255,255,255,.95);--border:rgba(15,23,42,.12);
  --text:#0f172a;--muted:#475569;background:linear-gradient(145deg,#f4f7fc,#e8effa)!important;
}
*{box-sizing:border-box}
@font-face{font-family:'Be Vietnam Pro';src:url('/fonts/regular.ttf') format('truetype');font-weight:400;font-style:normal;font-display:swap}
@font-face{font-family:'Be Vietnam Pro';src:url('/fonts/bold.ttf') format('truetype');font-weight:600 800;font-style:normal;font-display:swap}
html,body{
  margin:0;min-height:100vh;color:var(--text);font:14px/1.55 'Be Vietnam Pro','Segoe UI',system-ui,sans-serif;-webkit-font-smoothing:antialiased;font-variant-numeric:tabular-nums;
  background-color:#03060c;
  background-image:
    radial-gradient(ellipse 62% 24% at 32% 8%,rgba(16,178,198,.62),transparent 72%),
    radial-gradient(ellipse 52% 22% at 88% 18%,rgba(108,58,196,.52),transparent 70%),
    radial-gradient(ellipse 75% 32% at 45% 24%,rgba(24,78,176,.55),transparent 75%),
    linear-gradient(180deg,#071929 0%,#040914 48%,#020408 100%);
  background-attachment:fixed;
}
.shell{max-width:1240px;margin:0 auto;padding:22px 32px 136px}
.topbar{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:14px;margin-bottom:20px}
.clock-group{display:flex;align-items:center;gap:16px}
.clock{font-size:40px;font-weight:300;letter-spacing:1px;line-height:1}
.vdiv{width:1px;height:36px;background:var(--border)}
.brand-top{font-size:12px;font-weight:700;letter-spacing:1.3px;text-transform:uppercase}
.brand-date{font-size:12px;color:var(--muted)}
.top-actions{display:flex;flex-wrap:wrap;align-items:center;gap:8px}
.pill{
  display:inline-flex;align-items:center;height:36px;padding:0 14px;border-radius:999px;
  border:1px solid var(--border);background:var(--glass);backdrop-filter:blur(16px);
  color:var(--text);font:600 13px/1 inherit;cursor:pointer;transition:.16s;
}
.pill:hover{background:var(--glass-strong);border-color:var(--accent);box-shadow:0 0 18px var(--accent-glow)}
.pill.accent{background:var(--accent-bg);border-color:var(--accent)}
.hero{display:flex;flex-wrap:wrap;align-items:center;gap:12px;margin-bottom:10px}
.hero-title{margin:0;font-size:clamp(28px,3.8vw,44px);font-weight:700;letter-spacing:-.025em;line-height:1.12;outline:none}
.ok-badge{
  padding:5px 14px;border-radius:999px;background:rgba(29,185,107,.18);border:1px solid rgba(29,185,107,.58);
  color:#4ade80;font-size:12px;font-weight:700;letter-spacing:.5px;
}
body.theme-light .ok-badge{color:#15803d}
.mini-badges{display:flex;flex-wrap:wrap;gap:8px;margin-bottom:18px}
.mbadge{padding:5px 12px;border-radius:999px;font-size:12px;font-weight:600;background:var(--glass);border:1px solid var(--border);color:var(--muted)}
.mbadge.ok{border-color:rgba(29,185,107,.55);color:#4ade80}
.mbadge.warn{border-color:rgba(217,144,24,.6);color:#fbbf24}
.mbadge.bad{border-color:rgba(224,68,82,.65);color:#f87171}
body.theme-light .mbadge.ok{color:#15803d}

.grid-6{display:grid;grid-template-columns:repeat(3,1fr);gap:16px;margin-bottom:20px}
.gcard{
  position:relative;overflow:hidden;border-radius:18px;padding:18px 20px;min-height:172px;
  display:flex;flex-direction:column;justify-content:space-between;color:#fff;
  border:1px solid rgba(255,255,255,.24);backdrop-filter:blur(22px);
  box-shadow:inset 0 1.5px 0 rgba(255,255,255,.4),0 12px 32px rgba(0,0,0,.44);transition:transform .16s;
}
.gcard:hover{transform:translateY(-2px)}
.gcard::before{content:'';position:absolute;inset:0 0 auto 0;height:55%;pointer-events:none;background:linear-gradient(180deg,rgba(255,255,255,.20) 0%,rgba(255,255,255,.04) 55%,transparent 100%);border-radius:18px 18px 50% 50% / 18px 18px 22px 22px}
.c-violet{background:linear-gradient(180deg,rgba(72,62,102,.52),rgba(36,24,72,.80) 52%,rgba(139,76,246,.88));border-color:rgba(182,148,255,.45)}
.c-blue{background:linear-gradient(180deg,rgba(56,76,112,.52),rgba(20,38,84,.80) 52%,rgba(45,108,238,.88));border-color:rgba(130,178,255,.45)}
.c-teal{background:linear-gradient(180deg,rgba(58,86,98,.52),rgba(16,52,68,.80) 52%,rgba(14,165,192,.88));border-color:rgba(103,232,249,.44)}
.c-coral{background:linear-gradient(180deg,rgba(96,64,78,.52),rgba(62,24,42,.80) 52%,rgba(225,74,106,.88));border-color:rgba(253,164,175,.45)}
.c-disney{background:linear-gradient(180deg,rgba(112,136,150,.58),rgba(16,96,124,.84) 50%,rgba(20,218,232,.92));border-color:rgba(135,246,255,.72);box-shadow:inset 0 1.5px 0 rgba(255,255,255,.6),0 0 34px rgba(20,218,232,.40)}
.c-emerald{background:linear-gradient(180deg,rgba(54,84,74,.52),rgba(16,52,42,.80) 52%,rgba(22,176,112,.88));border-color:rgba(110,231,183,.45)}
.gt,.gm,.gb{position:relative;z-index:1}.gt{display:flex;justify-content:space-between;align-items:center}
.cap{font-size:18px;font-weight:800;letter-spacing:.8px;color:#fff;text-shadow:0 2px 10px rgba(0,0,0,.3)}
.tag{font-size:11.5px;font-weight:700;color:#fff;background:rgba(0,0,0,.24);padding:3px 9px;border-radius:999px}
.gm{display:flex;justify-content:space-between;align-items:center;gap:12px;margin:8px 0 4px}
.val{font-size:clamp(21px,2.2vw,28px);font-weight:700;letter-spacing:-.02em;line-height:1.2;color:#fff;word-break:break-word}
.ico{width:42px;height:42px;border-radius:12px;flex-shrink:0;background:rgba(255,255,255,.15);border:1px solid rgba(255,255,255,.28);display:flex;align-items:center;justify-content:center}
.sub{font-size:13px;color:rgba(245,250,255,.92);line-height:1.42}
.bar{height:6px;border-radius:999px;background:rgba(0,0,0,.28);overflow:hidden;margin:8px 0 6px}
.bar-fill{height:100%;border-radius:999px;background:#fff;width:0%;transition:width .55s ease;box-shadow:0 0 10px rgba(255,255,255,.75)}
.ring{position:relative;width:64px;height:64px;flex-shrink:0}.ring svg{width:64px;height:64px;transform:rotate(-90deg)}
.rbg{fill:none;stroke:rgba(0,0,0,.28);stroke-width:6}.rfg{fill:none;stroke:#fff;stroke-width:6;stroke-linecap:round;stroke-dasharray:163.36;stroke-dashoffset:163.36;transition:stroke-dashoffset .7s ease;filter:drop-shadow(0 0 6px rgba(255,255,255,.85))}
.rtxt{position:absolute;inset:0;display:flex;align-items:center;justify-content:center;font-size:13px;font-weight:700}

.panel{display:none}.panel.active{display:block}
.box{background:var(--glass);border:1px solid var(--border);border-radius:16px;padding:18px 22px;backdrop-filter:blur(18px);margin-bottom:16px}
.sec-h{margin:14px 0 10px;font-size:13px;font-weight:700;color:var(--muted);letter-spacing:.6px;text-transform:uppercase}
.row{display:flex;flex-wrap:wrap;gap:9px;align-items:center}
.btn{display:inline-flex;align-items:center;justify-content:center;gap:7px;height:36px;padding:0 15px;border-radius:10px;border:1px solid var(--border);background:var(--glass-strong);color:var(--text);font:600 13px/1 inherit;cursor:pointer;transition:.14s}
.btn:hover{border-color:var(--accent);box-shadow:0 0 14px var(--accent-glow)}
.btn.accent{background:var(--accent-bg);border-color:var(--accent)}
.btn.green{background:rgba(29,185,107,.24);border-color:#22c55e;color:#fff}
.btn.red{background:rgba(224,68,82,.24);border-color:#f87171;color:#fff}
.btn:disabled{opacity:.42;cursor:not-allowed}

.detail-grid{display:grid;grid-template-columns:repeat(2,1fr);gap:14px}
.dcard{background:var(--glass);border:1px solid var(--border);border-radius:14px;padding:16px 18px;backdrop-filter:blur(16px)}
.dcap{font-size:12px;font-weight:700;color:var(--accent);text-transform:uppercase;letter-spacing:.5px;margin-bottom:6px}
.dval{white-space:pre-line;font-size:13.5px;line-height:1.55}

.kb-wrap{overflow-x:auto;padding-bottom:6px;margin-top:12px}
.kb{display:flex;flex-direction:column;gap:6px;min-width:740px}
.kb-row{display:flex;gap:6px}
.key{height:44px;min-width:42px;padding:0 6px;border-radius:8px;background:var(--glass-strong);border:1px solid var(--border);color:var(--text);display:flex;align-items:center;justify-content:center;font-size:12px;font-weight:600;user-select:none;transition:.07s}
.key.active{background:var(--accent-bg);border-color:var(--accent);transform:scale(.96)}
.key.tested{background:rgba(29,185,107,.34);border-color:#22c55e}

canvas.wave{width:100%;height:100px;display:block;border-radius:10px;background:rgba(0,0,0,.45);margin-top:12px}
video.cam{width:100%;max-width:560px;aspect-ratio:16/9;background:#000;border-radius:12px;margin-top:12px;display:block;object-fit:cover;border:1px solid var(--border)}

.dock-wrap{position:fixed;left:0;right:0;bottom:0;z-index:900;display:flex;justify-content:center;padding:24px 12px 18px;pointer-events:none;background:linear-gradient(180deg,transparent 0%,rgba(2,5,8,.90) 65%,rgba(2,5,8,.98) 100%)}
.dock{pointer-events:auto;display:flex;align-items:center;gap:4px;padding:6px;border-radius:999px;background:rgba(14,20,30,.86);border:1px solid rgba(255,255,255,.16);backdrop-filter:blur(22px);box-shadow:0 12px 36px rgba(0,0,0,.6)}
.dock-btn{border:1px solid transparent;background:transparent;color:var(--muted);padding:9px 18px;border-radius:999px;font:600 13px/1 inherit;cursor:pointer;white-space:nowrap;transition:.16s}
.dock-btn:hover{color:var(--text)}
.dock-btn.active{color:#fff;background:linear-gradient(180deg,rgba(112,136,150,.5),rgba(20,200,220,.82));border-color:rgba(145,246,255,.7);box-shadow:0 0 18px rgba(20,218,232,.42)}

.toast{position:fixed;top:20px;left:50%;transform:translateX(-50%) translateY(-80px);z-index:9999;background:rgba(14,20,30,.95);border:1px solid var(--accent);color:#fff;padding:10px 18px;border-radius:999px;font-size:13px;font-weight:600;transition:.25s;pointer-events:none}
.toast.show{transform:translateX(-50%) translateY(0)}
.overlay{position:fixed;inset:0;z-index:9999;display:none;cursor:pointer;user-select:none}
.overlay.open{display:block}
.overlay-hud{position:fixed;top:22px;left:22px;background:rgba(8,12,20,.84);color:#fff;padding:12px 16px;border-radius:10px;border:1px solid rgba(255,255,255,.15);font-size:13.5px;pointer-events:none}
.touch-grid{display:grid;grid-template-columns:repeat(16,1fr);grid-template-rows:repeat(10,1fr);width:100vw;height:100vh;background:#020508;touch-action:none}
.t-cell{border:1px solid #1b2436}.t-cell.on{background:var(--green)}

.zoom-bar{display:none;align-items:center;gap:4px;height:36px;padding:0 6px;border-radius:999px;border:1px solid var(--border);background:var(--glass);backdrop-filter:blur(16px)}
.zbtn{border:0;background:transparent;color:var(--text);font:700 13px/1 inherit;padding:6px 10px;border-radius:999px;cursor:pointer}
.zbtn:hover{background:var(--glass-strong)}
body.showcase-mode .zoom-bar{display:inline-flex}
body.showcase-mode .below-fold,body.showcase-mode .dock-wrap,body.showcase-mode .mini-badges{display:none}
body.showcase-mode .shell{min-height:100vh;display:flex;flex-direction:column;justify-content:center;padding:30px 44px}
@media(max-width:920px){.grid-6,.detail-grid{grid-template-columns:1fr}}
</style>
</head>
<body>
<div class=""toast"" id=""toast"">Đã xong!</div>
<div class=""shell"">
  <header class=""topbar"">
    <div class=""clock-group"">
      <div class=""clock"" id=""clk"">--:--</div>
      <div class=""vdiv""></div>
      <div>
        <div class=""brand-top"">HOANGPHAT360.VN BY TRẦN QUANG VŨ</div>
        <div class=""brand-date"" id=""dtLbl"">WINDESK " + appVersion + @" · TỔNG QUAN HỆ THỐNG</div>
      </div>
    </div>
    <div class=""top-actions"">
      <button class=""pill"" id=""btnRefresh"" onclick=""loadInfo(true)"">Làm mới</button>
      <div class=""zoom-bar"" title=""Phóng to / Thu nhỏ khi trình chiếu (+ / - / 0 hoặc Ctrl + cuộn chuột)""><button class=""zbtn"" onclick=""stepZoom(-0.1)"">−</button><button class=""zbtn"" id=""zoomLbl"" onclick=""setZoom(1)"">100%</button><button class=""zbtn"" onclick=""stepZoom(0.1)"">+</button></div>
      <button class=""pill"" id=""btnShowcase"" onclick=""toggleShowcase()"">Trình chiếu (F11)</button>
      <button class=""pill"" onclick=""copySales()"">Copy báo giá Zalo</button>
      <button class=""pill"" onclick=""document.body.classList.toggle('theme-light')"">Sáng / Tối</button>
      <button class=""pill accent"" id=""btnUpdate"" onclick=""checkUpdate()"">Cập nhật app</button>
    </div>
  </header>

  <!-- 1. TỔNG QUAN -->
  <section class=""panel active"" id=""panel-overview"">
    <div class=""hero"">
      <h1 class=""hero-title"" id=""devModel"" contenteditable=""true"" title=""Bấm để sửa tên máy hoặc thêm giá bán khi quay clip"">Đang đọc thông số máy…</h1>
      <span class=""ok-badge"">✓ HOANGPHAT360.VN · THÔNG SỐ THỰC TẾ</span>
    </div>
    <div class=""mini-badges"" id=""miniBadges""></div>

    <div class=""grid-6"">
      <div class=""gcard c-violet"">
        <div class=""gt""><span class=""cap"">CPU</span><span class=""tag"" id=""tagCpu"">—</span></div>
        <div class=""gm""><div class=""val"" id=""valCpu"">—</div><div class=""ico""><svg width=""22"" height=""22"" viewBox=""0 0 24 24"" fill=""none"" stroke=""#fff"" stroke-width=""2""><rect x=""5"" y=""5"" width=""14"" height=""14"" rx=""2""/><rect x=""9"" y=""9"" width=""6"" height=""6""/></svg></div></div>
        <div class=""gb""><div class=""bar""><div class=""bar-fill"" id=""barCpu""></div></div><div class=""sub"" id=""subCpu"">Đang đọc…</div></div>
      </div>

      <div class=""gcard c-blue"">
        <div class=""gt""><span class=""cap"">RAM</span><span class=""tag"" id=""tagRam"">—</span></div>
        <div class=""gm""><div class=""val"" id=""valRam"">—</div><div class=""ico""><svg width=""22"" height=""22"" viewBox=""0 0 24 24"" fill=""none"" stroke=""#fff"" stroke-width=""2""><rect x=""2"" y=""6"" width=""20"" height=""12"" rx=""2""/><path d=""M6 10v4M10 10v4M14 10v4M18 10v4""/></svg></div></div>
        <div class=""gb""><div class=""bar""><div class=""bar-fill"" id=""barRam""></div></div><div class=""sub"" id=""subRam"">Đang đọc…</div></div>
      </div>

      <div class=""gcard c-teal"">
        <div class=""gt""><span class=""cap"">Ổ CỨNG</span><span class=""tag"" id=""tagDisk"">—</span></div>
        <div class=""gm""><div class=""val"" id=""valDisk"">—</div><div class=""ico""><svg width=""22"" height=""22"" viewBox=""0 0 24 24"" fill=""none"" stroke=""#fff"" stroke-width=""2""><ellipse cx=""12"" cy=""5"" rx=""9"" ry=""3""/><path d=""M3 5v14c0 1.66 4 3 9 3s9-1.34 9-3V5""/></svg></div></div>
        <div class=""gb""><div class=""bar""><div class=""bar-fill"" id=""barDisk""></div></div><div class=""sub"" id=""subDisk"">Đang đọc…</div></div>
      </div>

      <div class=""gcard c-coral"">
        <div class=""gt""><span class=""cap"">MÀN HÌNH</span><span class=""tag"" id=""tagScr"">—</span></div>
        <div class=""gm""><div class=""val"" id=""valScr"">—</div><div class=""ico""><svg width=""22"" height=""22"" viewBox=""0 0 24 24"" fill=""none"" stroke=""#fff"" stroke-width=""2""><rect x=""2"" y=""3"" width=""20"" height=""14"" rx=""2""/><path d=""M8 21h8M12 17v4""/></svg></div></div>
        <div class=""gb""><div class=""bar""><div class=""bar-fill"" style=""width:100%""></div></div><div class=""sub"" id=""subScr"">Đang đọc…</div></div>
      </div>

      <div class=""gcard c-disney"">
        <div class=""gt""><span class=""cap"">PIN</span><span class=""tag"" id=""tagBat"">Sức khỏe</span></div>
        <div class=""gm""><div class=""val"" id=""valBat"">—</div><div class=""ring""><svg viewBox=""0 0 60 60""><circle class=""rbg"" cx=""30"" cy=""30"" r=""26""/><circle class=""rfg"" id=""batRing"" cx=""30"" cy=""30"" r=""26""/></svg><div class=""rtxt"" id=""batRingTxt"">—</div></div></div>
        <div class=""gb""><div class=""sub"" id=""subBat"">Đang đọc…</div></div>
      </div>

      <div class=""gcard c-emerald"">
        <div class=""gt""><span class=""cap"">GPU</span><span class=""tag"">Đồ họa</span></div>
        <div class=""gm""><div class=""val"" id=""valGpu"">—</div><div class=""ico""><svg width=""22"" height=""22"" viewBox=""0 0 24 24"" fill=""none"" stroke=""#fff"" stroke-width=""2""><rect x=""2"" y=""5"" width=""20"" height=""14"" rx=""2""/><circle cx=""8"" cy=""12"" r=""2.5""/><circle cx=""16"" cy=""12"" r=""2.5""/></svg></div></div>
        <div class=""gb""><div class=""bar""><div class=""bar-fill"" style=""width:100%""></div></div><div class=""sub"" id=""subGpu"">Đang đọc…</div></div>
      </div>
    </div>

    <div class=""below-fold"">
      <div class=""box"" style=""display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:14px;font-size:12.5px;color:var(--muted)"">
        <div contenteditable=""true"">
          <strong style=""color:var(--accent)"">HOÀNG PHÁT 360 · Tổng đài: 1900.2018 · Website: hoangphat360.vn</strong><br>
          CN1: 358–360 Trần Hưng Đạo, P.2, Q.5 (0707.62.1818) &nbsp;|&nbsp; CN2: 114 Tôn Thất Tùng, P. Bến Thành, Q.1 (0707.67.1818) &nbsp;|&nbsp; CN3: 485A Nguyễn Thị Thập, P. Tân Hưng, Q.7 (0907.610.620)
        </div>
        <img width=""60"" height=""60"" style=""border-radius:8px;background:#fff;padding:3px"" alt=""QR"" src=""https://api.qrserver.com/v1/create-qr-code/?size=140x140&amp;data=https://hoangphat360.vn"">
      </div>
    </div>
  </section>

  <!-- 2. CHI TIẾT MÁY -->
  <section class=""panel"" id=""panel-details"">
    <div class=""sec-h"">Thông số phần cứng &amp; Sức khỏe chi tiết</div>
    <div class=""detail-grid"" id=""detailGrid""></div>
  </section>

  <!-- 3. TEST PHẦN CỨNG -->
  <section class=""panel"" id=""panel-test"">
    <div class=""sec-h"">Công cụ test phần cứng trực tiếp</div>
    <div class=""box"">
      <div class=""row"" style=""margin-bottom:10px"">
        <button class=""btn accent"" onclick=""openScreenTest(0)"">Test màn hình (7 màu)</button>
        <button class=""btn accent"" onclick=""openTouchTest()"">Test cảm ứng / Touchpad</button>
        <button class=""btn"" onclick=""playChime(-1,'Loa Trái')"">Loa Trái</button>
        <button class=""btn"" onclick=""playChime(1,'Loa Phải')"">Loa Phải</button>
        <button class=""btn"" onclick=""playChime(0,'Cả 2 loa')"">Cả 2 loa</button>
        <button class=""btn"" onclick=""runTool('camera')"">Mở Camera</button>
        <button class=""btn"" onclick=""runTool('sound')"">Âm thanh / Mic</button>
        <button class=""btn"" id=""stressBtn"" onclick=""toggleStress()"">Stress Test CPU (30s)</button>
      </div>
      <div id=""testStatus"" style=""color:var(--muted);font-size:13px"">Sẵn sàng kiểm tra trực tiếp.</div>
    </div>

    <div class=""sec-h"">Test Bàn phím trực quan</div>
    <div class=""box"">
      <div class=""row"">
        <button class=""btn"" onclick=""resetKb()"">Đặt lại bàn phím</button>
        <span id=""kbInfo"" style=""color:var(--muted);font-size:13px"">Bấm từng phím trên máy để kiểm tra.</span>
      </div>
      <div class=""kb-wrap""><div class=""kb"" id=""kbBoard""></div></div>
    </div>

    <div class=""sec-h"">Test Micro &amp; Webcam trực tiếp trong app</div>
    <div class=""box"">
      <div class=""row"">
        <button class=""btn accent"" onclick=""startMic()"">Bật sóng âm Micro</button>
        <button class=""btn"" onclick=""startCam()"">Bật Webcam</button>
        <button class=""btn red"" onclick=""stopMedia()"">Tắt Mic / Cam</button>
      </div>
      <canvas class=""wave"" id=""micCanvas"" width=""800"" height=""100""></canvas>
      <video class=""cam"" id=""camVideo"" autoplay playsinline muted style=""display:none""></video>
    </div>

    <div class=""sec-h"">Checklist Đạt / Lỗi &amp; Xuất phiếu</div>
    <div class=""box"">
      <div class=""row"" id=""checkRow"" style=""margin-bottom:12px""></div>
      <div class=""row"">
        <button class=""btn accent"" onclick=""copySales()"">Copy báo giá Zalo</button>
        <button class=""btn"" onclick=""copyRawReport()"">Copy toàn bộ thông số</button>
        <button class=""btn"" onclick=""window.print()"">In / Lưu PDF</button>
      </div>
    </div>
  </section>

  <!-- 4. CÔNG CỤ WINDOWS -->
  <section class=""panel"" id=""panel-tools"">
    <div class=""sec-h"">Mở nhanh công cụ Windows</div>
    <div class=""box"">
      <div class=""row"">
        <button class=""btn"" onclick=""runTool('msinfo32')"">Thông tin hệ thống</button>
        <button class=""btn"" onclick=""runTool('taskmgr')"">Task Manager</button>
        <button class=""btn"" onclick=""runTool('devmgmt')"">Device Manager</button>
        <button class=""btn"" onclick=""runTool('diskmgmt')"">Disk Management</button>
        <button class=""btn"" onclick=""runTool('eventvwr')"">Event Viewer</button>
        <button class=""btn"" onclick=""runTool('services')"">Services</button>
        <button class=""btn"" onclick=""runTool('control')"">Control Panel</button>
        <button class=""btn"" onclick=""runTool('ncpa')"">Kết nối mạng</button>
        <button class=""btn"" onclick=""runTool('dxdiag')"">DxDiag</button>
        <button class=""btn"" onclick=""runTool('powershell')"">PowerShell</button>
        <button class=""btn red"" onclick=""fetch('/api/quit');window.close()"">Thoát hoàn toàn WinDesk</button>
      </div>
    </div>
  </section>
</div>

<div class=""dock-wrap"">
  <nav class=""dock"" id=""dock"">
    <button class=""dock-btn active"" data-panel=""overview"">Tổng quan</button>
    <button class=""dock-btn"" data-panel=""details"">Chi tiết máy</button>
    <button class=""dock-btn"" data-panel=""test"">Test phần cứng</button>
    <button class=""dock-btn"" data-panel=""tools"">Công cụ Windows</button>
  </nav>
</div>

<div class=""overlay"" id=""screenOverlay""><div class=""overlay-hud"" id=""screenHud""></div></div>
<div class=""overlay"" id=""touchOverlay""><div class=""overlay-hud"" id=""touchHud"">Vuốt/giữ chuột tô xanh từng ô · Phím R: xóa · Esc: thoát</div><div class=""touch-grid"" id=""touchGrid""></div></div>

<script>
let appData = null;
function showToast(m){const t=document.getElementById('toast');t.textContent=m;t.classList.add('show');setTimeout(()=>t.classList.remove('show'),2300);}
function updateClock(){const d=new Date();document.getElementById('clk').textContent=String(d.getHours()).padStart(2,'0')+':'+String(d.getMinutes()).padStart(2,'0');}
updateClock();setInterval(updateClock,15000);

function openPanel(n){
  document.querySelectorAll('#dock .dock-btn').forEach(b=>b.classList.toggle('active',b.dataset.panel===n));
  document.querySelectorAll('.panel').forEach(p=>p.classList.toggle('active',p.id==='panel-'+n));
  window.scrollTo({top:0,behavior:'smooth'});
}
document.querySelectorAll('#dock .dock-btn').forEach(b=>b.onclick=()=>openPanel(b.dataset.panel));

let scZoom=1;
function setZoom(v){
  scZoom=Math.max(0.7,Math.min(1.6,Math.round(v*10)/10));
  document.querySelector('.shell').style.zoom=scZoom;
  const lbl=document.getElementById('zoomLbl'); if(lbl) lbl.textContent=Math.round(scZoom*100)+'%';
}
function stepZoom(d){setZoom(scZoom+d);}
window.addEventListener('wheel',e=>{
  if(document.body.classList.contains('showcase-mode')&&e.ctrlKey){e.preventDefault();stepZoom(e.deltaY<0?0.1:-0.1);}
},{passive:false});
function toggleShowcase(){
  const on=document.body.classList.toggle('showcase-mode');
  document.getElementById('btnShowcase').textContent=on?'Thoát (Esc)':'Trình chiếu (F11)';
  if(on){openPanel('overview');if(document.documentElement.requestFullscreen)document.documentElement.requestFullscreen().catch(()=>{});}
  else{setZoom(1);if(document.fullscreenElement&&document.exitFullscreen)document.exitFullscreen().catch(()=>{});}
}
document.addEventListener('fullscreenchange',()=>{if(!document.fullscreenElement&&document.body.classList.contains('showcase-mode')){document.body.classList.remove('showcase-mode');setZoom(1);document.getElementById('btnShowcase').textContent='Trình chiếu (F11)';}});

async function loadInfo(toast){
  try{
    const res = await fetch('/api/info');
    appData = await res.json();
    document.getElementById('devModel').textContent = appData.model || 'Máy tính Windows';
    document.getElementById('tagCpu').textContent = appData.cpuPct != null ? ('Tải ' + appData.cpuPct + '%') : 'CPU';
    document.getElementById('valCpu').textContent = appData.cpuTitle;
    document.getElementById('subCpu').textContent = appData.cpuSub;
    document.getElementById('barCpu').style.width = (appData.cpuPct || 30) + '%';

    document.getElementById('tagRam').textContent = appData.ramPct != null ? ('Dùng ' + appData.ramPct + '%') : 'RAM';
    document.getElementById('valRam').textContent = appData.ramTitle;
    document.getElementById('subRam').textContent = appData.ramSub;
    document.getElementById('barRam').style.width = (appData.ramPct || 40) + '%';

    document.getElementById('tagDisk').textContent = appData.diskBadge || 'SSD';
    document.getElementById('valDisk').textContent = appData.diskTitle;
    document.getElementById('subDisk').textContent = appData.diskSub;
    document.getElementById('barDisk').style.width = (appData.diskPct || 35) + '%';

    document.getElementById('tagScr').textContent = appData.scrBadge || 'Màn hình';
    document.getElementById('valScr').textContent = appData.scrTitle;
    document.getElementById('subScr').textContent = appData.scrSub;

    document.getElementById('valBat').textContent = appData.batTitle;
    document.getElementById('subBat').textContent = appData.batSub;
    const circ=163.36, pct=appData.batPct;
    document.getElementById('batRing').style.strokeDashoffset = pct!=null ? circ*(1-Math.max(0,Math.min(100,pct))/100) : circ;
    document.getElementById('batRingTxt').textContent = pct!=null ? (pct+'%') : 'N/A';

    document.getElementById('valGpu').textContent = appData.gpuTitle;
    document.getElementById('subGpu').textContent = appData.gpuSub;

    const mb = document.getElementById('miniBadges');
    mb.innerHTML = (appData.badges || []).map(b => '<span class=""mbadge ' + b.cls + '"">' + b.text + '</span>').join('');

    const dg = document.getElementById('detailGrid');
    dg.innerHTML = (appData.details || []).map(d => '<div class=""dcard""><div class=""dcap"">' + d.k + '</div><div class=""dval"">' + d.v + '</div></div>').join('');
    if(toast) showToast('Đã làm mới thông số phần cứng!');
  }catch(e){showToast('Lỗi đọc thông số: '+e.message);}
}
loadInfo(false);

async function runTool(id){
  const r = await (await fetch('/api/tool?id='+encodeURIComponent(id))).json();
  if(!r.ok) showToast(r.error||'Không mở được công cụ');
}
async function checkUpdate(){
  const btn=document.getElementById('btnUpdate');
  btn.textContent='Đang kiểm tra…';
  try{
    const r = await (await fetch('/api/update')).json();
    showToast(r.message || 'Đã kiểm tra cập nhật.');
    if(r.restarting) setTimeout(()=>window.close(), 500);
  }catch(e){showToast('Lỗi cập nhật: '+e.message);}
  btn.textContent='Cập nhật app';
}
let stressPoll=0;
async function toggleStress(){
  const r = await (await fetch('/api/stress')).json();
  const btn=document.getElementById('stressBtn'), st=document.getElementById('testStatus');
  if(r.active){
    btn.classList.add('red'); btn.textContent='Dừng Stress Test';
    st.textContent='Đang chạy Stress Test CPU đa luồng (30s) — lắng nghe tiếng quạt & độ ổn định…';
    clearInterval(stressPoll);
    stressPoll=setInterval(async()=>{
      const x = await (await fetch('/api/info')).json();
      if(!x.stressActive){clearInterval(stressPoll);btn.classList.remove('red');btn.textContent='Stress Test CPU (30s)';st.textContent='Đã hoàn tất Stress Test CPU.';}
    },1500);
  }else{
    clearInterval(stressPoll); btn.classList.remove('red'); btn.textContent='Stress Test CPU (30s)'; st.textContent='Đã dừng Stress Test.';
  }
}
function copySales(){if(appData&&appData.salesPost) navigator.clipboard.writeText(appData.salesPost).then(()=>showToast('Đã copy báo giá Zalo!'));}
function copyRawReport(){if(appData&&appData.rawReport) navigator.clipboard.writeText(appData.rawReport).then(()=>showToast('Đã copy toàn bộ thông số!'));}

// Screen 7-color
const scrModes=[{bg:'#ff0000',n:'1/7 · ĐỎ'},{bg:'#00ff00',n:'2/7 · XANH LÁ'},{bg:'#0000ff',n:'3/7 · XANH DƯƠNG'},{bg:'#fff',n:'4/7 · TRẮNG'},{bg:'#000',n:'5/7 · ĐEN'},{bg:'#808080',n:'6/7 · XÁM 50%'},{bg:'linear-gradient(90deg,red,yellow,lime,cyan,blue,magenta,white,black)',n:'7/7 · DẢI MÀU'}];
let scrI=0,scrO=document.getElementById('screenOverlay'),scrH=document.getElementById('screenHud');
function renderScr(){scrO.style.background=scrModes[scrI].bg;scrH.innerHTML='<strong>'+scrModes[scrI].n+'</strong> · Click/Space: tiếp · Esc: thoát';}
function openScreenTest(i){scrI=i||0;renderScr();scrO.classList.add('open');if(scrO.requestFullscreen)scrO.requestFullscreen().catch(()=>{});}
function closeScr(){scrO.classList.remove('open');if(document.fullscreenElement)document.exitFullscreen().catch(()=>{});}
scrO.onclick=()=>{if(scrI+1>=scrModes.length)closeScr();else{scrI++;renderScr();}};

// Keyboard
const tested=new Set(),kbMap=new Map();
(function buildKb(){
  const rows=[
    [['Escape','Esc',1.1],['F1','F1',1],['F2','F2',1],['F3','F3',1],['F4','F4',1],['F5','F5',1],['F6','F6',1],['F7','F7',1],['F8','F8',1],['F9','F9',1],['F10','F10',1],['F11','F11',1],['F12','F12',1],['Delete','Del',1.2]],
    [['Backquote','`',1],['Digit1','1',1],['Digit2','2',1],['Digit3','3',1],['Digit4','4',1],['Digit5','5',1],['Digit6','6',1],['Digit7','7',1],['Digit8','8',1],['Digit9','9',1],['Digit0','0',1],['Minus','-',1],['Equal','=',1],['Backspace','Backspace',2]],
    [['Tab','Tab',1.5],['KeyQ','Q',1],['KeyW','W',1],['KeyE','E',1],['KeyR','R',1],['KeyT','T',1],['KeyY','Y',1],['KeyU','U',1],['KeyI','I',1],['KeyO','O',1],['KeyP','P',1],['BracketLeft','[',1],['BracketRight',']',1],['Backslash','\\',1.5]],
    [['CapsLock','Caps',1.8],['KeyA','A',1],['KeyS','S',1],['KeyD','D',1],['KeyF','F',1],['KeyG','G',1],['KeyH','H',1],['KeyJ','J',1],['KeyK','K',1],['KeyL','L',1],['Semicolon',';',1],['Quote',""'"",1],['Enter','Enter',2.2]],
    [['ShiftLeft','Shift',2.3],['KeyZ','Z',1],['KeyX','X',1],['KeyC','C',1],['KeyV','V',1],['KeyB','B',1],['KeyN','N',1],['KeyM','M',1],['Comma',',',1],['Period','.',1],['Slash','/',1],['ShiftRight','Shift',1.7],['ArrowUp','↑',1]],
    [['ControlLeft','Ctrl',1.4],['MetaLeft','Win',1.2],['AltLeft','Alt',1.2],['Space','Space',5.6],['AltRight','Alt',1.2],['ControlRight','Ctrl',1.4],['ArrowLeft','←',1],['ArrowDown','↓',1],['ArrowRight','→',1]]
  ];
  const b=document.getElementById('kbBoard');
  rows.forEach(r=>{const d=document.createElement('div');d.className='kb-row';r.forEach(([c,l,f])=>{const k=document.createElement('div');k.className='key';k.style.flex=f;k.textContent=l;d.appendChild(k);kbMap.set(c,k);});b.appendChild(d);});
})();
function resetKb(){tested.clear();kbMap.forEach(e=>e.classList.remove('active','tested'));document.getElementById('kbInfo').textContent='Đã đặt lại.';}
window.addEventListener('keydown',e=>{
  if(e.key==='F11'){e.preventDefault();toggleShowcase();return;}
  if(scrO.classList.contains('open')){e.preventDefault();if(e.key==='Escape')closeScr();else{if(scrI+1>=scrModes.length)closeScr();else{scrI++;renderScr();}}return;}
  if(touchO.classList.contains('open')){if(e.key==='Escape')closeTouch();if(e.key==='r'||e.key==='R')resetTouch();return;}
  if(document.body.classList.contains('showcase-mode')){if(e.key==='Escape'){toggleShowcase();return;}if(e.key==='+'||e.key==='='){e.preventDefault();stepZoom(0.1);return;}if(e.key==='-'){e.preventDefault();stepZoom(-0.1);return;}if(e.key==='0'){e.preventDefault();setZoom(1);return;}}
  if(document.getElementById('panel-test').classList.contains('active')){e.preventDefault();tested.add(e.code);const el=kbMap.get(e.code);if(el)el.classList.add('active','tested');document.getElementById('kbInfo').textContent='Phím: '+e.code+' · Đã test: '+tested.size;}
});
window.addEventListener('keyup',e=>{const el=kbMap.get(e.code);if(el)el.classList.remove('active');});

// Speaker & Mic & Cam
let actx=null;
function playChime(pan,lbl){
  if(!actx)actx=new(window.AudioContext||window.webkitAudioContext)();if(actx.state==='suspended')actx.resume();
  const n=actx.currentTime,o=actx.createOscillator(),g=actx.createGain();
  o.frequency.setValueAtTime(523.25,n);o.frequency.setValueAtTime(659.25,n+0.45);
  g.gain.setValueAtTime(0.001,n);g.gain.exponentialRampToValueAtTime(0.35,n+0.04);g.gain.exponentialRampToValueAtTime(0.001,n+1.15);
  if(actx.createStereoPanner){const p=actx.createStereoPanner();p.pan.setValueAtTime(pan,n);o.connect(g).connect(p).connect(actx.destination);}else o.connect(g).connect(actx.destination);
  o.start(n);o.stop(n+1.2);document.getElementById('testStatus').textContent='Đang phát: '+lbl;
}
let mStream=null,cStream=null,mAnim=0;
async function startMic(){
  try{
    mStream=await navigator.mediaDevices.getUserMedia({audio:true});
    const ctx=new(window.AudioContext||window.webkitAudioContext)(),src=ctx.createMediaStreamSource(mStream),an=ctx.createAnalyser();an.fftSize=256;src.connect(an);
    const data=new Uint8Array(an.frequencyBinCount),cv=document.getElementById('micCanvas'),g=cv.getContext('2d');
    function draw(){mAnim=requestAnimationFrame(draw);an.getByteFrequencyData(data);g.fillStyle='#060a10';g.fillRect(0,0,cv.width,cv.height);const bw=cv.width/data.length;for(let i=0;i<data.length;i++){const h=(data[i]/255)*cv.height;g.fillStyle=i%2?'#8b5cf6':'#22d3ee';g.fillRect(i*bw,cv.height-h,bw-2,h);}}
    draw();
  }catch(e){showToast('Không mở được Micro: '+e.message);}
}
async function startCam(){
  try{cStream=await navigator.mediaDevices.getUserMedia({video:true});const v=document.getElementById('camVideo');v.srcObject=cStream;v.style.display='block';}
  catch(e){showToast('Không mở được Webcam: '+e.message);}
}
function stopMedia(){
  cancelAnimationFrame(mAnim);if(mStream){mStream.getTracks().forEach(t=>t.stop());mStream=null;}
  if(cStream){cStream.getTracks().forEach(t=>t.stop());cStream=null;}
  document.getElementById('camVideo').style.display='none';
}

// Touch
const touchO=document.getElementById('touchOverlay'),touchG=document.getElementById('touchGrid');let tDown=false,tCnt=0;
for(let i=0;i<160;i++){const c=document.createElement('div');c.className='t-cell';touchG.appendChild(c);}
function markT(x,y){const e=document.elementFromPoint(x,y);if(e&&e.classList.contains('t-cell')&&!e.classList.contains('on')){e.classList.add('on');tCnt++;}}
function resetTouch(){tCnt=0;touchG.querySelectorAll('.t-cell').forEach(c=>c.classList.remove('on'));}
function closeTouch(){touchO.classList.remove('open');if(document.fullscreenElement)document.exitFullscreen().catch(()=>{});}
function openTouchTest(){resetTouch();touchO.classList.add('open');if(touchO.requestFullscreen)touchO.requestFullscreen().catch(()=>{});}
touchG.addEventListener('pointerdown',e=>{tDown=true;markT(e.clientX,e.clientY);});
touchG.addEventListener('pointermove',e=>{if(tDown)markT(e.clientX,e.clientY);});
window.addEventListener('pointerup',()=>tDown=false);

// Checklist
['Màn hình','Bàn phím','Loa','Micro','Webcam','Cảm ứng','Ngoại hình'].forEach(n=>{
  let s=0;const b=document.createElement('button');b.className='btn';b.textContent=n+': Chưa test';
  b.onclick=()=>{s=(s+1)%3;b.className='btn'+(s===1?' green':(s===2?' red':''));b.textContent=n+': '+(s===1?'Đạt':(s===2?'Lỗi':'Chưa test'));};
  document.getElementById('checkRow').appendChild(b);
});
</script>
</body>
</html>";
    }
}
