# Đọc và đối chiếu dữ liệu Excel

[Trang chính](../README.md) · [Hướng dẫn vận hành](VAN-HANH.md)

## Chọn đúng báo cáo

| Tệp | Dữ liệu được đưa vào | Thời điểm cập nhật |
|---|---|---|
| `Hóa đơn.xlsx` | Toàn bộ XML đọc được trong thư mục gốc và các thư mục `YYYY\MM` của kho | Kết thúc lượt quét khi dữ liệu thay đổi |
| `Hóa đơn - ketoan@example.org.xlsx` | XML đã được ghi nhận cho hộp thư `ketoan@example.org` và còn trong kho | Kết thúc lượt quét có đọc thành công hộp thư này |
| Tệp từ **Xuất Excel theo lọc** | Những hóa đơn đang hiển thị và có dữ liệu đủ để xuất | Tạo một lần với tên mới do người dùng chọn |

Một hộp thư được quét thành công lần đầu sẽ có tệp riêng kể cả khi chưa có hóa đơn. Với những tên tài khoản chứa ký tự không phù hợp cho tên tệp, chương trình có thể dùng tên dạng `inbox-…`. Chọn **Email nguồn** rồi **Mở Excel riêng** để tìm đúng tệp.

## Sheet Hóa đơn

Dòng 4 là các số tổng hợp, dòng 6 là tiêu đề cột, dữ liệu bắt đầu ở dòng 7. Một dòng ứng với một XML khác biệt. Đường dẫn dưới đây bắt đầu từ nút `DLHDon`. Khi tài liệu có cả thông tin truyền nhận, ứng dụng lấy `TTChung` bên trong `DLHDon`.

| Cột | Nội dung | Nguồn XML hoặc quy tắc |
|---|---|---|
| A | Số hóa đơn | `TTChung/SHDon`, lưu dạng văn bản để giữ số 0 đầu |
| B | Ký hiệu | Nối `TTChung/KHMSHDon` với `TTChung/KHHDon` |
| C | Ngày lập | `TTChung/NLap`, lưu dạng ngày Excel |
| D | Tên người bán | `NDHDon/NBan/Ten` |
| E | Mã số thuế người bán | `NDHDon/NBan/MST` |
| F | Tên người mua | `NDHDon/NMua/Ten`, nếu trống thì dùng `HVTNMHang` trong cùng nút |
| G | Mã số thuế người mua | `NDHDon/NMua/MST`, để trống nếu XML thiếu |
| H | Tổng tiền chưa thuế | `NDHDon/TToan/TgTCThue` |
| I | Tiền thuế | `NDHDon/TToan/TgTThue` |
| J | Tổng thanh toán | Theo `NDHDon/TToan/TgTTTBSo` và quy tắc dưới đây |

- Nếu H và I đều có dữ liệu, và tổng tiền ghi trong XML bằng H + I hoặc không được ghi, cột J dùng công thức cộng H và I.
- Nếu XML ghi tổng khác H + I hoặc thiếu một thành phần, chương trình giữ tổng thanh toán gốc nếu có và báo số dòng cần kiểm tra. Không tự điền phần thiếu bằng 0.
- Ô `C4` đếm số hóa đơn. `F4`, `H4` và `J4` lần lượt cộng tiền chưa thuế, tiền thuế và tổng thanh toán. Các công thức dùng `COUNTA` và `SUM` nên vẫn tính dòng ẩn khi lọc trong Excel. Muốn có tổng riêng theo điều kiện, hãy dùng **Xuất Excel theo lọc** trong ứng dụng.
- Chương trình không quy đổi ngoại tệ. Khi có hóa đơn khác đơn vị tiền tệ, hãy đối chiếu đơn vị trên XML trước khi dùng các ô tổng.

### Thứ tự và ngày lập

Trong Excel, ngày lập tăng dần. Nếu trùng ngày, ứng dụng sắp tiếp theo số hóa đơn, ký hiệu và mã số thuế người bán. Hóa đơn lập ngày 28/03 nhưng nhận ngày 02/04 sẽ được xếp vào tháng 3 trong Excel. Trên màn hình, mặc định các ngày mới xuất hiện trước để dễ theo dõi thư vừa nhận.

Tệp XML có thể lưu theo ngày thư nếu thiếu ngày lập. Để xuất Excel, bộ đọc cần có cấu trúc `DLHDon`, số hóa đơn, nút người bán và ngày lập hợp lệ. Bộ đọc nhận ngày dạng `yyyy-MM-dd` hoặc `dd/MM/yyyy` và bỏ phần thời gian sau chữ `T`. Khi thiếu thông tin bắt buộc, ứng dụng cảnh báo và bỏ qua dòng Excel đó.

## Sheet Hàng hóa

Dòng 4 là tiêu đề, dữ liệu bắt đầu ở dòng 5. Mỗi nút `NDHDon/DSHHDVu/HHDVu` tạo một dòng. Thứ tự hóa đơn khớp với sheet **Hóa đơn**. Thứ tự hàng hóa bên trong mỗi hóa đơn giữ nguyên như trong XML.

| Cột | Nội dung | Nguồn |
|---|---|---|
| A | Số hóa đơn | Cột A của hóa đơn tương ứng |
| B | Ký hiệu | Cột B của hóa đơn tương ứng |
| C | Số thứ tự | `STT` |
| D | Mã hàng | `MHHDVu` |
| E | Tên hàng hóa hoặc dịch vụ | `THHDVu` |
| F | Đơn vị tính | `DVTinh` |
| G | Số lượng | `SLuong` |
| H | Đơn giá | `DGia` |
| I | Thành tiền | `ThTien` hoặc phép tính phù hợp từ G và H |
| J | Thuế suất | `TSuat`, giữ nguyên mã chữ và hiển thị thuế suất số theo phần trăm |

Cột I dùng G × H khi phù hợp với XML, có thể làm tròn đến đồng. Nếu có chiết khấu `STCKhau`, thiếu số lượng hoặc đơn giá, hoặc phép nhân không khớp sau làm tròn, ứng dụng dùng thành tiền do bên bán ghi nếu có. **KCT** nghĩa là không chịu thuế, khác mức **0%**.

Dòng cuối cộng số lượng ở cột G và thành tiền ở cột I. Cần xem đơn vị tính trước khi sử dụng tổng số lượng. Tổng thành tiền hàng hóa có thể khác số thanh toán sau thuế. Khi có chiết khấu hoặc điều chỉnh, hãy kiểm tra từng dòng trong XML gốc.

## Cách kiểm tra hóa đơn trùng

Giả sử hộp thư A nhận hóa đơn X và Y, hộp thư B nhận lại đúng tệp Y và thêm hóa đơn Z.

| Báo cáo | Nội dung | Số hóa đơn |
|---|---|---:|
| Hộp thư A | X, Y | 2 |
| Hộp thư B | Y, Z | 2 |
| Tổng hợp | X, Y, Z | 3 |

Chương trình so sánh mã băm SHA-256 của toàn bộ nội dung XML. Hai tệp giống hệt được tính một lần trong cùng một bảng. Hai XML khác nội dung dù trùng số hóa đơn vẫn có thể tạo hai dòng. Hãy kiểm tra người bán, mã số thuế, ký hiệu, số hóa đơn và chứng từ điều chỉnh trước khi kết luận trùng.

Đối chiếu hai sheet bằng số hóa đơn và ký hiệu. Nếu nhiều người bán trùng cả hai giá trị, lọc riêng người bán trong MTL Invoice trước khi xuất và đối chiếu với XML gốc. Không ghép các dòng chỉ dựa trên số hóa đơn.

## Giữ các chỉnh sửa riêng

Bảng tự động được dựng lại từ kho XML. Hãy lưu bản sao để thêm ghi chú, công thức riêng hoặc bảng phân tích. Khi cần ghi bảng mới mà số hóa đơn giảm hoặc bản hiện có đã thay đổi so với lần ghi trước, ứng dụng lưu bản cũ vào `Sao lưu Excel`. Tệp trùng tên thiếu chỉ mục quản lý sẽ được giữ nguyên và có cảnh báo. Xem [cách sao lưu cả kho](VAN-HANH.md#sao-luu).
