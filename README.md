# MTL Invoice

**[Collector C5 · Hướng dẫn vận hành](collector/VAN-HANH.md)** · [Cài đặt và nâng cấp](collector/VAN-HANH.md#cài-đặt-và-nâng-cấp) · [Nhập dữ liệu 1.5](collector/VAN-HANH.md#nhập-dữ-liệu-mtl-invoice-15) · [Chuyển máy](collector/VAN-HANH.md#sao-lưu-và-chuyển-máy)

| Nhu cầu | Ứng dụng | Nguồn dữ liệu |
| --- | --- | --- |
| Quản lý hóa đơn đầu vào và đầu ra của nhiều công ty trên Windows | [MTL Invoice Collector C5](#windows-collector) | IMAP trực tiếp, Thunderbird, Viettel S-Invoice, MISA meInvoice, XML và ZIP |
| Tiếp tục làm việc với kho Thunderbird của bản 1.5 | [MTL Invoice 1.5](#windows-email) | INBOX đồng bộ trên máy |
| Quét thư mua vào trên máy chủ và phân công kế toán | [MTL Invoice Web P6](#web-docker) | Hộp thư IMAP do máy chủ kết nối |

Ba ứng dụng lưu dữ liệu riêng. Collector có thể nhập bản sao XML từ kho 1.5 theo MST người mua. Web P6 có quy trình nhập lịch sử riêng. Không đưa ZIP XML bán ra vào sổ mua vào.

<a id="windows-collector"></a>

## Windows · MTL Invoice Collector C5

**5.6.2 · Windows x64 · Viettel API r5.4.1** · [Mã nguồn và cách đóng gói](collector/) · [Sổ tay kế toán](collector/VAN-HANH.md)

Chạy `MTL.Invoice.Collector-5.6.2-win-x64-Setup.exe` để cài cho người dùng Windows hiện tại. Sau khi cài hoặc nâng cấp, mở **MTL Invoice Collector** từ Desktop hoặc menu Start. Nếu dùng ZIP, giải nén toàn bộ và mở `MTL-Collector\MTL.Invoice.Collector.exe`. Có thể đọc sổ tay ngoại tuyến ngay trong **Hướng dẫn → Mở hướng dẫn vận hành**.

Bản Setup từ 5.6.1 tự tải bản ổn định đã ký trên GitHub và cài khi đóng ứng dụng. Vào **… → Cập nhật phần mềm** để kiểm tra hoặc đổi tùy chọn. Cần cài Setup một lần khi nâng từ 5.6.0 trở về trước. Bản ZIP kiểm tra thủ công.

1. Vào **Công ty & kết nối**. Chọn hồ sơ theo MST, bao gồm hậu tố chi nhánh, rồi chọn thư mục cha lưu dữ liệu. Trong cùng thư mục cha, mỗi công ty có kho mua vào và kho Viettel riêng.
2. Với **hóa đơn đầu vào**, thêm nguồn **Email**, ưu tiên IMAP trực tiếp hoặc chọn Thunderbird trên máy. Bấm **Áp dụng kết nối → Lưu công ty → Hóa đơn đầu vào → Quét email**. Kiểm tra từng nguồn trong **Kết quả quét**. Mở **Thiếu tệp → Tải bù** để kiểm tra các PDF chưa có.
3. Mở **Danh bạ** để tra theo MST người bán và email gửi. Một địa chỉ có thể gửi thay nhiều doanh nghiệp. Trong **Cổng tra cứu**, xác minh tên miền mới với người bán trước khi cấp quyền cho đúng cặp email và tên miền.
4. Với **hóa đơn đầu ra**, thiết lập **Viettel S-Invoice**, thử một ngày có dữ liệu rồi chọn **Hóa đơn đầu ra → Tải hóa đơn** để ghi vào kho. Dùng **… → Web và tệp** cho MISA, Viettel Web hoặc XML/ZIP có sẵn.
5. Mở **Cần kiểm tra**, chọn đúng chiều và xem từng lý do. Khi lập bảng kê tháng, xuất theo bộ lọc trên mọi trang. Trước khi bàn giao đầu ra, kiểm tra cả phạm vi kỳ, các cặp hóa đơn thay thế và số XML thực sự trong gói.

| Cần tra cứu | Tài liệu |
| --- | --- |
| Ngày nhận thư, ngày lập, trùng XML và liên kết chờ tải | [Kiểm tra đầu vào](collector/VAN-HANH.md#quét-và-kiểm-tra-đầu-vào) · [Danh bạ và cổng mới](collector/VAN-HANH.md#danh-bạ-nhà-cung-cấp-và-cổng-mới) |
| Chọn báo cáo theo kỳ hoặc theo từng hộp thư | [Excel đầu vào](collector/VAN-HANH.md#xuất-excel-đầu-vào) |
| So hóa đơn đã phát hành và tải bù | [Viettel và MISA](collector/HUONG-DAN.md) · [Tệp và bảng kê](collector/C5.md) |
| Bàn giao chứng từ bán ra | [Đối chiếu XML và ZIP](collector/DOI-CHIEU.md) · [Excel đầu ra](collector/XUAT-EXCEL.md) |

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
| Windows · Collector | Dùng PowerShell 7 và .NET SDK 10 trên Windows x64. Từ thư mục gốc chạy `.\collector\build.ps1` cho ZIP, thêm `-Installer` với Inno Setup 6 để tạo cả bộ cài EXE | Lấy gói và SHA-256 trong `collector/dist/<thời điểm>/`. Xem [kiểm thử C5](collector/NGHIEM-THU-C5.md) và [kiểm thử Excel](collector/NGHIEM-THU-EXCEL.md) |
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
