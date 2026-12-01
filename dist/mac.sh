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
  font:14px/1.55 -apple-system,BlinkMacSystemFont,"SF Pro Display","Segoe UI",sans-serif;
  background-color:var(--bg);
  background-image:
    radial-gradient(ellipse 68% 58% at 86% -4%, var(--glow1), transparent 68%),
    radial-gradient(ellipse 55% 45% at 52% -12%, var(--glow2), transparent 65%);
  background-attachment:fixed;
}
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
  background:var(--glass);border:1px solid var(--border);border-radius:16px;
  padding:20px 22px;backdrop-filter:blur(18px);-webkit-backdrop-filter:blur(18px);
  display:flex;flex-direction:column;justify-content:space-between;min-height:152px;
}
.gcard-head{display:flex;justify-content:space-between;align-items:center;gap:8px}
.gcard-cap{font-size:13px;font-weight:600;color:var(--muted)}
.gcard-tag{font-size:11.5px;font-weight:700;color:var(--accent)}
.gcard-val{font-size:clamp(20px,2.2vw,28px);font-weight:600;line-height:1.22;margin:8px 0 4px;word-break:break-word}
.gcard-sub{font-size:12.5px;color:var(--muted);line-height:1.45}
.bar{height:6px;border-radius:999px;background:rgba(128,145,175,.22);overflow:hidden;margin:10px 0 6px}
.bar-fill{height:100%;border-radius:999px;background:linear-gradient(90deg,var(--accent),#60a5fa)}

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
    <div class="gcard">
      <div class="gcard-head"><span class="gcard-cap">Chip / CPU</span><span class="gcard-tag">${MODEL_ID:-MacBook}</span></div>
      <div class="gcard-val">${CHIP:-N/A}</div>
      <div class="bar"><div class="bar-fill" style="width:100%"></div></div>
      <div class="gcard-sub">${CORES:-N/A} · macOS ${OS_VER} (${OS_BUILD})</div>
    </div>

    <div class="gcard">
      <div class="gcard-head"><span class="gcard-cap">Bộ nhớ RAM</span><span class="gcard-tag">Serial: ${SERIAL:-N/A}</span></div>
      <div class="gcard-val">${RAM:-N/A}</div>
      <div class="bar"><div class="bar-fill" style="width:85%"></div></div>
      <div class="gcard-sub">GPU: ${GPU:-N/A}</div>
    </div>

    <div class="gcard">
      <div class="gcard-head"><span class="gcard-cap">Pin &amp; Chu kỳ sạc</span><span class="gcard-tag">${BAT_COND:-Normal}</span></div>
      <div class="gcard-val">${MAX_CAP:-N/A}</div>
      <div class="bar"><div class="bar-fill" style="width:${BAT_BAR}%"></div></div>
      <div class="gcard-sub">Số lần sạc: <strong>${CYCLES:-N/A}</strong> · Hiện tại: ${BAT_PCT:-N/A}</div>
    </div>

    <div class="gcard">
      <div class="gcard-head"><span class="gcard-cap">Ổ cứng SSD</span><span class="gcard-tag">SMART: ${SMART_STATUS}</span></div>
      <div class="gcard-val">${DISK_TOTAL:-N/A}</div>
      <div class="bar"><div class="bar-fill" style="width:${DISK_PCT:-30}%"></div></div>
      <div class="gcard-sub">Còn trống: ${DISK_FREE_ONLY:-N/A} (${DISK_PCT:-0}% đã dùng)</div>
    </div>

    <div class="gcard">
      <div class="gcard-head"><span class="gcard-cap">Củ sạc &amp; Nguồn</span><span class="gcard-tag">Type-C / MagSafe</span></div>
      <div class="gcard-val">${CHARGER_VAL}</div>
      <div class="bar"><div class="bar-fill" style="width:100%"></div></div>
      <div class="gcard-sub">${CHARGER_TEXT}</div>
    </div>

    <div class="gcard">
      <div class="gcard-head"><span class="gcard-cap">Màn hình</span><span class="gcard-tag">${TRUE_TONE:+True Tone: $TRUE_TONE}</span></div>
      <div class="gcard-val">${RES:-Retina}</div>
      <div class="bar"><div class="bar-fill" style="width:100%"></div></div>
      <div class="gcard-sub">Kiểm tra điểm chết &amp; bàn phím tại laptop.hoangphat360.vn</div>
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
function toggleShowcase(){
  const on = document.body.classList.toggle('showcase-mode');
  document.getElementById('showcaseBtn').textContent = on ? 'Thoát (Esc)' : 'Trình chiếu';
  if (on && document.documentElement.requestFullscreen) document.documentElement.requestFullscreen().catch(() => {});
  else if (!on && document.fullscreenElement && document.exitFullscreen) document.exitFullscreen().catch(() => {});
}
window.addEventListener('keydown', e => {
  if (e.key === 'Escape' && document.body.classList.contains('showcase-mode')) toggleShowcase();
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
