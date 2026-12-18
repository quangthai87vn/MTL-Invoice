# P6 · Chuyển dữ liệu và quyền quản trị

## Trước khi nâng cấp

Xác nhận đang chạy đúng P5 và đúng dự án Compose, còn tài khoản Super Admin hoạt động với MFA. Lưu riêng mã P5, cấu hình triển khai và bản sao theo [quy trình sao lưu](P6-ROLLBACK.md). Không dùng bản sao dữ liệu thật để chạy các bài test giả lập. Kiểm tra hộp thư đang được cả hai lịch sử dụng.

Chạy câu lệnh sau trước và sau nâng cấp khi tác vụ đã dừng. Đối chiếu thêm băm từng XML, số hóa đơn, số dòng và tổng tiền theo MST, kỳ, loại tiền. So sánh trước khi mở lại nhập dữ liệu.

```bash
docker compose exec -T db psql -U postgres -d invoice -c '
SELECT (SELECT count(*) FROM "AspNetUsers") users_count,
       (SELECT count(*) FROM "Members") assignments,
       (SELECT count(*) FROM "Companies") companies,
       (SELECT count(*) FROM "Documents") documents,
       (SELECT count(*) FROM "Mailboxes") mailboxes,
       (SELECT count(*) FROM "Invoices") invoices,
       (SELECT count(*) FROM "InvoiceItems") lines'
```

## Tác động migration

`20261218034837_SystemGovernance` chạy khi Web khởi động. Có thể chạy lại `docker compose exec -T web dotnet MTLInvoice.Web.dll --migrate` để kiểm tra tính lặp. Cờ Super Admin được chép và kiểm tra trước khi bỏ cột cũ. Cơ sở dữ liệu giới hạn ba giá trị quyền hệ thống. Mọi Admin công ty vẫn là người có phân công giới hạn. Lời mời Admin kiểu cũ bị đóng. Phiên cũ bị thu hồi, liên kết báo cáo cũ hết hạn, yêu cầu quét thủ công chưa hoàn tất bị hủy. Các lịch theo hộp thư, phân công và hóa đơn được giữ. Tệp Excel đã lưu trong kho vẫn nguyên vẹn. Dữ liệu truy vết thiếu nguồn tin cậy được để trống.

## Duyệt từng Admin cũ

1. Trên máy chủ, liệt kê ứng viên bằng lệnh bên dưới. Kiểm tra từng `UserId`, email, trạng thái, công ty và MST đang phụ trách. Mỗi người có thể xuất hiện ở nhiều dòng.
2. Phê duyệt riêng những người được quản trị **tất cả công ty hiện tại và tương lai**, kể cả quản trị các Admin khác. Không tự động chọn toàn bộ danh sách. Thay chuỗi ID minh họa bằng GUID được duyệt.
3. Đọc lại danh sách, kiểm tra nhật ký `--admin-convert` và cho người dùng đăng nhập lại với MFA. Chạy lại cùng ID đã chuyển sẽ không tạo thêm tài khoản hoặc phân công. Tài khoản bị khóa hoặc ID không đủ điều kiện làm lệnh thất bại.

```bash
docker compose exec -T web dotnet MTLInvoice.Web.dll --admin-preview
printf '%s\n' 'CONFIRM GUID_1 GUID_2' | docker compose exec -T web dotnet MTLInvoice.Web.dll --admin-convert
docker compose exec -T web dotnet MTLInvoice.Web.dll --admin-preview
```

Tài khoản chưa duyệt vẫn giữ phạm vi P5. Không tạo phân công Admin công ty mới. Muốn thu hẹp quyền đã cấp, dùng **Người dùng → Quản lý → Chuyển thành nhân viên** và chọn lại Kế toán hoặc Chỉ xem cho từng công ty. Không tự khôi phục quyền Admin cũ. Quay lui toàn bộ cần mã và bản sao đúng giai đoạn P5.
