# MTL Invoice Collector • C1–C5

**C5 • Viettel S-Invoice** · [Cài đặt, dùng Web và thử tệp](C5.md) · [Kiểm thử và giới hạn](NGHIEM-THU-C5.md)

Nhánh `codex/collector-c5-viettel` kế thừa C4 tại `5a68d62`. Mã độc lập trong collector/. Mở Desktop trên Windows x64. Không có dịch vụ đồng bộ hoặc chức năng nhập lên máy chủ.

- Core/Workflow.cs tách IPublisher. Misa.cs và Surface.js giữ luồng MISA. Viettel.cs, Viettel.js và ViettelDownload.cs quản lý phiên tạm, nhãn giao diện, kiểm tra đơn vị, phân trang và nhận ZIP. Tác vụ chưa hoàn thành có mã cục bộ, dấu băm địa chỉ cổng, kỳ, mẫu, ký hiệu, khóa, thời điểm và mã yêu cầu nếu nhận diện được. Giữ mã chờ trong batches khi đổi phiên. Không tự nhận tệp chỉ vì nó mới nhất.
- Core/Intake.cs, Domain.cs, Statements.cs và Reconcile.cs xử lý tệp nguồn, bảng kê tĩnh và tổng so sánh đồng tiền. Store.cs, Packages.cs và quy tắc kiểm tra tính toàn vẹn dùng chung hai nhà cung cấp. Không thêm bảng, cột hoặc migration. Scope và Row mở rộng bằng trường JSON có mặc định. SUMMARY và VT_WAIT sử dụng cột selection sẵn có trong batches. Nguồn của SHA lấy từ lượt nhận thành công. Hash lưu một lần theo MST. Xung đột theo khóa được kiểm tra xuyên nhà cung cấp. Không dùng XML của nhà cung cấp khác nếu chưa có lượt nhận phù hợp.
- Phiên bản gói giữ định dạng nền của C4 và bổ sung trường JSON tùy chọn. Xem Counts, Comparison, Details[].XmlNumber, Origins, Invoice.Listed. Mỗi mục Comparison tách theo trường và đồng tiền, ghi số cặp thực sự so được và số cặp khác nhau. Không cộng chéo ngoại tệ. Không coi số lượng khớp là xác thực chữ ký.
- `./build.ps1` chạy cả hai bộ thử trước khi phát hành. Để thử riêng C5, chạy `dotnet run --project Checks -c Release -- c5 C:\Temp\MTL-Mau-C5` với thư mục đầu ra mới. Checks/viettel.html là mô phỏng loopback chặn mạng ngoài. Bài thử chỉ dùng dữ liệu giả. Đừng dùng đầu ra trùng thư mục dữ liệu có thật. Có thể kiểm tra độc lập các tệp giả bằng `python Checks/verify_samples.py C:\Temp\MTL-Mau-C5` (Python 3.10+, chỉ dùng cho bộ mẫu đi kèm).
- Khi Viettel đổi Web, kiểm tra lại nhãn và quyền trên tài khoản doanh nghiệp với người dùng, cập nhật trang mô phỏng và bổ sung ca thử trước khi mở rộng nhận diện. Không sử dụng API ẩn. Chỉ xem xét bộ kết nối API mới khi Viettel xác nhận bằng tài liệu và quyền theo từng MST cho cả việc liệt kê theo kỳ và tải nguyên bản XML. Không đăng ký dịch vụ trong C5.

## Nền tảng C1–C4

Ứng dụng WPF độc lập đọc XML bán ra từ giao diện phát hành meInvoice. [Hướng dẫn cho kế toán](HUONG-DAN.md) · [Kết quả nghiệm thu](NGHIEM-THU.md) · [Giao tiếp P8](P8.md)

## Kiến trúc và phạm vi

Khảo sát tại main@bd48c2dc0806a313849b86d07aa062edf466daa3. Không có P8. Lớp Ledger trên Web so MST người mua. Luồng tải MISA trong app/PortalBrowser.cs xử lý tra cứu từ thư và không có phiên quản trị. Vì vậy Collector không tham chiếu project app/web hoặc truy cập kho hiện tại. Dùng lại biểu tượng MTL, .NET 10, Playwright 1.66.0 và quy ước khóa gói. Không có chuỗi kết nối PostgreSQL hay cấu hình IMAP. SQLite chỉ dùng trong kho bán ra.

1. C1 dùng Desktop (WPF, CollectorViewModel, trình điều phối thao tác cửa sổ), Core/Misa.cs (phiên BrowserContext tạm) và Core/Surface.js (nhận diện thành phần hiển thị). Chỉ có một cửa sổ Chromium hoặc Edge độc lập. Không dùng hồ sơ trình duyệt cá nhân.
2. C2 dùng Core/Workflow.cs cho các bước lập danh sách, duyệt từng trang, chia lô theo mẫu và ký hiệu, kiểm tra lô, đối soát lại. Lỗi mạng lúc chờ tải được thử tối đa ba lượt, chờ 2 rồi 4 giây. Lỗi bố cục, chuyển công ty hay phiên, quyền và tổng không chắc chắn sẽ ngắt. Mỗi lần tiếp tục tạo một lượt mới giữ nguyên lịch sử cũ.
3. C3 dùng Core/Domain.cs và Store.cs. Chỉ dùng khóa MST người bán, mẫu, ký hiệu và số đã bỏ số 0 đệm để so sánh. Giữ nguyên giá trị hiển thị, cả MST chi nhánh. Dùng SHA-256 byte gốc, giới hạn độ sâu XML 64, DTD bị cấm, giới hạn số nút 350.000. Không giải nén ra đường dẫn trong ZIP. ZIP nguồn tối đa 128 MiB, 500 mục, tổng 128 MiB sau giải nén, mỗi mục 16 MiB. Giữ tệp đọc lỗi tại kho hạn chế quyền nếu nằm trong ngưỡng. Khách lẻ được chấp nhận. Trường hợp không xác định được tiền tệ, chiết khấu, tổng, hóa đơn liên quan hoặc nhiều phiên bản cần kiểm tra riêng. Chỉ lưu số dòng và các tổng trong chỉ mục, giữ chi tiết và danh tính người mua trong XML gốc.
4. C4 dùng Core/Packages.cs. Luôn đọc lại XML, kiểm tra SHA và tập khóa trước khi đổi tên thư mục tạm. Kết quả của một lần chạy có thể tạo lại, vẫn gồm bản từ các lượt trước còn khớp trạng thái. Thư mục xuất mới có hậu tố ngẫu nhiên, không ghi đè gói cũ.

## Build từ thư mục collector

Dùng Windows x64, PowerShell 7, SDK .NET 10, Edge hoặc Chromium của Playwright. NuGet cần Internet lần đầu. Không cần Docker.

~~~powershell
./build.ps1
~~~

Script dùng restore --locked-mode, chạy Checks với kho thử riêng, xuất bản self-contained vào dist/<mốc>/MTL-Collector, nén bằng ZipFile để giữ thư mục .playwright, bung vào TEMP, khởi động WPF, kiểm tra Playwright không mạng ngoài và xác minh gói mẫu. Dùng -SkipChecks để đóng gói nhanh không tạo mẫu. Chỉ phát hành ZIP portable, tệp .sha256 và bộ mẫu riêng. Các tệp trong dist, artifacts, obj và bin không thuộc mã nguồn.

~~~powershell
dotnet restore Checks --locked-mode
dotnet run --project Checks -c Release --no-restore
dotnet run --project Checks -c Release --no-restore -- sample C:\Temp\MTL-Mau-Moi
dotnet run --project Checks -c Release --no-restore -- verify C:\Temp\MTL-Mau-Moi
~~~

Trang Checks/misa.html được phục vụ bằng route nội bộ của Playwright tại loopback, chặn request khác. Trang thử MISA dùng hàm make để tạo nội dung ZIP giả, đi qua sự kiện download và bộ đọc thật. Không yêu cầu đăng nhập. Mỗi lần chạy tạo thư mục mới trong TEMP, không tự xóa hồ sơ test.

## Hiệu chỉnh giao diện khi MISA thay đổi

- Đọc [chuyển phân hệ MISA](https://helpv4.meinvoice.vn/kb/huong-dan-chuyen-giao-dien-phat-hanh-hoa-don-sang-xu-ly-hoa-don-va-nguoc-lai/), [hướng dẫn tải tệp đã phát hành](https://helpv4.meinvoice.vn/kb/app2_tai_hoa_don_dien_tu_da_phat_hanh-2/) và [Playwright Download](https://playwright.dev/dotnet/docs/downloads). Luôn kiểm tra tài khoản và phiên bản được quyền sử dụng. Giữ ngưỡng 100 hoặc thấp hơn dù luồng tải lớn có thể dùng chuông.
- Chạy `dotnet run --project Checks -c Release -- inspect`. Người dùng tự đăng nhập, chọn doanh nghiệp và danh sách phát hành rồi mới nhập `check` trong terminal. Công cụ chỉ mô tả loại thành phần, lớp giao diện giới hạn và trạng thái nhận diện. Gõ `quit` để đóng phiên. Không thu log HTML, ảnh, cookie, URL, OCR đăng nhập hoặc API ẩn.
- Chỉnh Core/Surface.js theo nhãn, vai trò, tên cột và nút duy nhất. guard phải đọc đúng khu vực doanh nghiệp đang hoạt động. Chỉ bật thao tác khi đọc lại được các trường. Không nới kiểm tra miền, nút hoặc MST chỉ để vượt lỗi. Kiểm tra riêng bảng ảo, frame khác nguồn hoặc trang không cho hiển thị thông tin doanh nghiệp. Khi không tương thích, giữ cơ chế dừng và nhập thủ công.
- Cập nhật trang mô phỏng và test hành vi tương ứng. Chạy lại toàn bộ build, sau đó thử danh sách một ngày, so tổng, rồi mới cho phép người dùng tự tải kỳ nhỏ. Kiểm tra chuông với tác vụ cũ và khớp mã. Không tự gửi email hoặc nhận kết quả không rõ nguồn gốc.
