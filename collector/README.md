# MTL Invoice Collector • C1–C4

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

Trang Checks/misa.html được phục vụ bằng route nội bộ của Playwright tại loopback, chặn request khác. Trang thử duy nhất dùng hàm make để tạo nội dung ZIP giả, đi qua sự kiện download và bộ đọc thật. Không yêu cầu đăng nhập. Mỗi lần chạy tạo thư mục mới trong TEMP, không tự xóa hồ sơ test.

## Hiệu chỉnh giao diện khi MISA thay đổi

- Đọc [chuyển phân hệ MISA](https://helpv4.meinvoice.vn/kb/huong-dan-chuyen-giao-dien-phat-hanh-hoa-don-sang-xu-ly-hoa-don-va-nguoc-lai/), [hướng dẫn tải tệp đã phát hành](https://helpv4.meinvoice.vn/kb/app2_tai_hoa_don_dien_tu_da_phat_hanh-2/) và [Playwright Download](https://playwright.dev/dotnet/docs/downloads). Luôn kiểm tra tài khoản và phiên bản được quyền sử dụng. Giữ ngưỡng 100 hoặc thấp hơn dù luồng tải lớn có thể dùng chuông.
- Chạy `dotnet run --project Checks -c Release -- inspect`. Người dùng tự đăng nhập, chọn doanh nghiệp và danh sách phát hành rồi mới nhập `check` trong terminal. Công cụ chỉ mô tả loại thành phần, lớp giao diện giới hạn và trạng thái nhận diện. Gõ `quit` để đóng phiên. Không thu log HTML, ảnh, cookie, URL, OCR đăng nhập hoặc API ẩn.
- Chỉnh Core/Surface.js theo nhãn, vai trò, tên cột và nút duy nhất. guard phải đọc đúng khu vực doanh nghiệp đang hoạt động. Chỉ bật thao tác khi đọc lại được các trường. Không nới kiểm tra miền, nút hoặc MST chỉ để vượt lỗi. Kiểm tra riêng bảng ảo, frame khác nguồn hoặc trang không cho hiển thị thông tin doanh nghiệp. Khi không tương thích, giữ cơ chế dừng và nhập thủ công.
- Cập nhật trang mô phỏng và test hành vi tương ứng. Chạy lại toàn bộ build, sau đó thử danh sách một ngày, so tổng, rồi mới cho phép người dùng tự tải kỳ nhỏ. Kiểm tra chuông với tác vụ cũ và khớp mã. Không tự gửi email hoặc nhận kết quả không rõ nguồn gốc.
