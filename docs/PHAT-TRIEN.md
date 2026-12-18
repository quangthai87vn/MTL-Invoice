# Biên dịch, kiểm thử và bảo trì

[Trang chính](../README.md) · [Hướng dẫn vận hành](VAN-HANH.md) · [Dữ liệu Excel](EXCEL.md)

## Kiểm thử Web trên Docker

Đọc [nghiệm thu P5](P5.md). Chạy riêng `.\integration\test.ps1 -P5` để diễn tập cập nhật, sao lưu, phục hồi và quay lui trong ba dự án Docker Desktop cục bộ. Cần Git Bash, Python 3.10+, PowerShell 7, Docker Compose hỗ trợ `!reset` và gói gốc `.work/p4-release/MTL-Invoice-Web-Docker.tar.gz` có SHA-256 ghi tại P5. Bài thử này bổ sung cho các bài Web, HTML mẫu và WPF dưới đây. Tệp `evidence/summary.csv` nằm trong thư mục thử được in ra sau khi hoàn tất. Không tải toàn bộ thư mục thử lên Git.

Đọc [giao diện P4](P4.md). Lệnh `.\integration\test.ps1 -P4` chạy cả P3 rồi thử giao diện P4 với bốn vai trò trên Chromium. Lệnh `.\integration\package-test.ps1 -FromP3` cần gói P3 gốc đã ghim SHA-256 trong `.work/p3-release`. P4 dùng chung định dạng sao lưu P3.

Đọc [sổ hóa đơn P3](P3.md). Chạy `.\integration\test.ps1 -P3` với Python 3.10 trở lên, Docker Desktop và PowerShell 7. Tùy chọn `-ApiOnly` cùng `-P3` bỏ qua phần trình duyệt khi chẩn đoán API. Chạy `.\integration\package-test.ps1 -FromP2` để thử nâng cấp từ gói nguồn P2 đã ghim SHA-256 trong `.work/p2-release`, kiểm tra dữ liệu đã có, sao lưu và phục hồi theo định dạng P3.

Đọc [đồng bộ và nhập lịch sử P2](P2.md). Chạy `.\integration\test.ps1 -P2` riêng để kiểm tra IMAP, xử lý ZIP, nhập, cách ly, giao diện, PostgreSQL và khôi phục. Khi có đúng gói P1 đã lưu cục bộ ở `.work/p1-release`, thêm `-FromP1` cho `.\integration\package-test.ps1` để thử nâng cấp từ gói đó. Script kiểm tra SHA-256 trước khi dùng.

Đọc [vận hành P1](P1.md). Dùng PowerShell 7 và Docker Desktop Linux containers trên máy cục bộ. Lệnh `.\integration\test.ps1 -P1` chạy riêng 13 nhóm ca quyền với PostgreSQL, Chromium, CLI và IMAP giả. Ảnh giao diện ở `.work/mtl-invoice-fixture-…/screens`. Lệnh `.\integration\package-test.ps1` cần thêm Git Bash của Git for Windows, thử gói nguồn trong hai dự án không mở cổng, bao gồm khởi tạo, cập nhật và phục hồi. Không dùng Docker context từ xa. Các tệp dưới `.work` có thể chứa bí mật giả, không đưa vào Git.

Sau khi sửa mô hình, tạo migration trong `web/Migrations` bằng công cụ `dotnet-ef` cùng phiên bản EF Core. Kiểm tra `dotnet restore web --locked-mode`, `dotnet build web --no-restore` và `dotnet ef migrations has-pending-model-changes --project web --no-build`. Factory thiết kế không mở DB thật.

Xem [báo cáo P0](P0.md), [đối chiếu dữ liệu và phục hồi](P0-DU-LIEU.md) cùng [kế hoạch P1](P1-KE-HOACH.md). Chạy thêm `.\integration\test.ps1 -P0` với Python 3.10+ và Docker Compose hỗ trợ `!reset` để thử bộ 51 hóa đơn, kiểm tra nội dung Excel và phục hồi volume giả. Thêm `-Demo` để đối chiếu hai lần xuất trong Chromium ngoại tuyến với [HTML mẫu của bộ thử](../integration/fixtures/MTL-Invoice-Demo.html). Bản này đã thay thông tin hiển thị của tài khoản quản trị mẫu. Hai tài liệu tham chiếu gốc trong `docs/giai doan 1` chỉ lưu cục bộ, không cần khi chạy bản Git. Tệp kết quả chỉ chứa dữ liệu giả, nằm trong `.work`.

Chạy `.\integration\test.ps1` trong PowerShell với Docker Desktop đang chạy Linux containers. Script tạo một dự án riêng, dùng mạng nội bộ và máy chủ IMAP TLS mô phỏng. Kiểm tra đăng nhập, quét ba hộp thư, lọc, tải XML và Excel, giao diện Chromium và khôi phục khi tắt tự quét. Khi kết thúc, script dọn các volume của dự án thử vừa tạo. Xem [triển khai Ubuntu](DOCKER.md) để đóng gói bản Web.

## 1. Chuẩn bị mã nguồn

Sử dụng Windows x64, Git, PowerShell và .NET SDK 10. Dự án WPF nằm trong `app`. Dự án `tests` là chương trình kiểm thử chạy từ dòng lệnh. Không cần hộp thư thật để biên dịch hoặc chạy bộ kiểm thử mặc định.

```powershell
git clone https://github.com/quangthai87vn/MTL-Invoice.git
Set-Location -LiteralPath .\MTL-Invoice
dotnet --version
dotnet restore tests
dotnet build tests -c Release --no-restore
```

Lệnh khôi phục dự án kiểm thử cũng khôi phục dự án ứng dụng được tham chiếu. Máy cần truy cập được nguồn gói NuGet đã cấu hình hoặc có sẵn gói trong bộ nhớ đệm. Các phiên bản gói được ghi tại [MTLInvoice.csproj](../app/MTLInvoice.csproj) và [packages.lock.json](../app/packages.lock.json).

## 2. Kiểm thử ngoại tuyến

```powershell
dotnet run --project tests -c Release --no-build
dotnet run --project tests -c Release --no-build -- --render
```

Lệnh đầu tạo hộp thư mbox, XML và ZIP giả lập trong thư mục tạm. Lệnh sau kiểm tra giao diện WPF và ghi ảnh minh họa vào `.work`. Mỗi kiểm tra thành công in một dòng `PASS`. Khi có lỗi, kiểm tra mã thoát và dòng báo lỗi đầu tiên trước khi đóng gói.

Các trường hợp nên kiểm tra lại khi sửa chương trình

- Một thư có cả XML và liên kết, nhiều tệp trong ZIP, XML không hợp lệ, thư đã xóa hoặc thiếu ngày gửi.
- Hai hộp thư cùng nhận một XML, hai bản sao của cùng URL, thư mục không còn đọc được và hộp thư mới chưa có hóa đơn.
- Tệp của một hộp thư đang bị Excel khóa. Sau khi đóng tệp, lần quét sau vẫn cập nhật các XML đã nhận.
- Hóa đơn đến muộn, mã số có số 0 đầu, chiết khấu, làm tròn và số tiền không khớp phép cộng.
- Cùng lúc lọc mã hàng và thuế suất, đổi Email nguồn, xóa bộ lọc, xuất bản riêng và kiểm tra tệp tổng hợp không bị ghi đè.

## 3. Tạo bản Windows x64

Chạy lệnh tại thư mục gốc của kho.

```powershell
dotnet publish app -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -o ".\artifacts\MTL Invoice"
Get-ChildItem -Force -LiteralPath ".\artifacts\MTL Invoice"
Test-Path -LiteralPath ".\artifacts\MTL Invoice\.playwright\node\win32_x64\node.exe"
```

Kết quả cần có `MTLInvoice.exe` và thư mục `.playwright`. Lệnh cuối phải trả về `True`. Khi chuyển sang máy khác, giữ nguyên thư mục chương trình và các thông báo bản quyền áp dụng cho thành phần phân phối kèm. Nếu nén ZIP, kiểm tra thư mục ẩn `.playwright` vẫn còn sau khi giải nén.

Để kiểm tra khả năng mở Edge mà không quét thư, chạy lệnh sau trên máy đã cài Microsoft Edge.

```powershell
$check = Start-Process -FilePath ".\artifacts\MTL Invoice\MTLInvoice.exe" -ArgumentList "--check-edge" -Wait -PassThru -WindowStyle Hidden
$check.ExitCode
```

Mã 0 biểu thị khởi chạy được trình duyệt. Mã 1 cho biết cần kiểm tra Edge hoặc bộ điều khiển đi kèm. Kiểm tra này chưa xác nhận từng trang tra cứu đang hoạt động.

**Chạy giao diện với dữ liệu thật.** Tất cả bản chạy dưới cùng người dùng Windows đọc chung `%LOCALAPPDATA%\MTLInvoice\settings.json`. Đóng phiên MTL Invoice đang dùng trước khi chạy bản mới. Kiểm tra [cấu hình lần đầu](VAN-HANH.md#truoc-khi-quet) trước khi mở. Khi chưa có cấu hình, chương trình tự quét các hộp thư đã đồng bộ và có thể mở các liên kết hỗ trợ ngay khi khởi động.

## 4. Luồng xử lý

```mermaid
flowchart TD
    A["Đọc cấu hình và tìm INBOX"] --> B["Lọc theo hộp thư và ngày email"]
    B --> C{"Có XML hợp lệ trong thư hoặc ZIP?"}
    C -->|Có| F["Lưu XML gốc và ghi nhận hộp thư"]
    C -->|Không| D{"Có liên kết được hỗ trợ?"}
    D -->|Có| E["Đối chiếu chỉ mục hoặc tải qua Edge nếu được bật"]
    E -->|Có XML| F
    E -->|Chưa lấy được| G["Cần kiểm tra"]
    D -->|Thư nghi là hóa đơn| G
    F --> H["Gộp bản giống hệt theo SHA-256"]
    H --> I["Đọc XML trong kho, sắp theo ngày lập"]
    I --> J["Excel riêng theo từng hộp thư"]
    I --> K["Excel tổng hợp"]
```

| Mã nguồn | Trách nhiệm |
|---|---|
| [App.xaml.cs](../app/App.xaml.cs) | Khởi động WPF, ngăn mở nhiều phiên, kiểm tra Edge |
| [MainWindow.xaml.cs](../app/MainWindow.xaml.cs) | Đọc cài đặt, lập lịch, hiển thị chỉ số, chọn nguồn và mở tệp |
| [Mail.cs](../app/Mail.cs) | Tìm hồ sơ Thunderbird, phân tích mbox bằng MimeKitLite, nhận diện URL trong HTML và văn bản |
| [Sync.cs](../app/Sync.cs) | Điều phối hộp thư, gộp yêu cầu trùng, tổng hợp kết quả và lên lịch thử lại |
| [PortalBrowser.cs](../app/PortalBrowser.cs) | Dùng Playwright với Edge, giới hạn miền HTTPS và thao tác chọn XML cho từng dịch vụ |
| [Invoice.cs](../app/Invoice.cs) | Nhận diện hóa đơn, đọc XML/ZIP, lưu bản gốc và đối chiếu chỉ mục |
| [MailboxWorkbook.cs](../app/MailboxWorkbook.cs) | Ghi lịch sử nhận theo hộp thư và cập nhật riêng từng tệp |
| [InvoiceWorkbook.cs](../app/InvoiceWorkbook.cs) và [InvoiceItems.cs](../app/InvoiceItems.cs) | Đọc dữ liệu, tạo hai sheet, công thức, tổng và bản sao lưu |
| [InvoiceFilter.cs](../app/InvoiceFilter.cs) | Kết hợp điều kiện theo hộp thư, chứng từ, người mua, người bán và dòng hàng |
| [Scenarios.cs](../tests/Scenarios.cs) và [ExcelCases.cs](../tests/ExcelCases.cs) | Kiểm tra nguồn thư giả lập, file tổng hợp, file riêng, giao diện và xuất Excel |

Mẫu [InvoiceTemplate.xlsx](../app/InvoiceTemplate.xlsx) được nhúng vào assembly khi biên dịch. Nếu thay mẫu, kiểm tra các vị trí dòng, ô tổng, kiểu ô và vùng lọc mà mã xuất đang dùng. Khi thay đổi bố cục cần xét cả mã phiên bản `Layout` trong `SaveManaged` để bảng cũ được cập nhật dù không có XML mới.

### Giới hạn và quy tắc lưu

- Mỗi XML tối đa 16 MiB. Gói đính kèm tối đa 32 MiB, ZIP tối đa 200 mục. Bộ đọc giới hạn cả tổng dung lượng các XML giải nén. Tệp trong ZIP được đọc trong bộ nhớ.
- Bộ đọc chặn DTD và không phân giải thực thể XML bên ngoài. Việc đọc được cấu trúc chưa xác nhận chữ ký số.
- Mỗi thư xét tối đa 10 liên kết được nhận diện. URL trùng được gộp trước khi mở trình duyệt. Khi bổ sung nhà cung cấp, kiểm tra cả đường dẫn, tên miền, tham số và trường hợp tên miền giả trong bộ kiểm thử.
- Mã băm liên kết dùng để tra chỉ mục. Mã băm nội dung XML dùng để loại bản giống hệt. XML được ghi qua tệp tạm. Bản XLSX mới được chuẩn bị riêng rồi mới thay bảng do ứng dụng quản lý.

## 5. Chẩn đoán với dữ liệu thật

Các tùy chọn sau nằm trong [tests/Program.cs](../tests/Program.cs). Chỉ dùng trên máy có quyền xử lý các hộp thư tương ứng. Đầu ra dùng thư mục `Hoa don XML` trong thư mục làm việc của chương trình kiểm tra. Các lệnh này không dùng phạm vi hộp thư đã chọn trong giao diện. Lệnh quét dùng mốc 01/01/2026.

| Tham số sau dấu `--` | Tác động |
|---|---|
| `--inventory-all` | Đọc các INBOX thật và đếm thư, XML, lỗi, liên kết theo dịch vụ. Có thể tạo thư mục đầu ra nếu chưa có. |
| `--excel` | Dựng hoặc cập nhật bảng tổng hợp từ XML trên đĩa. Không tái tạo lịch sử hộp thư nhận. |
| `--sync-all --local` | Đọc mọi INBOX, lưu tệp đính kèm, dùng bản đã lưu cho liên kết và cập nhật Excel. Không truy cập trang tra cứu. |
| `--sync-all` | Đồng bộ mọi INBOX, cho phép mở liên kết của các nhà cung cấp được hỗ trợ. |
| `--audit-mtl` | Kiểm tra một hộp thư được chỉ định, đối chiếu XML đã lưu với số trên tiêu đề khi nhận diện được. |
| `--sync-mtl --local` | Đồng bộ cục bộ một hộp thư chỉ định. Bỏ `--local` sẽ cho phép tra cứu trực tuyến. |

Hai tùy chọn có hậu tố `-mtl` cần biến môi trường `MTL_INVOICE_ACCOUNT` khớp đúng một tài khoản Thunderbird. Ví dụ dưới đây chỉ kiểm tra bộ nhớ đệm tại chỗ. Thay địa chỉ minh họa trước khi chạy.

```powershell
$env:MTL_INVOICE_ACCOUNT = "ketoan@example.org"
dotnet run --project tests -c Release --no-build -- --audit-mtl
```

Khi chia sẻ mã nguồn, kiểm tra `git diff --cached --stat` và `git diff --cached --check`. Giữ thư, dữ liệu thu được, mã tra cứu, cấu hình máy và ảnh chụp chứa thông tin thực bên ngoài kho. Ảnh minh họa cho tài liệu nên lấy từ dữ liệu giả lập của `--render`.
