# MTL Invoice Web P6 · Hóa đơn mua vào trên Docker

[Chọn ứng dụng](../README.md) · [Cài đặt và cập nhật Ubuntu](P6-DEPLOYMENT.md) · [Quản trị hệ thống](P6-IMPLEMENTATION.md) · [Sao lưu và phục hồi](P6-ROLLBACK.md)

Web P6 dành cho nhóm dùng chung sổ hóa đơn mua vào. Máy chủ đọc hộp thư qua IMAP, lưu XML và tổ chức sổ theo **MST người mua**. Các máy kế toán chỉ cần trình duyệt để làm việc trên cùng hệ thống.

Nếu cần đọc thư đã đồng bộ trong Thunderbird, xem [Windows 1.5](VAN-HANH.md). Để nhận hóa đơn **bán ra** từ tài khoản phát hành, dùng [Collector C5](../collector/C5.md). Hai ứng dụng Windows lưu kho riêng trên máy.

## Bắt đầu theo công việc

| Người sử dụng | Việc cần làm | Mở hướng dẫn |
|---|---|---|
| Quản trị viên | Mời nhân viên, tạo công ty, nối hộp thư, đặt lịch | [Quyền và lời mời](#phan-quyen) · [Kết nối IMAP](#ket-noi) |
| Kế toán | Kiểm tra kỳ, xử lý thư, đối soát, tải tệp | [Làm việc hằng ngày](#hang-ngay) · [Xuất Excel](#excel) |
| Người đối chiếu số liệu | Tìm hóa đơn thiếu hoặc khác tổng | [Kiểm tra chênh lệch](#chenh-lech) |
| Người phụ trách máy chủ | Dựng máy chủ, nhập kho cũ, sao lưu trước khi cập nhật | [Vận hành Docker](#docker) · [Nhập lịch sử](#lich-su) |

<a id="phan-quyen"></a>

## 1. Phân quyền và mời người dùng

| Vai trò P6 | Phạm vi | Thao tác chính |
|---|---|---|
| **Super Admin** | Mọi công ty, kể cả công ty tạo sau | Quản trị hệ thống và người dùng, gồm cả Super Admin khác. Luôn duy trì ít nhất một Super Admin có xác thực hai bước hoạt động. |
| **Admin** | Mọi công ty, kể cả công ty tạo sau | Quản lý công ty, IMAP, quét, nhập lịch sử, cách ly, kho cũ, nhật ký và xuất báo cáo. Quản lý nhân viên và Admin khác. Không quản lý Super Admin hoặc tự đổi quyền. |
| **Kế toán** | Từng công ty được phân công | Xem và đối soát hóa đơn, ghi chú, xử lý thư, tải XML và xuất Excel trong phạm vi được giao. |
| **Chỉ xem** | Từng công ty được phân công | Xem hóa đơn, hàng hóa và số liệu được phép. Không sửa dữ liệu, tải XML hoặc xuất Excel. |

Một nhân viên có thể làm **Kế toán** tại công ty A và **Chỉ xem** tại công ty B. Tài khoản Admin công ty cũ từ P5 giữ phạm vi cũ cho đến khi được [duyệt chuyển quyền](P6-MIGRATION.md).

### Tạo và nhận lời mời

1. Quản trị viên đăng nhập tại địa chỉ HTTPS mà người nhận cũng truy cập được. Địa chỉ `127.0.0.1` chỉ dùng trên cùng máy.
2. Vào **Người dùng → Thêm người dùng**. Nhập email đăng nhập, chọn vai trò và công ty phù hợp. Xác nhận lý do và mã xác thực của chính người quản trị.
3. Chọn **Sao chép liên kết** và gửi riêng cho đúng người nhận. Ứng dụng chưa tự gửi email. **ID lời mời** chỉ để tra cứu quản trị.
4. Người mới mở liên kết để tạo tài khoản. Người đã có tài khoản đăng nhập đúng email trước khi nhận thêm phân công. Tài khoản quản trị cần thiết lập xác thực hai bước bằng mã TOTP.
5. Liên kết dùng một lần, hạn gốc 48 giờ. Nếu mất liên kết còn hạn, mở **Người dùng → Lời mời → Tạo lại liên kết**. Mã cũ mất hiệu lực, hạn gốc giữ nguyên. Nếu đã hết hạn, tạo lời mời mới.

Xem [cách chuyển lời mời và xử lý các lời mời chỉ có ID](P6-DEPLOYMENT.md#chuyển-lời-mời).

<a id="ket-noi"></a>

## 2. Tạo công ty và kết nối hộp thư

1. Vào **Công ty → Thêm công ty**. Nhập tên, MST bên mua và địa chỉ dự kiến nhận hóa đơn. Giữ số 0 đầu và hậu tố chi nhánh. Email đăng nhập Web có thể khác email nhận hóa đơn.
2. Dùng **Tiếp tục** hoặc vào **Cấu hình email → Quản lý**. Khai báo hộp thư đã có, máy chủ và thông tin đăng nhập IMAP. Thử kết nối TLS cổng 993. Máy chủ cần truy cập được hộp thư `INBOX`.
3. Kiểm tra lại công ty và nhập lại MST trước khi xác nhận. Chọn ngày bắt đầu nhận thư, chế độ quét thủ công, tự động hoặc tạm dừng. Với lịch tự động, đặt chu kỳ 1–1.440 phút. Có thể tắt tải liên kết, chỉ dùng MISA hoặc cho phép cả sáu cổng được hỗ trợ. Khi truy cập cổng, nhà cung cấp có thể nhận thông tin tra cứu trong đường dẫn.
4. Sau khi lưu, dùng **Quét ngay** nếu cần kiểm tra lượt đầu. Xem **Lịch sử quét** rồi mở **Hóa đơn đầu vào** và **Thư cần xử lý** của đúng công ty.

Máy chủ đọc thư ở chế độ chỉ đọc, ưu tiên XML và ZIP đính kèm. Hệ thống theo dõi hộp thư, thư mục, `UIDVALIDITY` và `UID` để nhận diện thư đã xét. Mỗi lần nhận XML còn được đối chiếu với chứng từ đã có. Một thư có thể chứa nhiều hóa đơn và nhiều thư có thể chứa cùng một XML.

Mỗi công ty có một kết nối hộp thư hiện hành. **Khi thay hộp thư**, địa chỉ đề xuất chỉ có hiệu lực sau khi kết nối mới được xác nhận. Lịch sử nguồn cũ vẫn truy vấn được. Khi chuyển từ kho cũ, tắt lịch quét tương ứng ở kho cũ trước khi bật lịch mới.

<a id="hang-ngay"></a>

## 3. Kiểm tra và đối soát hằng ngày

1. Chọn công ty trên thanh trên cùng. Kiểm tra MST và kỳ ở **Tổng quan**, xem số hóa đơn, dòng hàng, tiền trước thuế, thuế GTGT, tổng thanh toán, tiến độ và thư chờ.
2. Mở **Hóa đơn đầu vào**. Tìm theo số hóa đơn, ký hiệu, tên, MST hoặc mặt hàng. Kỳ nhanh tính theo **ngày lập XML**. Muốn tìm thư đến muộn, dùng **ngày nhận** theo giờ Việt Nam trong **Bộ lọc**.
3. Chọn số hóa đơn hoặc nhấn Enter để xem bên bán, bên mua, nguồn nhận và hàng hóa. Đối chiếu XML gốc với chứng từ, ghi chú và lưu trạng thái. Nếu người khác đã cập nhật, tải lại trước khi tiếp tục.
4. Mở **Thư cần xử lý** để xem lý do, người phụ trách và thời hạn. Ghi kết quả khi đóng việc. Có thể mở lại nếu cần bổ sung bằng chứng.

| Hiển thị | Cách hiểu |
|---|---|
| **Chờ đối soát** | Hóa đơn đã vào sổ, chờ kế toán kiểm tra. |
| **Đã đối soát** | Kế toán đã hoàn thành kiểm tra nội bộ. Trạng thái này không xác nhận tính pháp lý hoặc chữ ký số. |
| **Cần bổ sung** | Đã đọc được hóa đơn nhưng cần thêm thông tin nghiệp vụ. |
| **Thư cần xử lý** | Công việc gắn với nguồn nhận. Đóng việc không tự tạo hóa đơn. |
| **Cách ly XML** | Quản trị viên cần xem lại nguồn hoặc định danh, chẳng hạn XML thiếu hay sai MST người mua. Tệp cách ly không được cộng vào sổ công ty. |

<a id="excel"></a>

## 4. Xuất Excel

- **Một công ty hoặc một hộp thư** · Trong **Hóa đơn đầu vào**, chọn công ty, kỳ, đồng tiền và hộp thư nếu cần. Bấm **Xuất Excel**. Báo cáo lấy các hóa đơn đủ điều kiện khớp bộ lọc trên mọi trang. Khi tìm theo mặt hàng, báo cáo vẫn giữ đủ dòng của hóa đơn khớp.
- **Nhiều công ty** · Quản trị viên vào **Công ty → Xuất nhiều công ty**, chọn 1–30 công ty. ZIP tách từng sổ theo đơn vị và đồng tiền, bỏ qua đơn vị trống. Nếu gói quá lớn, chia thành nhiều lượt.
- **Đọc kết quả** · Mỗi tệp có hai trang tính **Hóa đơn** và **Hàng hóa** theo thứ tự ngày lập tăng dần. Khi có nhiều đồng tiền, kiểm tra từng tệp trong ZIP riêng. Không cộng chéo các loại tiền. Nếu dữ liệu thay đổi trước khi xuất, tải lại và kiểm tra bộ lọc.

<a id="chenh-lech"></a>

## 5. Khi số liệu chưa khớp

Trước hết, cố định cùng công ty, nguồn, kỳ, thời điểm đọc và loại tiền. Đối chiếu từng chứng từ theo **MST bán, mẫu số, ký hiệu, số hóa đơn** rồi so SHA-256 của XML gốc nếu có hai tệp. Cùng khóa nhưng khác nội dung cần xem lại trước khi kết luận trùng.

| Hiện tượng | Kiểm tra tiếp |
|---|---|
| Số thư quét lớn hơn số hóa đơn | So số lần nhận, XML lặp, thư chưa đủ dữ liệu, tệp cách ly và bản nghi trùng. Chỉ đối chiếu tổng tiền trên hóa đơn đủ điều kiện. |
| Kho cũ có hóa đơn nhưng sổ công ty trống | So MST người mua trong XML với MST công ty. **Kho cũ · Theo hộp thư** có thể chứa chứng từ của nhiều MST. Kiểm tra kết quả nhập lịch sử. |
| Tìm theo ngày nhận không thấy | Dùng ngày lập trước. Chỉ mục lịch sử có thể thiếu ngày nhận. Nguồn, hộp thư và ngày nhận phải khớp cùng một lần nhận. |
| Bộ lọc mặt hàng và thuế suất cho ít kết quả | Hai điều kiện phải khớp cùng một dòng hàng. Bỏ từng điều kiện để kiểm tra. |
| Liên kết MISA chỉ trả PDF | Xem chi tiết thư và lịch thử lại. PDF đổi đuôi thành XML vẫn không hợp lệ. Yêu cầu bên bán gửi XML gốc nếu cần. |
| XML thiếu `DVTTe` | Đối chiếu độc lập tiền bằng chữ, ba khoản tiền và thông tin chứng từ. Chỉ quản trị viên xác nhận VND cho từng trường hợp đủ điều kiện theo [quy trình xử lý](XML-MISA-VND.md). |
| Thiếu nút xuất hoặc tải XML | Kiểm tra vai trò tại công ty đang chọn. Nếu tệp thiếu hoặc sai mã băm, đối chiếu kho và bản sao lưu trước khi xuất lại. |

<a id="lich-su"></a>

## 6. Nhập lịch sử mua vào

1. Chuẩn bị **bản sao** kho mua vào tương thích, gồm XML gốc và chỉ mục `.mtl-inbox-*.json`. Giữ các tệp ẩn. Bảng Excel riêng lẻ không đủ để xác định nguồn của XML.
2. Gắn bản sao vào dịch vụ Web tại `/history` theo [cách gắn kho chỉ đọc](P2.md#3-nhập-một-bản-sao-kho-chung). Dùng quyền quản trị P6, chọn công ty và mở **Nhập lịch sử → Xem trước**.
3. Kiểm tra hộp thư, MST, mã băm, số tệp thiếu và bản ghi chưa xác định được nguồn. Chỉ duyệt và nhập khi đúng phạm vi. Sau khi nhập, so lại sổ, mục cách ly và nhật ký theo công ty.

Đây là thao tác do quản trị viên chủ động thực hiện. Không dùng thư mục bán ra của Collector làm nguồn lịch sử mua vào.

<a id="docker"></a>

## 7. Vận hành Docker

Tệp [compose.yaml](../compose.yaml) khai báo dịch vụ `web` và `db` (PostgreSQL 16). Lịch quét chạy trong dịch vụ Web. Từ thư mục Compose của đúng môi trường, dùng `docker compose ps` để kiểm tra các dịch vụ và `docker compose images` để ghi nhận phiên bản trước khi cập nhật.

- **Cài mới** · Làm theo [hướng dẫn P6 trên Ubuntu](P6-DEPLOYMENT.md#cài-mới-tách-biệt-với-bản-đang-chạy). Compose mặc định nghe tại `127.0.0.1:5188`. Ví dụ thử P6 đặt `MTL_PORT=5196`. Dùng đúng cổng cấu hình khi kiểm tra `/healthz` và đặt HTTPS qua reverse proxy cho người dùng từ máy khác.
- **Sao lưu** · Dành thời gian ngừng ghi. [Quy trình sao lưu](P6-ROLLBACK.md) dùng `sh deploy/backup.sh` để tạm dừng Web và sao lưu nhất quán PostgreSQL, XML, khóa và bí mật DB. Giữ thêm cấu hình triển khai, proxy và nguồn lịch sử ngoài. Bảo vệ bản sao như dữ liệu gốc.
- **Cập nhật** · Kiểm tra khả năng phục hồi trước khi [nâng từ P5](P6-DEPLOYMENT.md#nâng-cấp-tại-chỗ-từ-p5). Tránh `docker compose down -v` vì lệnh này xóa các volume của dự án. Với bản dùng mật khẩu Web chung, giữ kho cũ và dựng hệ thống mới tách biệt.
- **Kiểm tra sau cập nhật** · Đăng nhập lại, kiểm tra quyền từng công ty, tình trạng IMAP, lần quét gần nhất, số hóa đơn, tổng theo từng loại tiền, một XML và một báo cáo Excel. Xem **Nhật ký hệ thống** để tra người thực hiện, thời gian, công ty và kết quả thao tác.
