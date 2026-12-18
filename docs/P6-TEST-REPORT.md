# P6 · Kết quả kiểm thử cục bộ ngày 18/12/2026

**Đạt 15 nhóm nghiệm thu P6 trên Docker Desktop.** Phạm vi gồm ứng dụng Web, PostgreSQL 16, IMAP TLS giả lập, trình duyệt Chromium qua Playwright, nâng cấp từ P5 và phục hồi. Mọi bài thử dùng dự án riêng với dữ liệu tổng hợp, không xuất cổng Web thử nghiệm. Bản để người dùng đăng nhập được khởi tạo riêng, cổng 5196 chỉ trên loopback. Không thử trên máy chủ Ubuntu, hộp thư thật hoặc tên miền đang phục vụ.

## Ma trận kiểm thử

| Ca | Bằng chứng chạy thành công |
|---|---|
| 01 | Super Admin mời A trước khi có công ty. Người nhận dùng mã một lần, lần dùng lại bị từ chối. A phải thiết lập MFA |
| 02 | A tạo công ty đầu tiên, kiểm tra IMAP TLS và xác nhận MST. Từ chối MST sai và phiếu thử của người khác |
| 03 | B không cần phân công, đọc và sửa công ty của A. Từ chối bản sửa hồ sơ cũ bằng HTTP 409 |
| 04 | B đặt lịch, quét, nhận XML, tải XML và xuất sổ. Bản sửa lịch cũ trả 409 |
| 05 | A mời C làm Admin. Thử cả giao diện thêm quản trị viên, thêm công ty, kết nối và mời nhân viên |
| 06 | B khóa, mở khóa và hạ C, chỉ giữ quyền Chỉ xem đã chọn. Phân công và phiên cũ không tự khôi phục |
| 07 | Từ chối Admin tác động Super Admin bằng API trực tiếp, lời mời, gán quyền, khôi phục mật khẩu hay biểu mẫu mở trước khi đích đổi cấp. Drawer hiển thị khóa |
| 08 | Từ chối tự cấp Super Admin và tự khóa. Hai Super Admin thay quyền chéo chỉ thành công một yêu cầu |
| 09 | Kế toán giới hạn ở công ty A, Chỉ xem ở B. Kiểm tra ID chéo, nội dung, tổng, gợi ý, nhật ký, XML, Excel, API cũ và hai tab trình duyệt |
| 10 | Lịch theo công ty vẫn chạy khi A bị khóa. Kiểm tra lại tác vụ thuộc lịch tự động và kết quả Done |
| 11 | Admin xuất theo hộp thư, công ty, bộ lọc, ZIP nhiều công ty. Khác người tạo không tải lại được báo cáo |
| 12 | Migration lần đầu và chạy lại cho cùng số lượng. Chuyển Admin P5 có duyệt hai lần ghi đúng một sự kiện. Bản sao bị sửa bị từ chối |
| 13 | So sánh danh sách menu và ảnh của hai cấp quản trị. Tài khoản nhân viên không thấy quản trị hệ thống |
| 14 | Hủy yêu cầu chờ của phiên cũ, từ chối xuất Excel khi bị hạ quyền giữa lúc xử lý. Hai Admin khóa chéo chỉ một yêu cầu thành công. Lời mời, phiếu IMAP, URL báo cáo và phiên cũ hết hiệu lực |
| 15 | Playwright kiểm tra 320, 390, 768, 1024, 1366, 1440 px, sáng và tối. Hai cấp quản trị × sáu trang × hai chế độ × sáu độ rộng = 144 tổ hợp. Kiểm tra tràn ngang và phạm vi trên thanh đầu |

## Excel và dữ liệu

- Trước và sau chạy migration hai lần, số lượng lần lượt là 3 tài khoản, 2 phân công, 2 công ty, 52 tài liệu, 2 hộp thư, 52 hóa đơn và 81 dòng hàng. Một XML trùng giữa các nguồn trong bộ 53 tệp đầu vào được nhận diện.
- Đối chiếu mẫu trống, tên hai sheet **Hóa đơn** và **Hàng hóa**, tiêu đề, mã có số 0 đầu, ngày tăng dần, giá trị, công thức và tổng. Sổ A có 51 hóa đơn, 80 dòng, 407.065.600 VND. Sổ B có 1 hóa đơn, 1 dòng, 825.000 VND. Gói ZIP chứa đúng hai sổ với MST tương ứng.
- Sau khi nhập thêm dữ liệu thử gồm một hóa đơn điều chỉnh âm, A có 52 hóa đơn, 81 dòng, 407.065.468 VND. Nguồn cũ vẫn có 51 hóa đơn. Không dùng chênh lệch sau nhập để đo tác động migration.
- Mười tệp trong bốn mốc trước, sau, phục hồi, quay lui được đối chiếu với dữ liệu mong đợi. Từng ô và công thức của các cặp sau–phục hồi và trước–quay lui khớp. Kiểm tra SHA-256 kho XML và khóa, thông tin IMAP sau khôi phục, dừng cả hai lịch qua khởi động lại và từ chối phiên cũ.
- Hồi quy P3/P4 kiểm tra tải toàn bộ kết quả từ trang hai, 25/25/1, tách VND và USD, thuế KCT và 0%, báo cáo hết hạn, hai bộ lọc trên trang 300/500. Kết quả thực đo cục bộ trung vị khoảng 75 ms theo MST bên bán và 121 ms theo hàng hóa. Đây là lần chạy thử, không phải cam kết thời gian đáp ứng máy chủ.

## Kiểm thử liên kết mời trên Docker cục bộ

Đã chạy lại bộ P1 và P6 bằng dữ liệu giả lập. Trình duyệt Chromium kiểm tra các trường hợp sau trong `integration/p6-browser.cjs`.

- Mời nhân viên theo công ty và mời Admin toàn hệ thống, sao chép liên kết, đặt mật khẩu, đăng nhập lần đầu và thiết lập MFA cho Admin. Kiểm tra chiều rộng 320 px khi hiển thị liên kết.
- Mở lời mời đang chờ được tạo theo quy trình cũ, cấp liên kết với MFA, kiểm tra thông báo khi dán nhầm ID, dán đúng liên kết và xác nhận tài khoản được phân công đúng công ty.
- Mở khi đang đăng nhập nhầm người. Người đã có tài khoản đăng nhập để nhận thêm công ty rồi đăng nhập lại.
- Từ chối cấp khi thiếu quyền, sai công ty, thiếu xác thực hoặc danh sách đã cũ. Từ chối nhận bằng email khác, mã đã dùng, bị hủy hoặc bị thay thế. Xác nhận hạn gốc được giữ và mã không xuất hiện trong danh sách, nhật ký được kiểm tra hay bộ nhớ lưu trữ web.

Bài kiểm tra hai quản trị viên khóa nhau đồng thời sắp xếp bản sao kết quả HTTP để giữ lại thứ tự hai yêu cầu khi đối chiếu tài khoản bị khóa.

## Hình ảnh từ ứng dụng chạy thật

[Admin](images/p6/a-accounts-light-1440.png) · [Super Admin](images/p6/root-accounts-light-1440.png) · [Di động](images/p6/a-accounts-dark-390.png) · [Bảo vệ tài khoản](images/p6/protected.png) · [Hồ sơ](images/p6/wizard.png) · [Hộp thư](images/p6/wizard-mailbox.png) · [Nhân viên](images/p6/wizard-staff.png) · [IMAP](images/p6/a-mailboxes-dark-390.png) · [Nhật ký](images/p6/root-log-dark-1440.png) · [Hóa đơn](images/p6/a-invoices-light-1440.png)

![Trang Người dùng](images/p6/a-accounts-light-1440.png)

Bộ P6 tạo 56 ảnh cho mỗi lần chạy đầy đủ trong thư mục `.work` được in khi kết thúc. Mười ảnh chọn lọc được lưu ở `docs/images/p6`. Nội dung, CSS và JavaScript của HTML mẫu là căn cứ thiết kế. Trình duyệt tích hợp chặn mở trực tiếp tệp mẫu bằng `file://` nên chưa đối chiếu tự động theo từng điểm ảnh.

## Chạy lại

Máy kiểm tra dùng Windows, PowerShell 7, Git Bash, .NET 10, Python và Docker Desktop Linux. Cần có commit gốc P5 trong Git để dựng bản cũ. Chạy lần lượt từ thư mục gốc, dành đủ dung lượng cho các bản sao. Các lệnh kiểm tra Docker tự dọn đúng dự án có tên ngẫu nhiên của lần chạy và giữ bằng chứng trên máy.

```powershell
dotnet build web --no-restore -v:q
.\integration\test.ps1 -P1
.\integration\test.ps1 -P2
.\integration\test.ps1 -P4
.\integration\test.ps1 -P6
.\integration\p5.ps1 -P6
```

Lệnh build trên dùng thư mục đã restore. Với checkout mới, chạy `dotnet restore web --locked-mode` trước. P4 bao gồm các bước P2, P3 và luồng cũ của P0. Lệnh cuối diễn tập trực tiếp các script cài, cập nhật, backup, restore và rollback bằng gói nguồn P5 trong Git. Không gắn kho thật vào các bộ thử.

## Giới hạn và sự cố đã xử lý

- Đã sửa nhãn phạm vi sau đổi độ rộng. Các bài P1/P3/P4 yêu cầu 401 ngay khi thu hồi phiên, sau đăng nhập lại mới kiểm tra 404 ngoài công ty. Bài tìm kiếm khóa tài khoản dùng email đầy đủ do từ khóa Viewer nay tìm cả vai trò.
- Lượt thử ban đầu ghi nhận một yêu cầu MFA trả 401 và một lần kết nối PostgreSQL hết thời gian khi chạy song song. Các lượt đầy đủ sau đó đạt. Chưa tái hiện được hai lỗi gián đoạn này. Kiểm thử cạnh tranh đặt ở cửa sổ giới hạn đăng nhập mới sau khi khởi động lại Web thử, giữ giới hạn 30 yêu cầu/phút của ứng dụng.
- Chưa có dịch vụ gửi lời mời hoặc cảnh báo qua email. Quản trị viên sao chép liên kết dùng một lần và gửi riêng cho người nhận. Chưa kiểm tra tải thực tế ở Ubuntu, TLS của proxy hay dịch vụ IMAP bên ngoài. Cần duyệt riêng việc cấp rộng quyền và kế hoạch cắt chuyển trước khi đưa vào vận hành.
