# P6 · Quản trị MTL Invoice

Nhánh `codex/p6-system-admin` tách từ `codex/p5-acceptance` tại `250ac4a5f2ce68b8535f4c37a34c5f92bcccda62`. Phạm vi nghiệm thu gồm mã nguồn và Docker Desktop cục bộ. Xem [kiểm thử](P6-TEST-REPORT.md), [chuyển quyền](P6-MIGRATION.md), [Ubuntu](P6-DEPLOYMENT.md) và [khôi phục](P6-ROLLBACK.md).

## Quyền và phạm vi

| Tài khoản | Công ty | Nghiệp vụ | Quản lý tài khoản |
|---|---|---|---|
| Super Admin | Tất cả, kể cả công ty tạo sau | Tất cả, gồm IMAP, nhập, cách ly, kho cũ, Excel, nhật ký | Quản lý người khác, kể cả Super Admin khác. Giữ ít nhất một Super Admin có MFA hoạt động |
| Admin | Tất cả, kể cả khi chưa có phân công | Cùng nghiệp vụ và menu với Super Admin | Nhân viên và Admin khác. Không tác động Super Admin hay tự thay quyền |
| Kế toán | Theo từng phân công | Đối soát, xử lý thư, tải XML, xuất sổ được giao | Không |
| Chỉ xem | Theo từng phân công | Xem thông tin trong phạm vi cho phép | Không |

`Person.SystemRole` có ba giá trị `SuperAdmin`, `Admin` và `None`. Hai vai trò nghiệp vụ nằm trong `CompanyMember`. Một nhân viên có thể là Kế toán tại công ty X và Chỉ xem tại Y. Dữ liệu Admin công ty từ P5 vẫn giới hạn theo phân công cũ đến khi được duyệt chuyển. Quyền quản trị toàn hệ thống ưu tiên trước phân công. Người tạo phục vụ truy vết.

## Thao tác thường ngày

1. **Người dùng** có bốn tab và bộ tìm theo tên, email, vai trò. Mở **Quản lý** để xem phạm vi, tình trạng MFA, nhật ký và hành động được phép. Dòng Super Admin hiển thị **Được bảo vệ** khi Admin xem. Khóa tạm do đăng nhập sai được phân biệt với khóa quản trị.
2. **Thêm người dùng** cho phép mời Admin ngay cả khi chưa có công ty. Với nhân viên mới, chọn một hay nhiều công ty và vai trò. Chọn lý do, nhập mã xác thực sáu số của người đang quản trị. Chọn **Sao chép liên kết** rồi gửi riêng cho đúng người nhận. Người nhận mở liên kết để đặt mật khẩu. Nếu tài khoản đã tồn tại, họ đăng nhập trước để nhận phân công bổ sung. Xem [hướng dẫn xử lý lời mời đang chờ](P6-DEPLOYMENT.md#chuyển-lời-mời).
3. **Công ty → Thêm công ty** lưu tên, MST và email dự kiến. Có thể đóng tại đây. Người tiếp quản chọn **Tiếp tục**, thử IMAP TLS 993 bằng chính phiên của mình, nhập lại MST và lưu lịch. Bước ba mở danh sách nhân viên. Nút **Nhân viên** trên từng công ty mở lại được bước này. Ứng dụng kết nối hộp thư đã tồn tại. Địa chỉ đăng nhập và địa chỉ nhận hóa đơn là hai trường riêng.
4. **Cấu hình email** hiển thị địa chỉ hiện hành, địa chỉ đề xuất, thông tin kết nối và lần quét. Mở **Quản lý** để thử IMAP, đổi hộp thư, quét ngay, cấu hình lịch và xem lịch sử. Khi đổi địa chỉ, lịch sử hộp cũ vẫn truy vấn được. Tắt hộp thư tương ứng trong kho cũ trước khi chuyển. Kho cũ tra theo email nên có thể gồm XML khác MST. Dùng sổ công ty để đối chiếu.
5. **Hóa đơn đầu vào** giữ xuất theo bộ lọc qua mọi trang, theo công ty hoặc hộp thư. Tại **Công ty → Xuất nhiều công ty**, quản trị viên chọn 1–30 công ty. Hệ thống xuất lần lượt từng sổ, tách tiền tệ, bỏ qua đơn vị trống và trả ZIP. Giới hạn đóng gói khoảng 64 MiB. Các sổ có thời điểm đọc riêng, không cộng chéo tiền tệ. Nếu dữ liệu thay đổi trước khi xuất, tải lại và thử lại.
6. **Nhật ký hệ thống** lọc theo công ty, người, đích, ngày Việt Nam, nguồn, mã thao tác, kết quả. Dùng ID để phân biệt người trùng tên. Giá trị cũ/mới và lý do chỉ lấy từ các trường nghiệp vụ cho phép. Thiếu dữ liệu lịch sử được ghi là chưa xác định.

## Kiểm soát tại máy chủ

- `Security.Current` nạp lại phiên. Các thay đổi quản trị dùng khóa giao dịch PostgreSQL, kiểm tra lại người thực hiện, quyền, tài khoản đích và phiên bản dữ liệu. Phiên cũ trả 401, thiếu quyền trả 403, dữ liệu ngoài phạm vi thường trả 404, sửa đồng thời trả 409. Hãy tải lại trước khi xác nhận tiếp.
- Quyền quản trị yêu cầu MFA. Thao tác quyền nhạy cảm dùng `X-Confirm-Code` và lý do định sẵn `X-Reason`. Giao diện yêu cầu `issueLink: true` để nhận mã ngẫu nhiên 32 byte trong phản hồi khi tạo lời mời. Trình duyệt ghép địa chỉ đang truy cập với `/#invite=…` và xóa phần mã khỏi thanh địa chỉ khi mở. Hệ thống chỉ lưu bản băm SHA-256 và thời gian cấp. Danh sách và nhật ký không trả mã. Không gửi email tự động.
- Cấp liên kết cho lời mời đang chờ qua `POST /api/v2/admin/offers/{id}/link` hoặc `POST /api/v2/companies/{companyId}/invitations/{id}/link`. API kiểm tra phạm vi, MFA và `previousIssuedAt` lấy từ `deliveredAt` của dòng hiện hành. Cấp lại thay mã, giữ hạn gốc và trả 409 nếu một người khác vừa cấp. `POST /api/v2/invitations/preview` chỉ trả các cờ để chọn biểu mẫu. `POST /api/v2/invitations/accept` kiểm tra lại mã, email và quyền trước khi ghi nhận.
- Khóa, chuyển vai trò hoặc gỡ phân công vô hiệu hóa phiên, liên kết báo cáo, lời mời liên quan và lượt quét thủ công còn chờ. Hạ xuống nhân viên cần chọn lại các quyền cần giữ. Phiếu IMAP gắn phiên, người thử, công ty, phiên bản hồ sơ và kết nối trước, hiệu lực 5 phút.
- Worker kiểm tra phiên người yêu cầu khi nhận việc và khi xử lý thư. Quét tự động thuộc hộp thư. Kho cũ bỏ qua địa chỉ đang hoạt động trong sổ công ty. Dữ liệu đã tải xuống máy người dùng vẫn nằm trên máy đó.
- Xuất Excel kiểm tra băm XML và tổng số liệu, kiểm tra lại quyền trước khi phát hành. Khi tải, báo cáo bị ràng buộc với người tạo, thời hạn, công ty và băm. Giữ nguyên `app/InvoiceWorkbook.cs` và `app/InvoiceTemplate.xlsx`.

## Bản đồ thay đổi

| Nhóm | Tệp trong dự án |
|---|---|
| Vai trò, xác thực, quản trị | `web/Access/Database.cs`, `Security.cs`, `Accounts.cs`, `Governance.cs`, `Organizations.cs`, `Audit.cs` |
| Cơ sở dữ liệu | `web/Migrations/20261218034837_SystemGovernance.cs`, bản `.Designer.cs` và `InvoiceDbModelSnapshot.cs` |
| Quét và kho | `web/Intake/Models.cs`, `MailboxApi.cs`, `IntakeWorker.cs`, `Receiver.cs`, `web/Program.cs`, `web/Worker.cs` |
| Sổ công ty | `web/Books/BookApi.cs`, `Exports.cs`, `Tasks.cs` |
| Giao diện | `web/wwwroot/index.html`, `admin.js`, `admin.css`, `access.js`, `workspace.js`, `intake.js`, `books.js`, `legacy.html`, `app.js` |
| Kiểm thử | `integration/test.ps1`, `session.cjs`, `p1-check.cjs`, `p1-browser.cjs`, `p2-check.cjs`, `p3-check.cjs`, `p4-browser.cjs`, `p5-drill.cjs`, `p5.ps1`, `p6-check.cjs`, `p6-browser.cjs`, `p6-race.ps1`, `p6-bundle.py` |
| Vận hành | `README.md`, `compose.yaml`, `docs/DOCKER.md`, `docs/UBUNTU.md`, `deploy/backup.sh`, `restore.sh`, `package.ps1` và năm tài liệu `docs/P6-*.md` |
