# Tổng quan hệ thống · mã nguồn 3.0.0

HoangPhat360.Vn — Công cụ kiểm tra cấu hình & test phần cứng máy tính Windows.

## Điểm mới ở bản 3.0.0

- **Tự động build & phát hành trên GitHub Pages** (`https://test.hoangphat360.vn`) qua GitHub Actions, không cần tự build trên máy Windows.
- **Tab mới: Test phần cứng** dành cho kỹ thuật viên / bán hàng tại cửa hàng:
  - Test màn hình toàn màn hình (7 chế độ màu phát hiện điểm chết, hở sáng, ám màu).
  - Test bàn phím trực quan (bấm phím nào sáng xanh phím đó, đếm số phím đã kiểm tra).
  - Test loa tách kênh (Loa Trái / Loa Phải / Cả hai) tạo âm thanh trực tiếp không cần file ngoài.
  - Quét lỗi Driver (dấu chấm than vàng trong Device Manager) chỉ bằng 1 nút bấm.
  - Mở nhanh Camera & cài đặt Mic Windows.
  - Checklist Đạt/Lỗi từng hạng mục và **Xuất phiếu test máy (HTML/In PDF)** lưu thẳng ra Desktop.

## Cài đặt lần đầu trên GitHub & Tên miền

1. Đẩy toàn bộ thư mục này lên nhánh `main` của repo `takatran-1987/hp360`.
2. Trên GitHub vào **Settings -> Pages**:
   - Mục **Source** chọn **GitHub Actions**.
   - Mục **Custom domain** nhập `test.hoangphat360.vn` -> bấm **Save** -> tick **Enforce HTTPS**.
3. Trong trang quản trị DNS của `hoangphat360.vn`, tạo 1 bản ghi:
   - **Type:** `CNAME`
   - **Host / Name:** `test`
   - **Value / Target:** `takatran-1987.github.io`
4. Sau khi GitHub Actions chạy xong (khoảng 1 phút), mở thử `https://test.hoangphat360.vn` hoặc chạy PowerShell:
   ```powershell
   irm https://test.hoangphat360.vn/go.ps1 | iex
   ```

## Chuyển các máy cũ ở cửa hàng sang server mới (làm 1 lần duy nhất)

1. Vào tab **Actions** trên GitHub -> mở lần chạy thành công mới nhất -> tải mục **windesk-release-files** (gồm `WinDesk.exe`, `WinDesk.sha256`, `Start-WinDesk.ps1`).
2. Upload đè 3 file đó lên site `chatgpt.site` cũ đúng 1 lần cuối.
3. Các máy cũ bấm **Cập nhật app** sẽ kéo bản 3.0.0 về và từ đó về sau tự cập nhật trực tiếp từ `https://test.hoangphat360.vn`. Lệnh cũ `irm https://bit.ly/testmay360 | iex` cũng tự động lấy bản mới từ GitHub.
