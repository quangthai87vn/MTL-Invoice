# MTL Invoice

MTL Invoice gồm **ba ứng dụng độc lập**. Hãy chọn theo vai trò của doanh nghiệp trên hóa đơn và nơi bạn muốn lấy XML.

| Bạn cần làm gì? | Ứng dụng | Nguồn hóa đơn | Kết quả chính |
|---|---|---|---|
| Lấy hóa đơn **mua vào** trên máy kế toán | [Windows · MTL Invoice 1.5](#windows-email) | Thư đã đồng bộ trong Thunderbird | XML gốc, Excel tổng hợp và Excel riêng từng hộp thư |
| Lấy hóa đơn **bán ra** do doanh nghiệp phát hành | [Windows · MTL Invoice Collector C5](#windows-collector) | Viettel S-Invoice, MISA meInvoice hoặc tệp có sẵn | XML, đối chiếu theo hóa đơn, gói ZIP, Excel và CSV |
| Quét thư **mua vào** liên tục và phân công kế toán theo công ty | [Web · MTL Invoice P6 trên Docker](#web-docker) | Máy chủ kết nối trực tiếp với hộp thư qua IMAP | Sổ từng công ty, đối soát, xử lý ngoại lệ, Excel và nhật ký |

**Nếu thấy MISA ở cả hai nơi**, hãy nhìn xem ai bán hàng. Khi nhà cung cấp gửi liên kết meInvoice qua email cho bạn, dùng Windows 1.5 hoặc Web P6. Khi công ty bạn là bên bán và cần tải hóa đơn đã phát hành từ tài khoản MISA, dùng Collector C5.

Ba ứng dụng lưu dữ liệu riêng. Việc đổi kho, quét thư hoặc tải XML ở một ứng dụng không tự cập nhật hai ứng dụng còn lại. Web P6 có quy trình **Nhập lịch sử** cho kho mua vào tương thích. Gói ZIP bán ra của Collector chưa có chức năng nhập vào sổ Web P6.

<a id="windows-email"></a>

## Bản Windows với Thunderbird

**MTL Invoice 1.5** · Windows x64 · `MTLInvoice.exe` · [Mã nguồn](app/) · [Hướng dẫn vận hành](docs/VAN-HANH.md) · [Cách đọc Excel](docs/EXCEL.md)

Dùng khi kế toán đã nhận thư trong Thunderbird và muốn lưu chứng từ, lập bảng kê ngay trên máy. Ứng dụng đọc tệp `INBOX` dạng mbox của tài khoản IMAP hoặc POP3. Thunderbird chịu trách nhiệm tải thư mới. MTL Invoice không yêu cầu mật khẩu hộp thư.

> **Lưu ý khi mở lần đầu.** Theo mặc định, ứng dụng quét ngay tất cả hộp thư tìm thấy, lấy thư từ 01/01/2026 và cho phép tải qua liên kết. Trang tra cứu có thể nhận mã hóa đơn, địa chỉ email và tham số trong liên kết. Xem [cách giới hạn hộp thư, ngày bắt đầu hoặc tắt truy cập trang tra cứu](docs/VAN-HANH.md#truoc-khi-quet) trước khi chạy.

### Nhận và tìm hóa đơn

1. Đồng bộ đầy đủ nội dung thư và tệp đính kèm xuống Thunderbird. Giải nén toàn bộ bản Windows, giữ thư mục `.playwright` cạnh `MTLInvoice.exe` rồi chạy chương trình.
2. Ứng dụng ưu tiên XML và ZIP đính kèm. Khi bật **Tải qua liên kết**, ứng dụng có thể dùng Microsoft Edge để tra cứu MISA meInvoice, Bkav eHoadon, Mắt Bão, EasyInvoice, eHoaDonDienTu và VNPT.
3. Chọn **Email nguồn** theo địa chỉ hộp thư **nhận**. Dùng **Bộ lọc** để tìm theo ngày lập, số hóa đơn, ký hiệu, MST, nhà cung cấp, mặt hàng, thuế suất hoặc khoảng tiền.
4. Chọn **Xem vị trí tệp** để tìm XML theo năm và tháng. Với thư chưa lấy được XML, mở **Cần kiểm tra** và đối chiếu thư gốc trong Thunderbird. Nếu thư không xuất hiện, kiểm tra xem thư còn trong Hộp thư đến hay đã chuyển sang thư mục con hoặc Lưu trữ.

Khi bật **Tự quét mỗi 5 phút**, lượt tiếp theo bắt đầu khoảng 5 phút sau khi lượt trước kết thúc. Đóng ứng dụng sẽ dừng lịch quét.

### Chọn đúng bảng Excel

| Phạm vi | Thao tác | Tệp |
|---|---|---|
| Tất cả hộp thư | **Tất cả hộp thư → Excel tổng hợp** | `Hóa đơn.xlsx` |
| Một hộp thư nhận | **ketoan@example.org → Mở Excel riêng** | `Hóa đơn - ketoan@example.org.xlsx` |
| Một kỳ hoặc nhóm nhà cung cấp | **Bộ lọc → Xuất Excel theo lọc** | Bản sao độc lập, tự chọn tên |

Mỗi tệp có hai trang tính **Hóa đơn** và **Hàng hóa**, xếp từ cũ đến mới theo ngày lập trong XML. Khi hai hộp thư nhận cùng một XML, mỗi bảng riêng đều có hóa đơn đó. Bảng tổng hợp chỉ tính một lần.

[Ảnh màn hình với dữ liệu minh họa](docs/images/tong-quan.png) · [Sao lưu kho và cấu hình](docs/VAN-HANH.md#sao-luu) · [Xử lý sự cố](docs/VAN-HANH.md#su-co)

<a id="windows-collector"></a>

## Windows · MTL Invoice Collector C5

**Hóa đơn bán ra** · Windows x64 · `MTL.Invoice.Collector.exe` · [Mã nguồn](collector/) · [Viettel S-Invoice](collector/C5.md) · [MISA meInvoice](collector/HUONG-DAN.md)

Dùng để kiểm tra các hóa đơn doanh nghiệp đã phát hành. Collector đối chiếu **MST người bán**, mẫu số, ký hiệu và số hóa đơn. Bạn có thể thu thập từ cổng phát hành hoặc làm việc ngoại tuyến với tệp đã có.

### Từ danh sách đến XML

1. Giải nén toàn bộ gói Windows. Chạy `MTL-Collector\MTL.Invoice.Collector.exe`. Trong **Thu thập mới**, chọn nhà cung cấp, tên công ty và MST bán, giữ cả số 0 đầu và hậu tố chi nhánh. Dùng **Chọn kho…** để chọn thư mục cha riêng trên ổ NTFS cục bộ.
2. Chọn kỳ, mẫu số và ký hiệu. Với **Đăng nhập Web**, tự đăng nhập trong cửa sổ trình duyệt riêng rồi kiểm tra đúng doanh nghiệp. Collector không tự ký, phát hành, gửi cơ quan thuế hoặc thay đổi hóa đơn.
3. Chọn **Chỉ lập danh sách** để kiểm tra số hóa đơn và các trang nguồn. Bước này chưa tải XML hay tạo ZIP. Bỏ chọn và bấm **Thu thập XML** để nhận tệp. Nếu bị gián đoạn, mở lại đúng lượt trong **Lịch sử** và dùng **Thử lại phần thiếu**.
4. Mở **Đối chiếu XML** để so tiền trước thuế, thuế GTGT và tổng thanh toán với dữ liệu nguồn khi có. Mở chi tiết từng dòng để xem nguyên nhân thiếu tệp, khác số tiền hoặc cần kiểm tra.

| Nguồn | Cách sử dụng và điểm cần chú ý |
|---|---|
| **Viettel S-Invoice** | Nhập địa chỉ HTTPS cổng doanh nghiệp đã xác nhận, không kèm mã phiên. Mở **Hóa đơn đã phát hành**. Kỳ theo ngày phát hành có thể khác ngày lập trong XML. Tab **Theo Viettel** hiển thị gửi CQT, mã CQT, kê khai thuế và chuyển đổi. |
| **MISA meInvoice** | Vào **Phát hành hóa đơn** của đúng đơn vị và chọn đúng loại hóa đơn. Nếu MISA chuẩn bị tệp nền mà Collector chưa xác định được tệp của lượt đó, tải XML hoặc ZIP thủ công và dùng nguồn tệp. |
| **Tệp trên máy** | Đọc XML hoặc ZIP đã tải. Có thể kèm bảng kê CSV/XLSX để so danh sách kỳ vọng. Khi thiếu danh sách nguồn, số tệp đọc được chưa đủ để khẳng định đã thu đủ kỳ. |

Với Viettel, **Đọc lại mã từ kho** đọc trường `MCCQT` từ XML đã lưu. **Đồng bộ trạng thái Viettel** cần phiên Web của đúng đơn vị và cập nhật thông tin cho lượt đã có mà không tải lại toàn bộ XML. Nếu thiếu bằng chứng, xem chi tiết nguồn thay vì suy đoán theo màu biểu tượng.

### Kiểm tra và bàn giao

- **Kiểm tra kho** đối chiếu tệp với khóa hóa đơn và mã băm SHA-256. Cùng khóa nhưng khác nội dung cần kiểm tra. Trạng thái tệp và quan hệ **thay thế**, **bị thay thế**, **điều chỉnh** được theo dõi riêng.
- **Xem gói XML** cho biết tệp nào thực sự có trong ZIP. Số hóa đơn nguồn, số XML đạt kiểm tra và số tệp trong gói có thể khác nhau. Kiểm tra danh sách bị giữ lại và tùy chọn chỉ đóng gói tệp mới.
- **Xuất Excel** lấy toàn bộ kết quả lọc qua các trang hoặc các dòng được chọn. Mỗi tệp dùng một loại tiền và có hai trang tính **Hóa đơn**, **Hàng hóa**. Dùng **CSV** cho báo cáo đối chiếu.
- **Mở XML** đưa bạn đến thư mục chứa XML gốc. Ví dụ, nếu chọn kho tại `D:\BanRa`, XML Viettel nằm dưới `D:\BanRa\MTL-Collector-Store\VIETTEL\<MST>\<năm>\<tháng>\XML`. Năm và tháng lấy theo ngày lập trong XML.
- Khi đổi kho, tệp và lịch sử cũ vẫn ở kho trước. Đóng ứng dụng rồi sao lưu cả kho và `%LOCALAPPDATA%\MTL Invoice Collector`.

[Đọc trạng thái, đối chiếu XML và kiểm tra ZIP](collector/DOI-CHIEU.md) · [Xuất Excel bán ra](collector/XUAT-EXCEL.md) · [Kiểm thử MST và đổi kho](collector/NGHIEM-THU-MST-KHO.md)

<a id="web-docker"></a>

## Web · MTL Invoice P6 trên Docker

**Hóa đơn mua vào theo công ty** · [Mã nguồn](web/) · [Docker Compose](compose.yaml) · [Hướng dẫn sử dụng Web](docs/WEB.md) · [Cài đặt và cập nhật Ubuntu](docs/P6-DEPLOYMENT.md)

Máy chủ chạy ứng dụng ASP.NET Core và PostgreSQL. Người dùng làm việc qua trình duyệt. Khi dịch vụ và lịch quét đang hoạt động, máy chủ vẫn nhận hóa đơn dù đã đóng trình duyệt và tắt máy kế toán. Không cần cài Thunderbird hay chạy hai ứng dụng Windows trên máy chủ.

1. **Quản trị viên** tạo công ty theo MST bên mua, thử kết nối IMAP TLS cổng 993, chọn ngày bắt đầu, lịch quét và phạm vi tải liên kết. Mời nhân viên bằng [liên kết dùng một lần](docs/P6-DEPLOYMENT.md#chuyển-lời-mời) và phân quyền theo từng công ty.
2. **Máy chủ** đọc thư, lấy XML từ tệp đính kèm, ZIP hoặc liên kết được phép. Hệ thống kiểm tra MST bên mua, lưu nguồn nhận và phát hiện trùng. Mở **Lịch sử quét** để xem kết quả từng lần.
3. **Kế toán** chọn công ty, kiểm tra **Tổng quan** và **Hóa đơn đầu vào**, tải XML gốc, ghi chú và chuyển trạng thái đối soát. Kiểm tra **Thư cần xử lý** khi có thư chưa lấy được chứng từ. Quản trị viên xem thêm **Cách ly XML**.
4. **Xuất Excel** theo công ty, hộp thư hoặc bộ lọc trên tất cả các trang. Khi có nhiều loại tiền, hệ thống tách tệp theo đồng tiền. Quản trị viên có thể chọn **Công ty → Xuất nhiều công ty** để nhận ZIP cho tối đa 30 công ty mỗi lượt.

Xem [quyền của bốn vai trò](docs/WEB.md#phan-quyen), [cách xử lý chênh lệch](docs/WEB.md#chenh-lech) và [tra cứu MISA, xác nhận VND khi XML thiếu tiền tệ](docs/XML-MISA-VND.md).

## Cài đặt từ mã nguồn và bảo trì

| Thành phần | Cách bắt đầu | Kiểm tra và cập nhật |
|---|---|---|
| Windows · Email | Dùng .NET SDK 10 trên Windows x64 theo [hướng dẫn biên dịch](docs/PHAT-TRIEN.md) | [Sao lưu chỉ mục, cấu hình và XML](docs/VAN-HANH.md#sao-luu) |
| Windows · Collector | Dùng PowerShell 7 và .NET SDK 10 trên Windows x64. Từ thư mục gốc chạy `.\collector\build.ps1` | Lấy `MTL.Invoice.Collector-win-x64.zip` trong `collector/dist/<thời điểm>/`. Xem [kiểm thử C5](collector/NGHIEM-THU-C5.md) và [kiểm thử Excel](collector/NGHIEM-THU-EXCEL.md) |
| Web Docker · P6 | [Cài mới tách biệt](docs/P6-DEPLOYMENT.md#cài-mới-tách-biệt-với-bản-đang-chạy) hoặc [nâng từ P5](docs/P6-DEPLOYMENT.md#nâng-cấp-tại-chỗ-từ-p5) | [Quản trị P6](docs/P6-IMPLEMENTATION.md) · [Chuyển quyền](docs/P6-MIGRATION.md) · [Sao lưu và quay lui](docs/P6-ROLLBACK.md) |

> **Trước khi nâng Web**, sao lưu dữ liệu và khóa. Sau khi nâng từ P5, người dùng đăng nhập lại. Admin công ty cũ giữ phạm vi đã phân công cho đến khi được duyệt chuyển quyền. Với bản dùng mật khẩu chung hoặc còn `.local/web_password`, giữ nguyên bộ cài cũ và dựng hệ thống mới tách biệt. Không chạy `git pull` hoặc `deploy/update.sh` trực tiếp trên kho đó.

Các chức năng kiểm tra cấu trúc, mã băm và đối soát giúp phát hiện sai lệch trong dữ liệu. Chúng không xác minh chữ ký số hoặc tình trạng pháp lý của hóa đơn tại cơ quan thuế.

## Kiểm thử P6 trên Docker Desktop

Chạy từ thư mục gốc với môi trường thử riêng. Xem [báo cáo kiểm thử P6](docs/P6-TEST-REPORT.md) và [điều kiện để chạy lại](docs/P6-TEST-REPORT.md#chạy-lại).

```powershell
.\integration\test.ps1 -P6
.\integration\p5.ps1 -P6
```

## Tài liệu các bản trước P0–P5

Các liên kết dưới đây phục vụ tra cứu hệ thống cũ. Khi vận hành P6, áp dụng [hướng dẫn triển khai P6](docs/P6-DEPLOYMENT.md) và [phân quyền P6](docs/P6-IMPLEMENTATION.md).

- [P0 · Khảo sát](docs/P0.md) · [Đối chiếu dữ liệu](docs/P0-DU-LIEU.md) · [P1 · Tài khoản](docs/P1.md) · [P2 · Đồng bộ và nhập lịch sử](docs/P2.md)
- [P3 · Sổ hóa đơn và Excel](docs/P3.md) · [P4 · Giao diện](docs/P4.md) · [P5 · Thí điểm một công ty](docs/P5.md)
- [Docker Desktop và gói nguồn cũ](docs/DOCKER.md) · [Ubuntu](docs/UBUNTU.md) · [Cài từ GitHub](docs/UBUNTU.md#cai-moi) · [Chuyển kho cũ](docs/UBUNTU.md#kho-cu) · [Sao lưu](docs/UBUNTU.md#sao-luu) · [Cập nhật](docs/UBUNTU.md#cap-nhat) · [Phục hồi](docs/UBUNTU.md#phuc-hoi)

<details>
<summary>Chạy lại bộ kiểm thử các bản cũ</summary>

Để kiểm thử trên Docker Desktop tại Windows với dữ liệu giả, chạy từng lệnh từ thư mục repo.

```powershell
.\integration\test.ps1 -P4
.\integration\test.ps1 -P2
.\integration\test.ps1 -P1
.\integration\test.ps1
.\integration\test.ps1 -P0 -Demo
.\integration\test.ps1 -P5
```

Xem [điều kiện kiểm thử](docs/PHAT-TRIEN.md) về Python, HTML ngoại tuyến và gói nguồn P4 đúng mã băm. Bài `-P5` cần gói P4 lưu riêng, không đi kèm bản Git.

</details>
