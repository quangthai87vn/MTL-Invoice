# MTL Invoice

**P6 · Quản trị hệ thống và lời mời dùng một lần** — [Quản trị và phân quyền](docs/P6-IMPLEMENTATION.md) · [Kết quả kiểm thử](docs/P6-TEST-REPORT.md) · [Docker và Ubuntu](docs/P6-DEPLOYMENT.md) · [Chuyển quyền P5](docs/P6-MIGRATION.md) · [Sao lưu và quay lui](docs/P6-ROLLBACK.md)

Nhánh `main` dùng P6. Xem [cách tạo và gửi liên kết mời](docs/P6-DEPLOYMENT.md#chuyển-lời-mời). Khi nâng từ P5, cần sao lưu trước khi chuyển phiên bản. Người dùng phải đăng nhập lại. Admin công ty giữ phạm vi cũ cho đến khi được duyệt chuyển quyền riêng.

MTL Invoice thu thập hóa đơn điện tử đầu vào, giữ nguyên tệp XML và xuất Excel theo từng hộp thư nhận. Mỗi tệp có hai sheet **Hóa đơn** và **Hàng hóa**, sắp từ cũ đến mới theo ngày lập trong XML.

Xem [hướng dẫn tải XML từ MISA và xác nhận VND](docs/XML-MISA-VND.md) khi nhận nhầm PDF hoặc khi XML thiếu trường `DVTTe`. Quản trị viên cần đối chiếu từng chứng từ trước khi xác nhận.

| Phiên bản | Cách lấy thư | Hướng dẫn |
|---|---|---|
| **Web trên Docker** | Đọc trực tiếp nhiều hộp thư qua IMAP TLS 993, chạy nền trên Ubuntu hoặc Docker Desktop | [Cài đặt, cập nhật và vận hành trên Ubuntu](docs/P6-DEPLOYMENT.md) |
| **Windows 1.5** | Đọc thư đã đồng bộ trong Thunderbird trên Windows x64 | [Vận hành trên Windows](docs/VAN-HANH.md) |

## Kiểm thử P6 trên Docker Desktop

```powershell
.\integration\test.ps1 -P6
.\integration\p5.ps1 -P6
```

Xem [điều kiện kiểm thử và cách chạy lại](docs/P6-TEST-REPORT.md#chạy-lại).

## Tài liệu các bản trước P0–P5

**Máy chủ Ubuntu có Docker** · [Cài mới từ GitHub](docs/UBUNTU.md#cai-moi) · [Chuyển kho trước P1](docs/UBUNTU.md#kho-cu) · [Sao lưu](docs/UBUNTU.md#sao-luu) · [Cập nhật](docs/UBUNTU.md#cap-nhat) · [Phục hồi](docs/UBUNTU.md#phuc-hoi)

> Nếu máy cũ có `.local/web_password` hoặc chỉ dùng mật khẩu Web chung, giữ nguyên bộ cài và dựng P5 song song. Không cập nhật trực tiếp bằng `git pull` hoặc `deploy/update.sh` lên kho cũ. Bản mới cần PostgreSQL, tài khoản cá nhân và bước xác nhận nguồn lịch sử theo MST.

[Báo cáo P0](docs/P0.md) và [bảng đối chiếu dữ liệu](docs/P0-DU-LIEU.md) mô tả mốc trước khi chuyển đổi.

Xem [nghiệm thu và thí điểm một công ty P5](docs/P5.md), [giao diện và kiểm thử P4](docs/P4.md), [sổ hóa đơn, đối soát và xuất Excel P3](docs/P3.md), [đồng bộ và nhập lịch sử P2](docs/P2.md), [tài khoản P1](docs/P1.md) và [Docker](docs/DOCKER.md). Sổ mới tách theo công ty, kiểm tra MST bên mua và giữ XML gốc. Chỉ Super Admin được cấu hình IMAP, duyệt nguồn cũ và truy cập **Kho hóa đơn chung**. Windows và kho chung vẫn dùng bộ xuất Excel hiện hữu. P3 xuất toàn bộ kết quả lọc, toàn công ty hoặc từng hộp thư đúng quyền, tách tệp theo tiền tệ.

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

## Bản Windows với Thunderbird

[Hướng dẫn vận hành](docs/VAN-HANH.md) · [Cách đọc bảng Excel](docs/EXCEL.md) · [Biên dịch và kiểm thử](docs/PHAT-TRIEN.md)

![Màn hình chính với các chỉ số, danh sách hóa đơn và chọn Email nguồn](docs/images/tong-quan.png)

*Ảnh minh họa dùng dữ liệu giả lập. Tất cả địa chỉ trong ví dụ thuộc miền example.org.*

### Bắt đầu

1. **Chuẩn bị Thunderbird.** Đồng bộ nội dung thư và tệp đính kèm xuống máy. Phiên bản này đọc tệp `INBOX` dạng mbox của tài khoản IMAP hoặc POP3.
2. **Chuẩn bị chương trình.** Nếu đã có bản đóng gói, giải nén toàn bộ và giữ thư mục `.playwright` cạnh `MTLInvoice.exe`. Nếu tải mã nguồn GitHub, hãy [biên dịch bản Windows](docs/PHAT-TRIEN.md) bằng .NET SDK 10.
3. **Mở `MTLInvoice.exe`.** Với cấu hình mặc định, ứng dụng quét ngay tất cả hộp thư tìm thấy từ ngày 01/01/2026. Xem [cách cấu hình trước lần quét đầu](docs/VAN-HANH.md#truoc-khi-quet) nếu cần giới hạn tài khoản hoặc tắt truy cập trang tra cứu.
4. **Xem kết quả.** Tại **Email nguồn**, chọn hộp thư nhận rồi bấm **Mở Excel riêng**. Chọn **Tất cả hộp thư** để mở **Excel tổng hợp**. Mục **Cần kiểm tra** liệt kê những thư cần xem lại trong Thunderbird.

### Kết quả sau một lượt quét

| Bạn muốn | Thao tác | Kết quả |
|---|---|---|
| Lấy tệp XML gốc | Chọn hóa đơn và bấm **Xem vị trí tệp** | Explorer chọn đúng XML trong thư mục năm và tháng |
| Xem tệp của một hộp thư | Chọn `ketoan@example.org` tại **Email nguồn** | `Hóa đơn - ketoan@example.org.xlsx` |
| Xem toàn bộ kho | Chọn **Tất cả hộp thư** | `Hóa đơn.xlsx` |
| Lập báo cáo theo kỳ hoặc nhà cung cấp | Áp dụng **Bộ lọc** rồi bấm **Xuất Excel theo lọc** | Bản sao độc lập, tên do người dùng chọn |

Mỗi tệp Excel có hai sheet **Hóa đơn** và **Hàng hóa**, sắp theo ngày lập trong XML từ cũ đến mới. Một XML giống hệt nhau được tính một lần trong bảng tổng hợp, ngay cả khi hai hộp thư cùng nhận. Tệp của từng hộp thư vẫn thể hiện hóa đơn đó.

### Phạm vi hoạt động trên Windows

- Chương trình đọc thư cục bộ, không cần mật khẩu email. Thunderbird chịu trách nhiệm nhận và đồng bộ thư mới. Đóng MTL Invoice sẽ dừng lịch quét.
- Khi bật **Tự quét mỗi 5 phút**, lượt tiếp theo bắt đầu khoảng 5 phút sau khi lượt trước kết thúc.
- Tệp XML và ZIP đính kèm được ưu tiên. Khi bật **Tải qua liên kết**, ứng dụng có thể dùng Microsoft Edge để tra cứu qua MISA meInvoice, Bkav eHoadon, Mắt Bão, EasyInvoice, eHoaDonDienTu và VNPT.
- **Lưu ý trước khi chạy.** Tùy chọn tải qua liên kết bật mặc định. Trang tra cứu tương ứng có thể nhận mã hóa đơn, địa chỉ email và các tham số có trong liên kết. Dữ liệu thực tế nằm trong thư mục lưu đã chọn trên máy.
- Ứng dụng kiểm tra cấu trúc XML. Việc xác minh chữ ký số và tình trạng hóa đơn tại cơ quan thuế nằm ngoài phạm vi của công cụ.

## Tài liệu

| Tài liệu | Nội dung |
|---|---|
| [Máy chủ Ubuntu](docs/UBUNTU.md) | Cài từ GitHub, chuyển kho cũ, vận hành hằng ngày, cập nhật và quay lui |
| [Docker Desktop và gói nguồn](docs/DOCKER.md) | Cài từ tệp nén, IMAP, truy cập từ xa, sao lưu và khôi phục |
| [Vận hành và xử lý sự cố](docs/VAN-HANH.md) | Thiết lập, chọn hộp thư, lịch quét, lọc, đối chiếu, sao lưu và phục hồi |
| [Dữ liệu Excel](docs/EXCEL.md) | Ánh xạ từng cột từ XML, cách tính tổng, hóa đơn trùng và hóa đơn đến muộn |
| [Phát triển](docs/PHAT-TRIEN.md) | Biên dịch, kiểm thử ngoại tuyến, đóng gói, cấu trúc mã và các lệnh chẩn đoán |
