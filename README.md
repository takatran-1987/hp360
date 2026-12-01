# Tổng quan hệ thống · mã nguồn 3.0.0

HoangPhat360.Vn — Công cụ kiểm tra cấu hình & test phần cứng máy tính Windows.

## Cài đặt trên GitHub (không cần tên miền riêng)

1. Đẩy toàn bộ thư mục này (gồm cả `.github/workflows/release.yml`) lên nhánh `main` của repo `takatran-1987/hp360`.
2. Trên GitHub vào **Settings -> Pages** -> mục **Source** chọn **GitHub Actions**.
3. Đợi tab **Actions** chạy xong tích xanh (khoảng 1 phút). Link web tải app sẽ là:
   `https://takatran-1987.github.io/hp360`
4. Lệnh chạy nhanh trên PowerShell:
   ```powershell
   irm https://takatran-1987.github.io/hp360/go.ps1 | iex
   ```

## Chuyển các máy cũ ở cửa hàng & giữ lệnh Bitly cũ (làm 1 lần duy nhất)

1. Vào tab **Actions** trên GitHub -> mở lần chạy thành công mới nhất -> tải mục **windesk-release-files** (gồm `WinDesk.exe`, `WinDesk.sha256`, `Start-WinDesk.ps1`).
2. Upload đè 3 file đó lên site `chatgpt.site` cũ đúng 1 lần cuối.
3. Các máy cũ bấm **Cập nhật app** sẽ tự lên bản 3.0.0 và chuyển nguồn cập nhật sang GitHub. Lệnh cũ `irm https://bit.ly/testmay360 | iex` cũng tiếp tục hoạt động bình thường.
