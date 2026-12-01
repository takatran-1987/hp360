#!/usr/bin/env bash
set -u

echo "=================================================="
echo "  HOANGPHAT360.VN by Tran Quang Vu"
echo "  Dang quet phan cung, MDM, iCloud & Pin MacBook..."
echo "=================================================="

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
PROFILES_OUT=$(profiles list 2>&1)

# 2. Bypass MDM check in /etc/hosts
HOSTS_BLOCK=$(grep -iE "deviceenrollment\.apple\.com|mdmenrollment\.apple\.com|iprofiles\.apple\.com|gdmf\.apple\.com|acmdm\.apple\.com" /etc/hosts 2>/dev/null | grep -v "^[[:space:]]*#" || true)

MDM_BADGE="SACH (Khong MDM / DEP)"
MDM_CLASS="ok"
if echo "$DEP_STATUS $MDM_STATUS" | grep -qi "Yes"; then
  MDM_BADGE="CANH BAO: CO MDM / DEP!"
  MDM_CLASS="bad"
fi
if [ -n "$HOSTS_BLOCK" ]; then
  MDM_BADGE="NGUY HIEM: PHAT HIEN CHAN APPLE TRONG /etc/hosts (NGHI BYPASS MDM)!"
  MDM_CLASS="bad"
fi

# 3. Activation Lock
ICLOUD_BADGE="SACH (Activation Lock: Disabled)"
ICLOUD_CLASS="ok"
if echo "$ACT_LOCK" | grep -qi "Enabled"; then
  ICLOUD_BADGE="CANH BAO: DANG BAT KHOA ICLOUD (Enabled)!"
  ICLOUD_CLASS="bad"
elif [ -z "$ACT_LOCK" ]; then
  ICLOUD_BADGE="Khong ho tro / Chua doc duoc"
  ICLOUD_CLASS="warn"
fi

# 4. Battery
CYCLES=$(echo "$PWR" | awk -F': ' '/Cycle Count:/{print $2; exit}')
MAX_CAP=$(echo "$PWR" | awk -F': ' '/Maximum Capacity:/{print $2; exit}')
BAT_COND=$(echo "$PWR" | awk -F': ' '/Condition:/{print $2; exit}')
BAT_PCT=$(pmset -g batt 2>/dev/null | grep -Eo '[0-9]+%' | head -n 1)
BAT_CLASS="ok"
CAP_NUM=$(echo "$MAX_CAP" | tr -dc '0-9')
if [ -n "$CAP_NUM" ] && [ "$CAP_NUM" -lt 80 ]; then
  BAT_CLASS="bad"
elif [ -n "$CAP_NUM" ] && [ "$CAP_NUM" -lt 85 ]; then
  BAT_CLASS="warn"
fi

# 5. Storage & SMART
DISK_FREE=$(df -H / 2>/dev/null | awk 'NR==2{print "Tong " $2 " · Con trong " $4 " (" $5 " da dung)"}')
SMART_STATUS=$(echo "$STO" | awk -F': ' '/S\.M\.A\.R\.T\. status:/{print $2; exit}')
[ -z "$SMART_STATUS" ] && SMART_STATUS="Chua doc duoc"
SMART_CLASS="ok"
if echo "$SMART_STATUS" | grep -qiE "Fail|Error"; then SMART_CLASS="bad"; fi

# 6. GPU & Display
GPU=$(echo "$DSP" | awk -F': ' '/Chipset Model:/{print $2}' | paste -sd ' / ' -)
RES=$(echo "$DSP" | awk -F': ' '/Resolution:/{print $2; exit}')
TRUE_TONE=$(echo "$DSP" | awk -F': ' '/True Tone:/{print $2; exit}')

echo ""
echo "May:       $MODEL ($MODEL_ID)"
echo "Chip:      $CHIP ($CORES)"
echo "RAM:       $RAM"
echo "GPU:       $GPU"
echo "Serial:    $SERIAL"
echo "macOS:     $OS_VER (Build $OS_BUILD)"
echo "MDM/DEP:   $MDM_BADGE"
echo "iCloud:    $ICLOUD_BADGE"
echo "Pin:       $BAT_PCT | Chu ky sac: ${CYCLES:-N/A} | Suc khoe: ${MAX_CAP:-N/A} | Tinh trang: ${BAT_COND:-N/A}"
echo "O cung:    $DISK_FREE | SMART: $SMART_STATUS"
echo "Man hinh:  $RES ${TRUE_TONE:+| True Tone: $TRUE_TONE}"
echo ""

OUT_FILE="$HOME/Desktop/Phieu-Test-MacBook-HP360-$(date +%Y%m%d-%H%M%S).html"
if [ ! -d "$HOME/Desktop" ]; then OUT_FILE="/tmp/Phieu-Test-MacBook-HP360.html"; fi

cat > "$OUT_FILE" <<EOF
<!doctype html><html lang="vi"><head><meta charset="utf-8"><title>Phiếu Kiểm Định MacBook · HoangPhat360.Vn</title>
<style>
*{box-sizing:border-box}body{margin:0;padding:24px;background:#0f111a;color:#f5f6fc;font:14px/1.6 -apple-system,BlinkMacSystemFont,"Segoe UI",sans-serif}
.sheet{max-width:820px;margin:0 auto;background:#1c1f2c;border:1px solid #2e344d;border-top:5px solid #5940c2;border-radius:14px;padding:26px 30px}
.top{display:flex;justify-content:space-between;align-items:flex-start;gap:12px;border-bottom:1px solid #2e344d;padding-bottom:14px;margin-bottom:18px}
.brand{color:#a89bff;font-weight:700;font-size:13px}h1{margin:4px 0 0;font-size:22px}.meta{color:#bac1d6;font-size:13px;text-align:right}
.badges{display:flex;flex-wrap:wrap;gap:8px;margin-bottom:18px}.b{padding:6px 12px;border-radius:8px;font-weight:700;font-size:13px;color:#fff}
.ok{background:#188048}.warn{background:#a67012}.bad{background:#b42c36}
table{width:100%;border-collapse:collapse}th,td{text-align:left;padding:10px 12px;border-bottom:1px solid #2a3046}
th{width:210px;color:#bac1d6;font-weight:600}pre{background:#0f111a;border:1px solid #2a3046;border-radius:8px;padding:12px;white-space:pre-wrap;font-size:12.5px;color:#cbd5e1}
.btn{margin-top:16px;background:#5940c2;color:#fff;border:0;padding:10px 18px;border-radius:8px;font-weight:700;cursor:pointer}
@media print{body{background:#fff;color:#111}.sheet{background:#fff;border:1px solid #ccc}th{color:#444}pre{background:#f5f7fb;color:#111}.btn{display:none}}
</style></head><body><div class="sheet">
<div class="top"><div><div class="brand">HOANGPHAT360.VN by Trần Quang Vũ</div><h1>Phiếu Kiểm Định MacBook</h1><div style="color:#bac1d6;margin-top:4px">${MODEL:-MacBook} (${MODEL_ID:-N/A})</div></div>
<div class="meta">Ngày test: $(date "+%d/%m/%Y %H:%M")<br>macOS ${OS_VER} (${OS_BUILD})</div></div>
<div class="badges">
  <span class="b ${MDM_CLASS}">MDM / DEP: ${MDM_BADGE}</span>
  <span class="b ${ICLOUD_CLASS}">iCloud: ${ICLOUD_BADGE}</span>
  <span class="b ${BAT_CLASS}">Pin: ${MAX_CAP:-N/A} (${CYCLES:-N/A} lần sạc)</span>
  <span class="b ${SMART_CLASS}">SSD SMART: ${SMART_STATUS}</span>
</div>
<table>
  <tr><th>Model / Mã máy</th><td>${MODEL:-N/A} (${MODEL_ID:-N/A})</td></tr>
  <tr><th>Serial Number</th><td><strong>${SERIAL:-N/A}</strong></td></tr>
  <tr><th>Chip / CPU</th><td>${CHIP:-N/A} (${CORES:-N/A})</td></tr>
  <tr><th>RAM</th><td>${RAM:-N/A}</td></tr>
  <tr><th>GPU</th><td>${GPU:-N/A}</td></tr>
  <tr><th>Màn hình</th><td>${RES:-N/A} ${TRUE_TONE:+· True Tone: $TRUE_TONE}</td></tr>
  <tr><th>Pin &amp; Chu kỳ sạc</th><td>Hiện tại: ${BAT_PCT:-N/A} · Sức khỏe: <strong>${MAX_CAP:-N/A}</strong> · Số lần sạc: <strong>${CYCLES:-N/A}</strong> · Tình trạng: ${BAT_COND:-N/A}</td></tr>
  <tr><th>Ổ cứng &amp; SMART</th><td>${DISK_FREE:-N/A} · SMART: <strong>${SMART_STATUS}</strong></td></tr>
  <tr><th>Kiểm tra MDM / DEP</th><td>DEP: ${DEP_STATUS:-N/A} · MDM: ${MDM_STATUS:-N/A}</td></tr>
  <tr><th>Soi Bypass (/etc/hosts)</th><td>${HOSTS_BLOCK:-Sạch — không có dòng chặn máy chủ MDM Apple}</td></tr>
  <tr><th>Activation Lock (iCloud)</th><td>${ACT_LOCK:-N/A}</td></tr>
</table>
<button class="btn" onclick="window.print()">In phiếu / Lưu PDF</button>
</div></body></html>
EOF

echo "Da luu phieu kiem dinh MacBook: $OUT_FILE"
open "$OUT_FILE" 2>/dev/null || true
