# P1 · Tài khoản, công ty và phân quyền

**Kế hoạch lập ở P0.** Xem [bản thử P1](P1.md) và [kiểm thử](PHAT-TRIEN.md). [Kết quả P0](P0.md) cho thấy việc lọc theo hộp thư chưa tách được dữ liệu. P1 cần đảm bảo tài khoản cá nhân không thể đọc kho dùng chung. Việc gắn từng hóa đơn với công ty và mở danh sách theo quyền thuộc P2–P3.

## Thứ tự thực hiện

| Bước | Phần việc | Điều kiện kiểm chứng |
|---|---|---|
| 1. Nền tảng dữ liệu | Giữ ASP.NET Core. Thêm PostgreSQL trên mạng Docker nội bộ, EF Core migrations, healthcheck, volume riêng, secret ngoài repo. Đưa mô-đun con, migration và lockfile vào Dockerfile, .dockerignore và danh sách package.ps1. | Dựng image và gói mới từ mã sạch. DB không công bố cổng. Khởi tạo DB trống và phục hồi thử cả DB, XML, khóa theo [kế hoạch dữ liệu](P0-DU-LIEU.md). |
| 2. Danh tính | ASP.NET Core Identity, email chuẩn hóa duy nhất, không tự đăng ký. CLI tạo Super Admin đầu tiên một lần, nhập bí mật qua kênh kín. Tách phiên Identity khỏi cookie cũ. HTTPS, Secure, HttpOnly, chống CSRF, giới hạn thử sai, xác thực bổ sung cho quản trị. | CLI không chạy lặp hoặc tạo trùng khi gọi đồng thời. Lỗi đăng nhập không tiết lộ tài khoản. Không còn lối đăng nhập bằng mật khẩu chung hoặc cookie phiên cũ, vẫn đọc được Vault. |
| 3. Phân vùng quyền | Company có ID bất biến, tên pháp lý, tên ngắn, MST chuỗi duy nhất, email dự kiến, trạng thái chờ kết nối. CompanyMember duy nhất theo (CompanyId,UserId), có vai trò, phiên bản và thời điểm gỡ. Super Admin là quyền hệ thống. | Kiểm tra người dùng đang hoạt động, phiên, quyền hiện tại và chủ sở hữu tài nguyên ở từng yêu cầu. Từ chối mặc định. Không coi email hoặc MST trùng là căn cứ nhận quyền. |
| 4. Chuyển tiếp an toàn | Khóa đồng thời toàn bộ [9 API cũ](P0.md) cho Super Admin bằng chính sách máy chủ, kể cả yêu cầu thiếu bộ lọc, XML biết trước hash và đường tải trực tiếp. Đóng đường cũ cấp phiên. | Đạt bộ kiểm thử chặn truy cập trực tiếp trước khi tạo tài khoản nhân viên. Giao diện nhân viên không gọi `/api/state` hay tải kho cũ. |
| 5. Vòng đời tài khoản | Lời mời một lần có hạn, xác nhận email, phục hồi mật khẩu, đổi mật khẩu, thu hồi phiên, khóa toàn hệ thống, hủy phân công theo công ty. Phân biệt khóa tạm và vô hiệu hóa. | Gỡ phân công A có hiệu lực ở yêu cầu kế tiếp, vẫn giữ B. Mất phiên hoặc bị khóa chặn mọi tab. Không thể xóa, khóa hoặc hạ quyền Super Admin cuối cùng, kể cả thao tác đồng thời. |
| 6. Giao diện và nhật ký | Đăng nhập, chọn công ty, quản lý hồ sơ, mời và gỡ thành viên, hiển thị quyền hiệu lực. AuditEvent ghi người thực hiện, công ty nếu có, đối tượng, kết quả, thời gian UTC. | Quản trị xem nhật ký trong phạm vi. Không có mật khẩu, liên kết kèm token, nội dung thư, mã tra cứu hay công ty khác. Giữ CSP của Web. Thử WPF, Docker và quay lui trước khi đề nghị P2. |

Mỗi bước thực hiện trên nhánh thử, với dữ liệu giả. Triển khai các bước 2–4 cùng một phiên bản trước khi cho sử dụng đăng nhập mới. Chưa mở quyền kho cho Admin, Kế toán hoặc Chỉ xem trong P1. Cho đến khi có dữ liệu riêng, hiển thị rõ trạng thái chờ chuyển kho.

## Quyền và API dự kiến

Dùng `/api/v2`. `C` là `/api/v2/companies/{companyId}`. Thiếu xác thực trả 401. Không có quyền thao tác trong công ty đã biết trả 403. Đối tượng ngoài phạm vi trả 404 nhất quán. Thiếu công ty bắt buộc phải từ chối. Kiểm tra quyền trước khi tính số lượng, sinh lỗi chứa thông tin, mở tệp hoặc chạy tác vụ nền.

| API / thao tác | Phạm vi ban đầu |
|---|---|
| `POST /auth/login`, `POST /auth/logout`, `GET /me` | Phiên cá nhân. Chỉ trả công ty và vai trò còn hiệu lực. Không tin quyền do trình duyệt gửi. |
| `GET, POST /companies`, `GET, PATCH C` | Danh sách theo quyền, có phân trang. Super Admin hoặc Admin tạo hồ sơ mới. Người tạo là Admin được quản lý hồ sơ vừa tạo. Sửa trong phạm vi, không sửa kết nối thực. |
| `GET C/members`, `POST C/invitations`, `PUT, DELETE C/members/{userId}` | Super Admin đặt Admin. Admin chỉ mời, gán, gỡ Kế toán và Chỉ xem trong công ty của mình. Xác nhận lời mời trước khi có quyền. Không thay mật khẩu người khác. |
| Khóa người dùng toàn hệ thống, đặt Admin, thu hồi mọi phiên, cấu hình gửi thư | Chỉ Super Admin. Khi chưa có SMTP, chuyển lời mời một lần qua kênh quản trị đã kiểm soát. |
| `GET C/audit-events` | Super Admin toàn hệ thống, Admin theo công ty và lọc thông tin nhạy cảm. |
| API dữ liệu mới ở P2–P3 | Xem trong phạm vi. Admin và Kế toán đối soát, tải XML và Excel nội bộ công ty theo giả định trong đặc tả. Chỉ xem không được sửa hoặc tải. Chỉ Super Admin cấu hình hộp thư, quét, xử lý cách ly. Xác nhận chính sách này trước khi vận hành thật. |

## Dùng HTML làm mẫu giao diện

- **P1** lấy bố cục đăng nhập, thanh bên tối 216 px, thanh trên chứa công ty và tên người dùng kèm vai trò, màu nhấn đỏ, nền sáng, khối trắng viền mảnh bo 8 px, Roboto hoặc Arial. Dùng màn hình Công ty, Người dùng và Phân quyền làm mẫu cho quản trị tối thiểu. Khi gỡ quyền, hiện tên, công ty và hậu quả để xác nhận.
- **Chuyển công ty** tự chọn khi chỉ có một công ty, nhớ lần chọn gần nhất còn hợp lệ. Đóng chi tiết, bỏ lựa chọn, hủy yêu cầu đang chạy, xóa cache phạm vi cũ, nạp quyền mới. Chặn phản hồi chậm A xuất hiện ở B. Chưa có phân công thì không trả danh sách chung.
- **P3–P4** đưa danh sách, tổng theo loại tiền, trạng thái đối soát, bộ lọc, chi tiết bên phải, hàng chờ, cấu hình email và nhật ký vào luồng thật. Bảng trên điện thoại chuyển thành thẻ, chi tiết toàn màn hình. Thử bàn phím, sáng tối, màn hình trống, lỗi và các cỡ 320–1366 px.
- **Giới hạn bản mẫu** nằm ở dữ liệu trong RAM, phân trang trên trình duyệt, đăng nhập mô phỏng và trình tạo workbook riêng. Không sao chép mật khẩu, người dùng, nút đổi vai trò, đoạn script nội tuyến hoặc mã xuất tệp của mẫu vào Web. Giữ `InvoiceWorkbook` và mẫu Excel trong repo.

## Dự thảo ca kiểm thử quyền

Các nhóm P1.01–13 được kiểm tra trong bộ `integration/test.ps1 -P1`. Chuẩn bị A, B và C bằng dữ liệu giả. Một người là Kế toán A, Chỉ xem B, không có quyền C. Có Admin chỉ quản lý A, tài khoản chỉ xem A, người chưa được giao công ty và hai Super Admin để thử khóa. Dùng cookie riêng cho từng người và hai tab cho người có hai vai trò.

| Mã | Thao tác | Kết quả cần có |
|---|---|---|
| P1.01 | Gọi CLI khởi tạo hai lần, chạy hai tiến trình đồng thời | Tối đa một tài khoản đầu tiên, không in bí mật, không có mật khẩu mặc định |
| P1.02 | Thử cookie cũ, mật khẩu chung, sai mật khẩu, email chưa tồn tại, truy cập thiếu phiên | Phiên cũ và mật khẩu cũ không cấp quyền. Lỗi đăng nhập chung, có giới hạn thử. API bảo vệ trả 401 |
| P1.03 | Thay đổi hồ sơ, quyền hoặc lịch bằng POST, PUT, PATCH, DELETE thiếu hoặc sai CSRF | Bị chặn, dữ liệu giữ nguyên. Kiểm tra cả API cũ và mới |
| P1.04 | Gọi trực tiếp từng API dữ liệu cũ với Admin, Kế toán, Chỉ xem và tài khoản chưa có công ty | Tất cả bị chặn. Thử bỏ account, truyền rỗng, chọn B, đổi mã băm hợp lệ, đổi bộ lọc. Không có tệp, số tổng, tiêu đề hay gợi ý |
| P1.05 | Dùng SA gọi các API cũ với dữ liệu giả, sau đó thu hồi quyền SA | Trước thu hồi thao tác đúng theo quyền, sau thu hồi lần gọi kế tiếp bị chặn |
| P1.06 | Xem `/me` với hai vai trò, thay ID công ty hoặc thành viên bằng ID của C, giả quyền trong body | Chỉ thấy A và B đúng vai trò, không có số liệu C. Ngoài phạm vi trả 404. Không có quyền ngoài phân công |
| P1.07 | Admin A tạo hồ sơ, nhập trùng MST, MST chi nhánh và email đã có | Hồ sơ mới chờ kết nối, Admin quản lý hồ sơ mới. Không tự nhận công ty cũ. Giữ số 0 và hậu tố, không tiết lộ thông tin bên khác |
| P1.08 | Admin A tự nâng quyền, đặt Admin, sửa thành viên B, khóa toàn cục, cấu hình IMAP hoặc quét | Từ chối, không đổi trạng thái. Ghi nhật ký phù hợp |
| P1.09 | Mời người dùng có sẵn, dùng sai email, dùng lại link đã xác nhận hoặc hết hạn | Không cấp quyền trước xác nhận. Không tiết lộ công ty khác, không cấp lại mật khẩu. Link chỉ dùng một lần |
| P1.10 | Gỡ quyền A trong lúc hai tab đang mở | Yêu cầu kế tiếp ở A bị chặn, B vẫn Chỉ xem. Bộ chọn, bộ nhớ đệm và phản hồi chậm không còn dữ liệu A |
| P1.11 | Khóa người dùng, đổi hoặc khôi phục mật khẩu, thu hồi toàn bộ phiên, phát lại cookie | Phiên bị thu hồi không dùng lại được. Mở khóa tạm không tự bật tài khoản đã vô hiệu hóa |
| P1.12 | Hai SA đồng thời hạ quyền hoặc khóa nhau | Giao dịch bảo toàn ít nhất một SA hoạt động. Ghi lại quyết định và lỗi |
| P1.13 | Admin A xem audit, Kế toán gọi thẳng API nhật ký, dò tên công ty qua tìm kiếm | Chỉ thông tin và tổng được phép. Không có bí mật trong phản hồi, log hoặc tệp |
| P2.01 | Gửi cùng XML đến A và B, đổi địa chỉ, UIDVALIDITY, ngắt IMAP, nhập lại | Đúng MST vào đúng công ty, sai MST cách ly chỉ SA. Không trùng hóa đơn, không mất lịch sử. Không dùng cache liên công ty |
| P3.01 | Kế toán A tải XML và Excel A, thử lấy B, sửa B, đọc C hoặc dùng lại ID công việc xuất của người khác | A thành công, B chỉ đọc, C ngoài phạm vi. Kiểm tra lại quyền lúc tải kể cả khi tệp đã tạo |
| P3.02 | 51 hóa đơn, kích thước 25, xuất từ trang 2. Chạy lại với mẫu 46 và nhóm cần bổ sung | Các trang 25, 25, 1. File đủ mọi trang đã lọc, lần lượt 51/80, 46/75 và 5/8. Loại thư chờ và cách ly, đối chiếu theo tiền tệ |
| P3.03 | Hai người sửa cùng bản ghi, quét có thêm hóa đơn trong lúc xuất | Từ chối phiên bản cũ, yêu cầu nạp lại. Danh sách, đếm, tổng và Excel cùng mốc dữ liệu |

**Điều kiện kết thúc P1** gồm các ca P1 đạt trên môi trường giả, build phát hành chứa đầy đủ migration, phục hồi được DB kèm dữ liệu và khóa, không rò thông tin qua API cũ, WPF cùng bộ Excel tiếp tục đạt. P2 mới mở luồng ánh xạ lịch sử và cách ly. Chỉ thí điểm sau các đợt nghiệm thu tiếp theo.
