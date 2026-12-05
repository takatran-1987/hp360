#!/usr/bin/env bash
set -u

echo "======================================================"
echo "  HOANGPHAT360.VN by Tran Quang Vu"
echo "  Dang quet MDM, Kernel Panic, Sac (W), iCloud & Pin..."
echo "======================================================"

HW=$(system_profiler SPHardwareDataType 2>/dev/null)
PWR=$(system_profiler SPPowerDataType 2>/dev/null)
DSP=$(system_profiler SPDisplaysDataType 2>/dev/null)
STO=$(system_profiler SPNVMeDataType SPSerialATADataType 2>/dev/null)

MODEL=$(echo "$HW" | awk -F': ' '/Model Name:/{print $2; exit}')
MODEL_ID=$(echo "$HW" | awk -F': ' '/Model Identifier:/{print $2; exit}')
CHIP=$(echo "$HW" | awk -F': ' '/Chip:|Processor Name:/{print $2; exit}')
CORES=$(echo "$HW" | awk -F': ' '/Total Number of Cores:/{print $2; exit}')
RAM=$(echo "$HW" | awk -F': ' '/Memory:/{print $2; exit}')
SERIAL=$(echo "$HW" | awk -F': ' '/Serial Number/{print $2; exit}')
ACT_LOCK=$(echo "$HW" | awk -F': ' '/Activation Lock Status:/{print $2; exit}')
OS_VER=$(sw_vers -productVersion 2>/dev/null)
OS_BUILD=$(sw_vers -buildVersion 2>/dev/null)

# 1. MDM & DEP check
ENROLL=$(profiles status -type enrollment 2>&1)
DEP_STATUS=$(echo "$ENROLL" | awk -F': ' '/Enrolled via DEP/{print $2; exit}')
MDM_STATUS=$(echo "$ENROLL" | awk -F': ' '/MDM enrollment/{print $2; exit}')

# 2. Bypass MDM check in /etc/hosts
HOSTS_BLOCK=$(grep -iE "deviceenrollment\.apple\.com|mdmenrollment\.apple\.com|iprofiles\.apple\.com|gdmf\.apple\.com|acmdm\.apple\.com" /etc/hosts 2>/dev/null | grep -v "^[[:space:]]*#" || true)

MDM_BADGE="SẠCH (Không MDM / DEP)"
MDM_CLASS="ok"
if echo "$DEP_STATUS $MDM_STATUS" | grep -qi "Yes"; then
  MDM_BADGE="CẢNH BÁO: CÓ MDM / DEP!"
  MDM_CLASS="bad"
fi
if [ -n "$HOSTS_BLOCK" ]; then
  MDM_BADGE="NGUY HIỂM: NGHI BYPASS MDM (/etc/hosts)!"
  MDM_CLASS="bad"
fi

# 3. Activation Lock
ICLOUD_BADGE="SẠCH (iCloud: Tắt)"
ICLOUD_CLASS="ok"
if echo "$ACT_LOCK" | grep -qi "Enabled"; then
  ICLOUD_BADGE="CẢNH BÁO: BẬT KHÓA ICLOUD!"
  ICLOUD_CLASS="bad"
elif [ -z "$ACT_LOCK" ]; then
  ICLOUD_BADGE="Chưa đọc được"
  ICLOUD_CLASS="warn"
fi

# 4. Kernel Panic logs
PANIC_COUNT=$(find /Library/Logs/DiagnosticReports -maxdepth 2 -iname "*panic*" 2>/dev/null | wc -l | tr -d ' ')
LATEST_PANIC=$(ls -t /Library/Logs/DiagnosticReports/*panic* 2>/dev/null | head -n 1 | xargs -r basename 2>/dev/null || true)
if [ "${PANIC_COUNT:-0}" -eq 0 ]; then
  PANIC_TEXT="Sạch (0 log Kernel Panic)"
  PANIC_CLASS="ok"
elif [ "$PANIC_COUNT" -le 2 ]; then
  PANIC_TEXT="Có $PANIC_COUNT log Kernel Panic (gần nhất: ${LATEST_PANIC:-N/A})"
  PANIC_CLASS="warn"
else
  PANIC_TEXT="CẢNH BÁO: $PANIC_COUNT lần Kernel Panic! (gần nhất: ${LATEST_PANIC:-N/A})"
  PANIC_CLASS="bad"
fi

# 5. Battery & Charger Wattage (W)
CYCLES=$(echo "$PWR" | awk -F': ' '/Cycle Count:/{print $2; exit}')
MAX_CAP=$(echo "$PWR" | awk -F': ' '/Maximum Capacity:/{print $2; exit}')
BAT_COND=$(echo "$PWR" | awk -F': ' '/Condition:/{print $2; exit}')
BAT_PCT=$(pmset -g batt 2>/dev/null | grep -Eo '[0-9]+%' | head -n 1)
AC_CONNECTED=$(echo "$PWR" | awk -F': ' '/Connected:/{print $2; exit}')
AC_WATT=$(echo "$PWR" | awk -F': ' '/Wattage \(W\):/{print $2; exit}')
if echo "$AC_CONNECTED" | grep -qi "Yes" && [ -n "$AC_WATT" ]; then
  CHARGER_VAL="${AC_WATT}W"
  CHARGER_TEXT="Đang cắm sạc · Công suất thực nhận: ${AC_WATT}W"
elif echo "$AC_CONNECTED" | grep -qi "Yes"; then
  CHARGER_VAL="Đang sạc"
  CHARGER_TEXT="Đang cắm sạc (không đọc được Watt)"
else
  CHARGER_VAL="Dùng pin"
  CHARGER_TEXT="Đang dùng pin (không cắm sạc)"
fi

BAT_CLASS="ok"
CAP_NUM=$(echo "$MAX_CAP" | tr -dc '0-9')
BAT_BAR="${CAP_NUM:-85}"
if [ -n "$CAP_NUM" ] && [ "$CAP_NUM" -lt 80 ]; then
  BAT_CLASS="bad"
elif [ -n "$CAP_NUM" ] && [ "$CAP_NUM" -lt 85 ]; then
  BAT_CLASS="warn"
fi

# 6. Storage & SMART
DISK_TOTAL=$(df -H / 2>/dev/null | awk 'NR==2{print $2}')
DISK_FREE_ONLY=$(df -H / 2>/dev/null | awk 'NR==2{print $4}')
DISK_PCT=$(df -H / 2>/dev/null | awk 'NR==2{gsub("%","",$5); print $5}')
DISK_FREE="Tổng ${DISK_TOTAL:-N/A} · Còn trống ${DISK_FREE_ONLY:-N/A} (${DISK_PCT:-0}% đã dùng)"
SMART_STATUS=$(echo "$STO" | awk -F': ' '/S\.M\.A\.R\.T\. status:/{print $2; exit}')
[ -z "$SMART_STATUS" ] && SMART_STATUS="Chưa đọc được"
SMART_CLASS="ok"
if echo "$SMART_STATUS" | grep -qiE "Fail|Error"; then SMART_CLASS="bad"; fi

# 7. GPU & Display
GPU=$(echo "$DSP" | awk -F': ' '/Chipset Model:/{print $2}' | paste -sd ' / ' -)
RES=$(echo "$DSP" | awk -F': ' '/Resolution:/{print $2; exit}')
TRUE_TONE=$(echo "$DSP" | awk -F': ' '/True Tone:/{print $2; exit}')

echo ""
echo "May:          $MODEL ($MODEL_ID)"
echo "Chip:         $CHIP ($CORES)"
echo "RAM:          $RAM"
echo "GPU:          $GPU"
echo "Serial:       $SERIAL"
echo "macOS:        $OS_VER (Build $OS_BUILD)"
echo "MDM/DEP:      $MDM_BADGE"
echo "iCloud:       $ICLOUD_BADGE"
echo "Kernel Panic: $PANIC_TEXT"
echo "Pin:          $BAT_PCT | Chu ky sac: ${CYCLES:-N/A} | Suc khoe: ${MAX_CAP:-N/A} | ${BAT_COND:-N/A}"
echo "Cu sac:       $CHARGER_TEXT"
echo "O cung:       $DISK_FREE | SMART: $SMART_STATUS"
echo "Man hinh:     $RES ${TRUE_TONE:+| True Tone: $TRUE_TONE}"
echo ""

OUT_FILE="$HOME/Desktop/Phieu-Test-MacBook-HP360-$(date +%Y%m%d-%H%M%S).html"
if [ ! -d "$HOME/Desktop" ]; then OUT_FILE="/tmp/Phieu-Test-MacBook-HP360.html"; fi

cat > "$OUT_FILE" <<EOF
<!doctype html>
<html lang="vi">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Phiếu Kiểm Định MacBook · HoangPhat360.Vn</title>
<link rel="preconnect" href="https://fonts.googleapis.com">
<link rel="preconnect" href="https://fonts.gstatic.com" crossorigin>
<link href="https://fonts.googleapis.com/css2?family=Be+Vietnam+Pro:wght@300;400;600;700;800&display=swap" rel="stylesheet">
<style>
:root{
  --bg:#020508;--glow1:rgba(12,175,200,.42);--glow2:rgba(10,96,120,.28);
  --accent:#22d3ee;--accent-bg:rgba(34,211,238,.22);--accent-glow:rgba(34,211,238,.45);
  --glass:rgba(255,255,255,.045);--glass-strong:rgba(255,255,255,.085);
  --border:rgba(255,255,255,.11);--text:#f5f8fc;--muted:rgba(220,232,245,.66);
}
body.theme-indigo{--glow1:rgba(108,82,230,.46);--glow2:rgba(48,74,196,.28);--accent:#9b87ff;--accent-bg:rgba(108,82,230,.32);--accent-glow:rgba(124,98,245,.5)}
body.theme-amber{--glow1:rgba(224,154,54,.40);--glow2:rgba(145,86,22,.24);--accent:#f5b95b;--accent-bg:rgba(224,154,54,.26);--accent-glow:rgba(245,185,91,.45)}
body.theme-light{--bg:#eef3fa;--glow1:rgba(115,175,255,.35);--glow2:rgba(180,210,255,.32);--accent:#2563eb;--accent-bg:rgba(37,99,235,.16);--accent-glow:rgba(37,99,235,.32);--glass:rgba(255,255,255,.74);--glass-strong:rgba(255,255,255,.94);--border:rgba(15,23,42,.10);--text:#0f172a;--muted:#475569}
*{box-sizing:border-box}
html,body{
  margin:0;min-height:100vh;color:var(--text);
  font:14px/1.55 "Be Vietnam Pro",-apple-system,BlinkMacSystemFont,"SF Pro Display",sans-serif;-webkit-font-smoothing:antialiased;font-variant-numeric:tabular-nums;
  background-color:#03060c;
  background-image:
    radial-gradient(ellipse 62% 24% at 32% 8%, rgba(16,178,198,.62), transparent 72%),
    radial-gradient(ellipse 52% 22% at 88% 18%, rgba(108,58,196,.52), transparent 70%),
    radial-gradient(ellipse 75% 32% at 45% 24%, rgba(24,78,176,.55), transparent 75%),
    linear-gradient(180deg, #071929 0%, #040914 48%, #020408 100%);
  background-attachment:fixed;
}
body.theme-light{background:linear-gradient(145deg,#f4f7fc 0%,#e8effa 100%)}
.shell{max-width:1200px;margin:0 auto;padding:28px 34px 48px}
.topbar{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:16px;margin-bottom:24px}
.clock-group{display:flex;align-items:center;gap:18px}
.clock{font-size:clamp(32px,4vw,44px);font-weight:300;letter-spacing:1px;line-height:1}
.vdiv{width:1px;height:36px;background:var(--border)}
.brand-top{font-size:12px;font-weight:600;letter-spacing:1.3px;text-transform:uppercase;opacity:.92}
.brand-date{font-size:12px;letter-spacing:.8px;color:var(--muted)}
.top-actions{display:flex;flex-wrap:wrap;align-items:center;gap:10px}
.pill-btn{
  display:inline-flex;align-items:center;gap:7px;height:38px;padding:0 16px;
  border-radius:999px;border:1px solid var(--border);background:var(--glass);
  backdrop-filter:blur(16px);-webkit-backdrop-filter:blur(16px);
  color:var(--text);font:600 13px/1 inherit;cursor:pointer;transition:.16s;
}
.pill-btn:hover{background:var(--glass-strong);border-color:var(--accent);box-shadow:0 0 18px var(--accent-glow)}
.pill-btn.accent{background:var(--accent-bg);border-color:var(--accent)}
.theme-dots{display:inline-flex;align-items:center;gap:7px;height:38px;padding:0 12px;border-radius:999px;border:1px solid var(--border);background:var(--glass);backdrop-filter:blur(16px)}
.tdot{width:15px;height:15px;border-radius:50%;border:2px solid rgba(255,255,255,.35);cursor:pointer;padding:0;transition:.15s}
.tdot:hover,.tdot.on{transform:scale(1.2);border-color:#fff}

.hero{display:flex;flex-wrap:wrap;align-items:center;gap:12px;margin-bottom:14px}
.hero-title{margin:0;font-size:clamp(28px,4vw,46px);font-weight:400;line-height:1.12;outline:none}
.badges{display:flex;flex-wrap:wrap;gap:8px;margin-bottom:22px}
.b{padding:6px 14px;border-radius:999px;font-size:12px;font-weight:700;letter-spacing:.4px}
.b.ok{background:rgba(29,185,107,.16);border:1px solid rgba(29,185,107,.55);color:#4ade80}
.b.warn{background:rgba(217,144,24,.18);border:1px solid rgba(217,144,24,.55);color:#fbbf24}
.b.bad{background:rgba(224,68,82,.20);border:1px solid rgba(224,68,82,.65);color:#f87171}
body.theme-light .b.ok{color:#15803d}body.theme-light .b.warn{color:#b45309}body.theme-light .b.bad{color:#b91c1c}

.grid-6{display:grid;grid-template-columns:repeat(3,1fr);gap:16px;margin-bottom:20px}
.gcard{
  position:relative;overflow:hidden;border-radius:18px;padding:18px 20px;min-height:164px;
  display:flex;flex-direction:column;justify-content:space-between;color:#fff;
  border:1px solid rgba(255,255,255,.22);backdrop-filter:blur(20px);-webkit-backdrop-filter:blur(20px);
  box-shadow:inset 0 1.5px 0 rgba(255,255,255,.38), 0 12px 30px rgba(0,0,0,.4);
}
.gcard::before{
  content:"";position:absolute;inset:0 0 auto 0;height:55%;pointer-events:none;
  background:linear-gradient(180deg,rgba(255,255,255,.20) 0%,rgba(255,255,255,.04) 55%,transparent 100%);
  border-radius:18px 18px 50% 50% / 18px 18px 22px 22px;
}
.gcard.c-violet{background:linear-gradient(180deg,rgba(72,62,102,.52),rgba(36,24,72,.80) 52%,rgba(139,76,246,.88));border-color:rgba(182,148,255,.45)}
.gcard.c-blue{background:linear-gradient(180deg,rgba(56,76,112,.52),rgba(20,38,84,.80) 52%,rgba(45,108,238,.88));border-color:rgba(130,178,255,.45)}
.gcard.c-teal{background:linear-gradient(180deg,rgba(58,86,98,.52),rgba(16,52,68,.80) 52%,rgba(14,165,192,.88));border-color:rgba(103,232,249,.42)}
.gcard.c-coral{background:linear-gradient(180deg,rgba(96,64,78,.52),rgba(62,24,42,.80) 52%,rgba(225,74,106,.88));border-color:rgba(253,164,175,.45)}
.gcard.c-disney{background:linear-gradient(180deg,rgba(112,136,150,.58),rgba(16,96,124,.84) 50%,rgba(20,218,232,.92));border-color:rgba(135,246,255,.72);box-shadow:inset 0 1.5px 0 rgba(255,255,255,.6),0 0 32px rgba(20,218,232,.38)}
.gcard.c-emerald{background:linear-gradient(180deg,rgba(54,84,74,.52),rgba(16,52,42,.80) 52%,rgba(22,176,112,.88));border-color:rgba(110,231,183,.45)}
.gcard-head,.gcard-mid,.gcard-sub,.bar{position:relative;z-index:1}
.gcard-head{display:flex;justify-content:space-between;align-items:center;gap:8px}
.gcard-cap{font-size:18px;font-weight:800;letter-spacing:.7px;color:#fff;text-shadow:0 2px 10px rgba(0,0,0,.3)}
.gcard-tag{font-size:11.5px;font-weight:700;color:#fff;background:rgba(0,0,0,.22);padding:3px 9px;border-radius:999px}
.gcard-mid{display:flex;justify-content:space-between;align-items:center;gap:10px;margin:8px 0 4px}
.gcard-val{font-size:clamp(20px,2.1vw,28px);font-weight:700;line-height:1.2;color:#fff;word-break:break-word}
.gcard-sub{font-size:12.5px;color:rgba(245,250,255,.88);line-height:1.42}
.bar{height:6px;border-radius:999px;background:rgba(0,0,0,.28);overflow:hidden;margin:8px 0 6px}
.bar-fill{height:100%;border-radius:999px;background:#fff;box-shadow:0 0 8px rgba(255,255,255,.7)}

.box{
  background:var(--glass);border:1px solid var(--border);border-radius:16px;
  padding:18px 22px;backdrop-filter:blur(18px);-webkit-backdrop-filter:blur(18px);margin-bottom:16px;
}
table{width:100%;border-collapse:collapse}
th,td{text-align:left;padding:9px 10px;border-bottom:1px solid var(--border);font-size:13.5px}
th{width:220px;color:var(--muted);font-weight:600}
tr:last-child th,tr:last-child td{border-bottom:0}
.footer{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:14px;font-size:12.5px;color:var(--muted)}
.qr{width:70px;height:70px;border-radius:8px;background:#fff;padding:4px;flex-shrink:0}

.zoom-bar{display:none;align-items:center;gap:4px;height:38px;padding:0 6px;border-radius:999px;border:1px solid var(--border);background:var(--glass);backdrop-filter:blur(16px)}
.zbtn{border:0;background:transparent;color:var(--text);font:700 13px/1 inherit;padding:6px 10px;border-radius:999px;cursor:pointer}
.zbtn:hover{background:var(--glass-strong)}
body.showcase-mode .zoom-bar{display:inline-flex}
body.showcase-mode .below-fold{display:none}
body.showcase-mode .shell{min-height:100vh;display:flex;flex-direction:column;justify-content:center}
@media (max-width:920px){.grid-6{grid-template-columns:repeat(2,1fr)}.shell{padding:18px 16px}}
@media (max-width:600px){.grid-6{grid-template-columns:1fr}}
@media print{body{background:#fff!important;color:#111!important}.top-actions{display:none}.gcard,.box{background:#fff;border:1px solid #cbd5e1;backdrop-filter:none}th,.gcard-cap,.gcard-sub,.footer{color:#444!important}}
</style>
</head>
<body>
<div class="shell">
  <header class="topbar">
    <div class="clock-group">
      <div class="clock">$(date "+%H:%M")</div>
      <div class="vdiv"></div>
      <div>
        <div class="brand-top">HOANGPHAT360.VN by TRẦN QUANG VŨ</div>
        <div class="brand-date">PHIẾU KIỂM ĐỊNH MACBOOK · $(date "+%d/%m/%Y") · macOS ${OS_VER}</div>
      </div>
    </div>
    <div class="top-actions">
      <div class="theme-dots" title="Đổi màu ánh sáng nền">
        <button class="tdot on" data-theme="" style="background:#22d3ee"></button>
        <button class="tdot" data-theme="theme-indigo" style="background:#8b5cf6"></button>
        <button class="tdot" data-theme="theme-amber" style="background:#f59e0b"></button>
        <button class="tdot" data-theme="theme-light" style="background:#e2e8f0"></button>
      </div>
      <div class="zoom-bar" title="Phóng to / Thu nhỏ (+ / - / 0)"><button class="zbtn" onclick="stepZoom(-0.1)">−</button><button class="zbtn" id="zoomLbl" onclick="setZoom(1)">100%</button><button class="zbtn" onclick="stepZoom(0.1)">+</button></div>
      <button class="pill-btn" id="showcaseBtn" onclick="toggleShowcase()">Trình chiếu</button>
      <button class="pill-btn accent" onclick="copySalesPost(this)">Copy báo giá Zalo</button>
      <button class="pill-btn" onclick="window.print()">In / Lưu PDF</button>
    </div>
  </header>

  <div class="hero">
    <h1 class="hero-title" contenteditable="true" title="Bấm để sửa tên máy hoặc thêm giá bán khi quay clip">${MODEL:-MacBook} · ${CHIP:-Apple Silicon}</h1>
  </div>

  <div class="badges">
    <span class="b ${MDM_CLASS}">MDM / DEP: ${MDM_BADGE}</span>
    <span class="b ${ICLOUD_CLASS}">iCloud: ${ICLOUD_BADGE}</span>
    <span class="b ${PANIC_CLASS}">Kernel Panic: ${PANIC_COUNT:-0} lần</span>
    <span class="b ${BAT_CLASS}">Pin: ${MAX_CAP:-N/A} · ${CYCLES:-N/A} lần sạc</span>
    <span class="b ${SMART_CLASS}">SSD SMART: ${SMART_STATUS}</span>
  </div>

  <div class="grid-6">
    <div class="gcard c-violet">
      <div class="gcard-head"><span class="gcard-cap">CPU</span><span class="gcard-tag">${MODEL_ID:-MacBook}</span></div>
      <div class="gcard-mid"><div class="gcard-val">${CHIP:-N/A}</div></div>
      <div><div class="bar"><div class="bar-fill" style="width:100%"></div></div><div class="gcard-sub">${CORES:-N/A} · macOS ${OS_VER} (${OS_BUILD})</div></div>
    </div>

    <div class="gcard c-blue">
      <div class="gcard-head"><span class="gcard-cap">RAM</span><span class="gcard-tag">Serial: ${SERIAL:-N/A}</span></div>
      <div class="gcard-mid"><div class="gcard-val">${RAM:-N/A}</div></div>
      <div><div class="bar"><div class="bar-fill" style="width:85%"></div></div><div class="gcard-sub">Bộ nhớ hợp nhất / Hệ thống · ${MODEL:-MacBook}</div></div>
    </div>

    <div class="gcard c-teal">
      <div class="gcard-head"><span class="gcard-cap">Ổ CỨNG</span><span class="gcard-tag">SMART: ${SMART_STATUS}</span></div>
      <div class="gcard-mid"><div class="gcard-val">${DISK_TOTAL:-N/A}</div></div>
      <div><div class="bar"><div class="bar-fill" style="width:${DISK_PCT:-30}%"></div></div><div class="gcard-sub">Còn trống: ${DISK_FREE_ONLY:-N/A} (${DISK_PCT:-0}% đã dùng)</div></div>
    </div>

    <div class="gcard c-coral">
      <div class="gcard-head"><span class="gcard-cap">MÀN HÌNH</span><span class="gcard-tag">${TRUE_TONE:+True Tone: $TRUE_TONE}</span></div>
      <div class="gcard-mid"><div class="gcard-val">${RES:-Retina}</div></div>
      <div><div class="bar"><div class="bar-fill" style="width:100%"></div></div><div class="gcard-sub">Kiểm tra điểm chết &amp; bàn phím tại laptop.hoangphat360.vn</div></div>
    </div>

    <div class="gcard c-disney">
      <div class="gcard-head"><span class="gcard-cap">PIN</span><span class="gcard-tag">${BAT_COND:-Normal} · ${CHARGER_VAL}</span></div>
      <div class="gcard-mid"><div class="gcard-val">${MAX_CAP:-N/A}</div></div>
      <div><div class="bar"><div class="bar-fill" style="width:${BAT_BAR}%"></div></div><div class="gcard-sub">Số lần sạc: <strong>${CYCLES:-N/A}</strong> · Hiện tại: ${BAT_PCT:-N/A} · ${CHARGER_TEXT}</div></div>
    </div>

    <div class="gcard c-emerald">
      <div class="gcard-head"><span class="gcard-cap">GPU</span><span class="gcard-tag">Đồ họa</span></div>
      <div class="gcard-mid"><div class="gcard-val">${GPU:-N/A}</div></div>
      <div><div class="bar"><div class="bar-fill" style="width:100%"></div></div><div class="gcard-sub">Chip đồ họa tích hợp / rời · Metal hỗ trợ đầy đủ</div></div>
    </div>
  </div>

  <div class="below-fold">
    <div class="box">
      <table>
        <tr><th>Kiểm tra MDM / DEP</th><td>DEP: ${DEP_STATUS:-N/A} · MDM: ${MDM_STATUS:-N/A}</td></tr>
        <tr><th>Soi Bypass (/etc/hosts)</th><td>${HOSTS_BLOCK:-Sạch — không có dòng chặn máy chủ MDM Apple}</td></tr>
        <tr><th>Activation Lock (iCloud)</th><td>${ACT_LOCK:-N/A}</td></tr>
        <tr><th>Lịch sử Kernel Panic</th><td>${PANIC_TEXT}</td></tr>
        <tr><th>Serial Number</th><td><strong>${SERIAL:-N/A}</strong></td></tr>
      </table>
    </div>

    <div class="box footer">
      <div>
        <strong style="color:var(--accent)">HOÀNG PHÁT 360 · Tổng đài: 1900.2018 · Website: hoangphat360.vn</strong><br>
        CN1: 358–360 Trần Hưng Đạo, P.2, Q.5 (0707.62.1818) &nbsp;|&nbsp; CN2: 114 Tôn Thất Tùng, P. Bến Thành, Q.1 (0707.67.1818)<br>
        CN3: 485A Nguyễn Thị Thập, P. Tân Hưng, Q.7 (0907.610.620) · Hỗ trợ bảo hành 13:00–21:00
      </div>
      <img class="qr" alt="QR HoangPhat360" src="https://api.qrserver.com/v1/create-qr-code/?size=150x150&amp;data=https://hoangphat360.vn">
    </div>
  </div>
</div>

<script>
document.querySelectorAll('.tdot').forEach(btn => {
  btn.onclick = () => {
    document.body.classList.remove('theme-indigo', 'theme-amber', 'theme-light');
    if (btn.dataset.theme) document.body.classList.add(btn.dataset.theme);
    document.querySelectorAll('.tdot').forEach(b => b.classList.remove('on'));
    btn.classList.add('on');
  };
});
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
  const on = document.body.classList.toggle('showcase-mode');
  document.getElementById('showcaseBtn').textContent = on ? 'Thoát (Esc)' : 'Trình chiếu';
  if (on && document.documentElement.requestFullscreen) document.documentElement.requestFullscreen().catch(() => {});
  else { setZoom(1); if (document.fullscreenElement && document.exitFullscreen) document.exitFullscreen().catch(() => {}); }
}
window.addEventListener('keydown', e => {
  if (document.body.classList.contains('showcase-mode')) { if (e.key === 'Escape') toggleShowcase(); else if (e.key === '+' || e.key === '=') { e.preventDefault(); stepZoom(0.1); } else if (e.key === '-') { e.preventDefault(); stepZoom(-0.1); } else if (e.key === '0') { e.preventDefault(); setZoom(1); } }
});
function copySalesPost(btn){
  const text = [
    "💻 ${MODEL:-MacBook} (${MODEL_ID:-})",
    "• Chip: ${CHIP:-N/A} (${CORES:-N/A})",
    "• RAM: ${RAM:-N/A} | Ổ cứng: ${DISK_FREE:-N/A}",
    "• Màn hình: ${RES:-N/A}${TRUE_TONE:+ · True Tone: $TRUE_TONE}",
    "• Pin: ${MAX_CAP:-N/A} (${CYCLES:-N/A} lần sạc) · ${BAT_COND:-N/A}",
    "• Tình trạng: MDM ${MDM_BADGE} · iCloud ${ICLOUD_BADGE} · Kernel Panic: ${PANIC_COUNT:-0} lần",
    "• Serial: ${SERIAL:-N/A}",
    "———————————————",
    "🏪 HOÀNG PHÁT 360 · Tổng đài: 1900.2018 · hoangphat360.vn",
    "📍 CN1: 358–360 Trần Hưng Đạo, Q.5 (0707.62.1818)",
    "📍 CN2: 114 Tôn Thất Tùng, Q.1 (0707.67.1818)",
    "📍 CN3: 485A Nguyễn Thị Thập, Q.7 (0907.610.620)"
  ].join("\\n");
  navigator.clipboard.writeText(text).then(() => {
    btn.textContent = "Đã copy! Dán vào Zalo ngay";
    setTimeout(() => btn.textContent = "Copy báo giá Zalo", 2200);
  });
}
</script>
</body>
</html>
EOF

echo "Da luu phieu kiem dinh MacBook OLED: $OUT_FILE"
open "$OUT_FILE" 2>/dev/null || true
