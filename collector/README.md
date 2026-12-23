# MTL Invoice Collector C5 · 5.6.2

**Windows x64 · Hóa đơn đầu vào và đầu ra · Viettel API r5.4.1**

[Sổ tay vận hành](VAN-HANH.md) · [Tải qua Viettel và MISA](HUONG-DAN.md) · [Nhập XML và ZIP](C5.md) · [Đối chiếu](DOI-CHIEU.md) · [Excel đầu ra](XUAT-EXCEL.md)

Chọn công ty theo MST trước mỗi lượt. Đầu vào kiểm tra MST người mua. Đầu ra kiểm tra MST người bán. Hai sổ dùng chung hồ sơ công ty và có kho riêng. Chọn **Thiếu tệp → Tải bù** để kiểm kê hoặc lấy riêng phần còn thiếu. Đối soát Viettel vẫn có bảng mở rộng. Ghép PDF đầu vào dựa trên định danh trong tài liệu. Excel tiếp tục dựa trên XML đã kiểm tra.

| Màn hình | Phạm vi | Căn cứ đối chiếu |
| --- | --- | --- |
| Hóa đơn đầu vào | Toàn kho mua vào hoặc lượt quét đang mở | Ngày nhận để quét thư, ngày lập XML để lập bảng kê. Một XML có thể có nhiều nguồn nhận. |
| Danh bạ | Các cặp email gửi và MST người bán của đúng công ty | Chỉ lập quan hệ từ XML đã kiểm tra định danh. Việc tính tiền có điều kiện riêng. Quyền cổng mới gắn với email và tên miền. |
| Hóa đơn đầu ra | Lượt thu thập đã chọn | Phạm vi kỳ, khóa nguồn, quan hệ hóa đơn và tệp. Ngày phát hành trên cổng có thể khác ngày lập XML. |
| Gói XML bán ra | Những thành viên thực sự khớp với bảng kê ZIP | Kiểm tra lại mã băm và định danh từng tệp trước khi nhập vào hệ thống đích. |

## Đóng gói Windows từ mã nguồn

Dùng PowerShell 7, .NET 10 SDK và Microsoft Edge hoặc Chromium cho các bài thử. Để có bộ cài, cài Inno Setup 6 vào thư mục mặc định hoặc thêm `ISCC.exe` vào PATH. Từ thư mục gốc của kho mã, chạy lệnh sau.

~~~powershell
pwsh -NoProfile -File .\collector\build.ps1 -Installer
~~~

Nếu chỉ cần ZIP, bỏ `-Installer`. Mỗi lượt tạo một thư mục mới bên dưới `collector/dist/`. Thư mục này có các tệp dành cho người dùng và các kết quả kiểm thử riêng.

- `MTL.Invoice.Collector-5.6.2-win-x64-Setup.exe` tạo lối tắt **MTL Invoice Collector** trên Desktop và trong menu Start của người dùng Windows hiện tại khi cài mới hoặc nâng cấp.
- `MTL.Invoice.Collector-win-x64.zip` chạy sau khi giải nén đầy đủ. Giữ thư mục `.playwright`, các DLL và tài liệu bên cạnh `MTL.Invoice.Collector.exe`.
- Mỗi gói có tệp `.sha256`. Chỉ bàn giao gói cần dùng và mã băm tương ứng. Các kho mẫu, tệp thử, báo cáo kỹ thuật và ảnh màn hình nằm ngoài gói.

Script khôi phục gói theo khóa phiên bản, biên dịch, chạy bộ thử, tạo sổ tay HTML từ `VAN-HANH.md`, khởi động WPF từ ZIP giải nén và xác minh các bộ mẫu. Khi dùng `-Installer`, script còn chạy chính bộ cài trong thư mục thử với chế độ chỉ giải nén và so SHA-256 của từng tệp. Chế độ này không tạo lối tắt hoặc đăng ký gỡ cài đặt. `-SkipChecks` dành cho đóng gói nhanh, bỏ qua các bộ thử nghiệp vụ và tạo mẫu.

## Phát hành bản tự cập nhật

1. Dùng tài khoản Windows phát hành đã tạo khóa ký Collector. Cập nhật phiên bản dạng `X.Y.Z` trong `Directory.Build.props`, đồng bộ tài liệu và chạy từ thư mục gốc kho mã.

~~~powershell
pwsh -NoProfile -File .\collector\build.ps1 -Installer -SignUpdate
~~~

2. Chờ chương trình kiểm thử, giải nén bộ cài thử, ký và xác minh tệp. Kiểm tra hai dòng kết quả `PASS installer matches embedded publisher and declared version` và `PASS signed Setup staged from simulated release and verified offline`. Tùy chọn `-SignUpdate` dừng bản dựng nếu thiếu khóa ký. Bản dựng đầy đủ có `-Installer` tự ký khi có đúng khóa. Bản bỏ qua kiểm thử không được ký.
3. Tạo GitHub Release trên kho `quangthai87vn/MTL-Invoice`, trỏ vào commit phát hành. Đặt thẻ **collector-c5-vX.Y.Z** với ba thành phần số khớp phiên bản bộ cài. Đính kèm đủ năm tệp sau từ cùng một lần dựng, không sửa tên hay nội dung.

| Tệp | Công dụng |
| --- | --- |
| `MTL.Invoice.Collector-X.Y.Z-win-x64-Setup.exe` | Cài mới và nâng cấp |
| `MTL.Invoice.Collector-X.Y.Z-win-x64-Setup.exe.sha256` | Mã SHA-256 và tên bộ cài, một dòng kết thúc bằng LF |
| `MTL.Invoice.Collector-X.Y.Z-win-x64-Setup.exe.sig` | Chữ ký ECDSA P-256 / SHA-256 dạng P1363 cho nội dung tệp SHA-256 |
| `MTL.Invoice.Collector-win-x64.zip` | Bản di động |
| `MTL.Invoice.Collector-win-x64.zip.sha256` | Kiểm tra bản di động |

4. Xác minh tên, kích thước và mã băm trên GitHub trước khi công bố bản ổn định. Collector kiểm tra 50 Release gần nhất, bỏ bản nháp, bản thử và thẻ sản phẩm khác. Bản cài từ 5.6.1 tự tải bộ cài đã xác minh khi mở hoặc mỗi 6 giờ. Bản ZIP chỉ kiểm tra thủ công. Mở **… → Cập nhật phần mềm** để kiểm tra ngay.
5. Khóa ký riêng `MTL.Invoice.Collector.Release.1` nằm trong kho khóa CNG của tài khoản phát hành trên máy đã khởi tạo. Khóa được tạo với chính sách không xuất. Giữ máy và tài khoản phát hành hoạt động. Khóa công khai trong `Core/UpdateKey.txt` được nhúng vào ứng dụng. Nếu đổi máy ký hoặc thay khóa, cần phát hành bước chuyển tiếp có chữ ký khóa cũ trước, hoặc yêu cầu người dùng cài lại thủ công nếu mất khóa. Chữ ký này được Collector kiểm tra, độc lập với Authenticode của Windows.

## Kiểm thử từng luồng

Trong thư mục `collector`, dùng thư mục mới cho dữ liệu mẫu. Các bài thử dưới đây dùng tài khoản giả, IMAP cục bộ, trang mô phỏng và dữ liệu hóa đơn minh họa.

~~~powershell
dotnet restore Checks --locked-mode
dotnet run --project Checks -c Release --no-restore -- incoming
dotnet run --project Checks -c Release --no-restore -- imap
dotnet run --project Checks -c Release --no-restore -- viettel-api (Join-Path $env:TEMP ([guid]::NewGuid().ToString('N')))
dotnet run --project Checks -c Release --no-restore -- c5 (Join-Path $env:TEMP ([guid]::NewGuid().ToString('N')))
dotnet run --project Checks -c Release --no-restore -- sales (Join-Path $env:TEMP ([guid]::NewGuid().ToString('N')))
~~~

- `incoming` kiểm tra MST, phân loại thư, XML/ZIP, cổng mới, cấp và rút quyền, chống trùng, nhập 1.5, khôi phục khi gián đoạn và Excel theo nguồn.
- `imap` kiểm tra kết nối TLS chỉ đọc, phân trang UID, chuyển thư mục, xác thực mô phỏng, lỗi giữa lượt, cấp quyền cho cổng và ghép nguồn Thunderbird.
- `viettel-api`, `sample`, `c5` và `sales` kiểm tra API, thu thập qua Web, tệp nguồn, gói XML và Excel. Xem [kiểm thử API](NGHIEM-THU-API-VIETTEL.md), [C5](NGHIEM-THU-C5.md) và [Excel](NGHIEM-THU-EXCEL.md).

## Mã nguồn đầu vào

- `Desktop/CompanyBook.cs` quản lý hồ sơ, tham chiếu Viettel theo MST và khôi phục giao dịch lưu dở. `Desktop/Incoming.cs` điều phối lượt thủ công, lịch quét và báo cáo.
- `Core/MailAccess.cs` và `Core/ImapMailSource.cs` dùng MailKit, DPAPI và OAuth. Mỗi kết nối mở đúng thư mục ở chế độ chỉ đọc. Dữ liệu UID đã nhận và cờ thử lại nằm trong chỉ mục từng công ty.
- `Core/MailBatch.cs` và `Core/InvoiceMail.cs` dùng chung bộ đọc MIME cho IMAP và Thunderbird. Bộ lọc chỉ tìm ứng viên. `Core/IncomingLedger.cs` kiểm tra người mua và tệp trước khi ghi. `Core/MailCollector.cs` quản lý nhập dữ liệu cũ và xuất bằng mẫu của MTL Invoice 1.5.
- `Core/SupplierDirectory.cs` tổng hợp địa chỉ gửi theo MST từ các bản XML và nguồn nhận. `Core/NewPortal.cs` nhận diện cổng lạ, giới hạn tải HTTPS vào đúng máy chủ đã duyệt. `Desktop/SupplierDialog.xaml` cho phép tra cứu, cấp quyền và rút quyền.
- Khi đổi máy, sao lưu nguyên kho `Mua-vao-<MST>` cùng chỉ mục rồi kết nối lại. Không đưa thư, cấu hình thật, kho hoặc kết quả thử vào Git.

## Thu thập API Viettel r5.4.1

Xem [hướng dẫn Windows](HUONG-DAN.md) và [biên bản kiểm thử API](NGHIEM-THU-API-VIETTEL.md). Lệnh tải chính duyệt các trang 20 dòng. Chức năng thử 20 lưu riêng. Với HTTP 400 đủ điều kiện ở trang đầu, ứng dụng có thể đối chiếu bằng getInvoicesAll với cùng lựa chọn nhóm và getAll=false. Chỉ sử dụng một phương thức cho các trang còn lại của một khoảng. Tất cả nhóm là mặc định trên giao diện. Khi còn tháng chưa xác nhận, báo cáo getListInvoiceDataControl có thể đối soát khóa độc lập sau khi tải xong các cặp đã chọn. Nhật ký kỹ thuật đã lọc nằm trong bộ nhớ của cửa sổ kết quả. Bảng api_exclusions trong kho API ghi khoảng chưa xác nhận cho từng lượt thiếu để kiểm tra cả XML mới và XML đã có.

## Kiểm tra API Viettel S-Invoice

**… → Web và tệp → Viettel S-Invoice → Kiểm tra API Viettel** mở một hộp thoại thử riêng. Kế toán nhập tài khoản S-Invoice của mình, chọn khoảng ngày rồi bấm **Kiểm tra và tải thử**. Xem [hướng dẫn kiểm tra bằng tài khoản thật](C5.md#thử-api-viettel-s-invoice). Trang tải chính dùng API của hồ sơ đang chọn. Phiên thử không đọc hoặc sửa hồ sơ, kho XML, lịch sử và phiên trình duyệt.

- `Core/ViettelApiClient.cs` mở một phiên HTTPS riêng, không nhận URL từ biểu mẫu, không chuyển hướng, không dùng cookie của Web. Chỉ POST đăng nhập, truy vấn danh sách và tải bản thể hiện trên `api-vinvoice.viettel.vn`. Gửi Content-Type và Accept dạng application/json, thời gian chờ 75 giây mỗi yêu cầu. Không tự thử lại.
- `Core/ViettelApiSample.cs` kiểm tra MST trên mọi trang đã nhận trước khi hiển thị người mua. Tra từng tháng từ mới đến cũ, lấy 20 dòng mỗi trang đến hết tổng API. Đối chiếu totalRow hoặc totalRows cho getInvoices và totalRows cho getInvoicesAll. Dừng khi thiếu tổng hợp lệ. Dừng nếu tổng thay đổi hoặc chồng lặp khóa giữa các trang. Giữ nguyên mã mẫu API và số đầy đủ khi tải. Tách ngày phát hành và ngày lập XML. Loại khóa thiếu, bản lặp, nhóm xung đột và hóa đơn có trạng thái tường minh khác 1. Không suy diễn số tiền hoặc tiền tệ.
- `Core/ViettelApiFiles.cs` kiểm tra nội dung trong bộ nhớ và ghi tệp theo khóa an toàn. Giới hạn phản hồi đăng nhập 128 KiB, danh sách 2 MiB, mỗi phản hồi tệp 44 MiB, tệp đã giải mã 32 MiB. ZIP tối đa 200 mục, tổng giải nén 32 MiB, mỗi mục tối đa 16 MiB. Kiểm tra cấu trúc PDF và liên kết với yêu cầu tải. Không xác thực nội dung PDF hoặc chữ ký số.
- `Core/ViettelApiProbe.cs` đăng nhập một lần, tra hết các trang theo bộ lọc và tải những tệp cần thiết, mỗi khóa một ZIP và một PDF. Hộp thoại không gọi IPublisher hoặc mở kho. Khi lỗi, chỉ hiển thị thông báo đã lọc. Mật khẩu chỉ nhập bằng PasswordBox.
- Tài liệu tham chiếu của API là *Tài liệu mô tả Webservice Hóa đơn điện tử Viettel v2.55* ngày 10/11/2026. Mục 5.5 dùng cookie access_token. Mục 7.1 quy định tiêu đề JSON. Mục 7.7 dùng startDate và endDate theo ngày lập, yyyy-MM-dd, pageNum 1 theo ví dụ, templateCode null. Có thể chọn invoiceType từ 1 đến 6. Trong r5.4.1, chọn tất cả nhóm sẽ bỏ tham số adjustmentType. Chọn riêng nhóm gốc sẽ gửi mã 1. Mục 7.3 tải đúng supplierTaxCode, invoiceNo, templateCode và fileType ZIP hoặc PDF. Giới hạn ba tháng đi kèm cặp ngày tùy chọn của mục 7.3. Chia tháng tại mục 7.7 là lựa chọn của Collector để thử từng khoảng nhỏ. r5.4.1 dùng getInvoicesAll để kiểm tra lại một số lỗi ở trang đầu. Ứng dụng chỉ đọc hóa đơn.

## Thu thập đầu ra qua Web và tệp

Collector sử dụng Playwright với phiên trình duyệt riêng và kho SQLite tại máy. Luồng mua vào qua liên kết email tách khỏi phiên đăng nhập cổng phát hành. Xem [định dạng bàn giao](P8.md).

1. C1 dùng Desktop (WPF, CollectorViewModel, trình điều phối thao tác cửa sổ), Core/Misa.cs (phiên BrowserContext tạm) và Core/Surface.js (nhận diện thành phần hiển thị). Chỉ có một cửa sổ Chromium hoặc Edge độc lập. Không dùng hồ sơ trình duyệt cá nhân.
2. C2 dùng Core/Workflow.cs cho các bước lập danh sách, duyệt từng trang, chia lô theo mẫu và ký hiệu, kiểm tra lô, đối soát lại. Lỗi mạng lúc chờ tải được thử tối đa ba lượt, chờ 2 rồi 4 giây. Lỗi bố cục, chuyển công ty hay phiên, quyền và tổng không chắc chắn sẽ ngắt. Mỗi lần tiếp tục tạo một lượt mới giữ nguyên lịch sử cũ.
3. C3 dùng Core/Domain.cs và Store.cs. Chỉ dùng khóa MST người bán, mẫu, ký hiệu và số đã bỏ số 0 đệm để so sánh. Giữ nguyên giá trị hiển thị, cả MST chi nhánh. Dùng SHA-256 byte gốc, giới hạn độ sâu XML 64, DTD bị cấm, giới hạn số nút 350.000. Không giải nén ra đường dẫn trong ZIP. ZIP nguồn tối đa 128 MiB, 500 mục, tổng 128 MiB sau giải nén, mỗi mục 16 MiB. Giữ tệp đọc lỗi tại kho hạn chế quyền nếu nằm trong ngưỡng. Khách lẻ được chấp nhận. Trường hợp không xác định được tiền tệ, chiết khấu, tổng, hóa đơn liên quan hoặc nhiều phiên bản cần kiểm tra riêng. Chỉ lưu số dòng và các tổng trong chỉ mục, giữ chi tiết và danh tính người mua trong XML gốc.
4. C4 dùng Core/Packages.cs. Luôn đọc lại XML, kiểm tra SHA và tập khóa trước khi đổi tên thư mục tạm. Kết quả của một lần chạy có thể tạo lại, vẫn gồm bản từ các lượt trước còn khớp trạng thái. Thư mục xuất mới có hậu tố ngẫu nhiên, không ghi đè gói cũ.

## Hiệu chỉnh giao diện khi MISA thay đổi

- Đọc [chuyển phân hệ MISA](https://helpv4.meinvoice.vn/kb/huong-dan-chuyen-giao-dien-phat-hanh-hoa-don-sang-xu-ly-hoa-don-va-nguoc-lai/), [hướng dẫn tải tệp đã phát hành](https://helpv4.meinvoice.vn/kb/app2_tai_hoa_don_dien_tu_da_phat_hanh-2/) và [Playwright Download](https://playwright.dev/dotnet/docs/downloads). Luôn kiểm tra tài khoản và phiên bản được quyền sử dụng. Giữ ngưỡng 100 hoặc thấp hơn dù luồng tải lớn có thể dùng chuông.
- Chạy `dotnet run --project Checks -c Release -- inspect`. Người dùng tự đăng nhập, chọn doanh nghiệp và danh sách phát hành rồi mới nhập `check` trong terminal. Công cụ chỉ mô tả loại thành phần, lớp giao diện giới hạn và trạng thái nhận diện. Gõ `quit` để đóng phiên. Không thu log HTML, ảnh, cookie, URL, OCR đăng nhập hoặc API ẩn.
- Chỉnh Core/Surface.js theo nhãn, vai trò, tên cột và nút duy nhất. guard phải đọc đúng khu vực doanh nghiệp đang hoạt động. Chỉ bật thao tác khi đọc lại được các trường. Không nới kiểm tra miền, nút hoặc MST chỉ để vượt lỗi. Kiểm tra riêng bảng ảo, frame khác nguồn hoặc trang không cho hiển thị thông tin doanh nghiệp. Khi không tương thích, giữ cơ chế dừng và nhập thủ công.
- Cập nhật trang mô phỏng và test hành vi tương ứng. Chạy lại toàn bộ build, sau đó thử danh sách một ngày, so tổng, rồi mới cho phép người dùng tự tải kỳ nhỏ. Kiểm tra chuông với tác vụ cũ và khớp mã. Không tự gửi email hoặc nhận kết quả không rõ nguồn gốc.
