#!/usr/bin/env bash
set -e

APP_DIR="$HOME/Desktop/HP360 Check.app"
rm -rf "$APP_DIR"
mkdir -p "$APP_DIR/Contents/MacOS" "$APP_DIR/Contents/Resources"

# Download & convert icon.png -> AppIcon.icns using built-in macOS tools
TMP_ICON="/tmp/hp360_icon.png"
ICONSET="/tmp/hp360.iconset"
rm -rf "$ICONSET"
if curl -fsSL "https://laptop.hoangphat360.vn/icon.png" -o "$TMP_ICON" 2>/dev/null; then
  mkdir -p "$ICONSET"
  sips -z 16 16     "$TMP_ICON" --out "$ICONSET/icon_16x16.png"      >/dev/null 2>&1 || true
  sips -z 32 32     "$TMP_ICON" --out "$ICONSET/icon_16x16@2x.png"   >/dev/null 2>&1 || true
  sips -z 32 32     "$TMP_ICON" --out "$ICONSET/icon_32x32.png"      >/dev/null 2>&1 || true
  sips -z 64 64     "$TMP_ICON" --out "$ICONSET/icon_32x32@2x.png"   >/dev/null 2>&1 || true
  sips -z 128 128   "$TMP_ICON" --out "$ICONSET/icon_128x128.png"    >/dev/null 2>&1 || true
  sips -z 256 256   "$TMP_ICON" --out "$ICONSET/icon_128x128@2x.png" >/dev/null 2>&1 || true
  sips -z 256 256   "$TMP_ICON" --out "$ICONSET/icon_256x256.png"    >/dev/null 2>&1 || true
  sips -z 512 512   "$TMP_ICON" --out "$ICONSET/icon_256x256@2x.png" >/dev/null 2>&1 || true
  sips -z 512 512   "$TMP_ICON" --out "$ICONSET/icon_512x512.png"    >/dev/null 2>&1 || true
  iconutil -c icns "$ICONSET" -o "$APP_DIR/Contents/Resources/AppIcon.icns" >/dev/null 2>&1 || true
  rm -rf "$ICONSET" "$TMP_ICON"
fi

cat > "$APP_DIR/Contents/Info.plist" <<'PLIST'
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>CFBundleExecutable</key>
  <string>run</string>
  <key>CFBundleIconFile</key>
  <string>AppIcon</string>
  <key>CFBundleIdentifier</key>
  <string>vn.hoangphat360.checkmac</string>
  <key>CFBundleName</key>
  <string>HP360 Check</string>
  <key>CFBundleVersion</key>
  <string>1.1</string>
  <key>CFBundlePackageType</key>
  <string>APPL</string>
</dict>
</plist>
PLIST

cat > "$APP_DIR/Contents/MacOS/run" <<'RUN'
#!/usr/bin/env bash
curl -sL https://laptop.hoangphat360.vn/mac.sh | tr -d '' | bash
RUN

chmod +x "$APP_DIR/Contents/MacOS/run"
touch "$APP_DIR"
echo ""
echo "====================================================="
echo "  DA CAI XONG: HP360 Check.app (co icon Hoang Phat 360)"
echo "  ngay tren Desktop! Nhap dup de quet MacBook ngay."
echo "====================================================="
open -R "$APP_DIR" 2>/dev/null || true
