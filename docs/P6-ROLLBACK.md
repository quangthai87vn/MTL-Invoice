# P6 · Sao lưu, phục hồi và quay lui

## Sao lưu nhất quán

Thao tác trong đúng thư mục Compose đang chạy, khi đã thông báo thời gian ngừng ghi. Lưu mã nguồn tương ứng, phiên bản image, biến môi trường, cấu hình proxy, override và mọi kho lịch sử gắn ngoài ở nơi bảo vệ riêng. Các phần này nằm ngoài tệp dump. Không sao chép tệp cơ sở dữ liệu khi PostgreSQL đang ghi.

```bash
umask 077
docker compose ps
docker compose images
sh deploy/backup.sh
```

Script dừng Web để chụp đồng bộ, sao lưu PostgreSQL, `/data` gồm kho XML và Excel lưu lâu dài, `/keys`, hai bí mật DB, định dạng và băm. Mặc định khởi động lại Web. Dùng `--keep-stopped` khi cần giữ dừng sau sao lưu. Không chạy tùy chọn này ngay trước `update.sh` vì script cập nhật cần Web đang chạy. Các báo cáo tải tạm trong `/tmp` sẽ phải tạo lại.

Ghi nhận thư mục thực tế sau dòng `Backup OK`. Định dạng P5 là `mtl-invoice-p3`, P6 là `mtl-invoice-p6`. Kiểm tra băm trước khi chuyển bản sao đến nơi lưu trữ mã hóa có giới hạn người truy cập. Bản sao gồm cả khóa giải mã, phải bảo vệ toàn bộ thư mục.

```bash
snap=/duong-dan-tuyet-doi/backups/YYYYMMDD-HHMMSS
(cd "$snap" && cat format && sha256sum -c SHA256SUMS)
```

## Phục hồi riêng

1. Chọn gói P6 tương ứng để phục hồi bản sao P6. Với quay lui P5, lấy gói P5 và bản sao ngay trước nâng cấp. Dùng tên dự án, thư mục mới và cổng còn trống. Không dùng lại volume hoặc `.local`. Chặn truy cập bên ngoài trong thời gian kiểm tra.
2. Chạy từ terminal có `snap` như trên. Dùng đúng `pkg` đã xác nhận băm. Trước khi tiếp tục phải xử lý mọi lỗi băm hoặc cảnh báo dự án đã có dữ liệu.

```bash
pkg=/duong-dan/goi-dung-phien-ban.tar.gz
mkdir "$HOME/mtl-invoice-recovery"
cd "$HOME/mtl-invoice-recovery"
umask 077
tar -xzf "$pkg"
printf '%s\n' COMPOSE_PROJECT_NAME=mtl-invoice-recovery MTL_TAG=recovery MTL_PORT=5296 MTL_SECURE_COOKIE=false > .env
sh deploy/restore.sh "$snap"
docker compose ps
curl -fsS http://127.0.0.1:5296/healthz
```

3. Phục hồi hủy phiên cũ, lời mời, mã khôi phục, liên kết báo cáo ngắn hạn và các lượt chưa xong. Cả lịch kho chung và lịch công ty đều dừng. Đăng nhập với tài khoản đã khôi phục và thiết bị MFA. Kiểm tra số lượng, phân công, băm XML, khóa, khả năng mở sổ, hai sheet, tổng tiền và trạng thái lịch sau khởi động lại.
4. Nếu quay lui sau khi đã có giao dịch mới trên P6, lập bản sao P6 và đối chiếu phát sinh từ mốc P5 trước khi chuyển lưu lượng. Phục hồi P5 chỉ có dữ liệu tới mốc sao lưu. Không chạy ứng dụng P5 trực tiếp trên lược đồ P6. Không chạy migration ngược để thay cho khôi phục.
5. Sau phê duyệt, dừng bộ đang phục vụ, áp dụng HTTPS và proxy phù hợp, chuyển lưu lượng tới dự án đã kiểm tra rồi mở lần lượt từng lịch cần thiết. Giữ nguyên dự án cũ ở trạng thái dừng để kiểm tra khi cần. Không dùng lệnh dọn volume trên hệ thống đang vận hành.
