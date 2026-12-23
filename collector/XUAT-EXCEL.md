# Xuất Excel hóa đơn bán ra

Tài liệu này dùng khi công ty là người bán. Để lập bảng kê mua vào theo hộp thư hoặc nhà cung cấp, xem [Xuất Excel đầu vào](VAN-HANH.md#xuất-excel-đầu-vào).

## Tạo báo cáo

1. Mở **Lịch sử thu thập** và chọn lượt của đúng công ty, nguồn, kỳ, mẫu số và ký hiệu. Nếu đang có XML hoặc ZIP trên máy, dùng **… → Web và tệp** và chọn nguồn tệp trước. Tác vụ xuất Excel chạy ngoại tuyến với XML đã lưu.
2. Ở **Đối chiếu XML**, **Theo Viettel** hoặc chế độ xem số tiền, tìm số hóa đơn, khách hàng, MST, tên hoặc mã hàng. Có thể chọn bộ lọc trạng thái. Tìm thấy một mặt hàng sẽ giữ toàn bộ các dòng của hóa đơn đó.
3. Bấm **Xuất Excel** ở đầu danh sách. Mặc định xuất tất cả kết quả đã lọc trên mọi trang. Để xuất riêng, giữ Ctrl khi bấm từng dòng hoặc Shift khi chọn một khoảng, sau đó đổi phạm vi trong hộp thoại thành **Chỉ hóa đơn đã chọn**. Số đã chọn hiển thị ở chân bảng. Khi đổi bộ lọc chỉ còn các dòng đã chọn vẫn khớp. Khi đổi lượt, lựa chọn cũ được xóa.
4. Kiểm tra công ty và MST bán, ngày nguồn, số dòng hàng, ba tổng và danh sách bị loại. Nếu có nhiều đồng tiền, mỗi tệp chỉ dùng một loại. VND được chọn trước khi có. Để xuất đồng tiền khác, mở lại hộp thoại và chọn loại tiền tương ứng.
5. Nhấn **Lưu Excel…**, chọn thư mục và tên tệp. Khi trùng tên, phần mềm thêm (1), (2)… và giữ nguyên tệp đã có. Có thể hủy trong lúc kiểm tra hoặc ghi. Sau khi hoàn tất chọn **Mở file** hoặc **Mở thư mục**. Máy chỉ cần phần mềm đọc XLSX nếu muốn mở tệp.

## Cách đọc số liệu

- Sheet **Hóa đơn** có một dòng cho mỗi hóa đơn. Ngày lập lấy từ NLap của XML. Với Viettel, ngày phát hành của danh sách có thể khác ngày lập. Tệp được sắp theo ngày lập tăng dần, số hóa đơn, ký hiệu rồi MST bán.
- Sheet **Hàng hóa** theo cùng thứ tự hóa đơn, giữ thứ tự từng dòng gốc. Các dòng diễn giải có thể để trống số tiền. Mức KCT khác thuế suất 0%. Phần mềm chỉ dùng phép nhân hoặc làm tròn nếu khớp thành tiền XML và không có chiết khấu. Báo cáo giữ dấu và phần lẻ. Tổng thanh toán chỉ cộng một lần trên mỗi hóa đơn.
- Tên tệp mặc định có MST, từ ngày, đến ngày, số hóa đơn thực xuất và đồng tiền. Kỳ trong tên tệp là kỳ nguồn. Mỗi tệp có hai sheet và mười cột mỗi sheet. Trạng thái Web và lý do loại xem tại Collector hoặc CSV.
- Cả XML mới và XML có sẵn đều có thể xuất. Việc đã đóng gói ZIP, đã nhập hệ thống hay chưa và việc thiếu nhãn gửi CQT không quyết định phạm vi Excel. Xuất Excel không cập nhật trạng thái nhập, không đồng bộ Web và không thay đổi XML.

## Trường hợp cần kiểm tra

- Hãy mở danh sách lý do nếu số hóa đơn được xuất ít hơn số dòng nguồn. XML thiếu, hỏng, sai MST, không khớp danh sách, thiếu loại tiền, lệch tổng hoặc có phiên bản xung đột sẽ được giữ lại để kiểm tra. Không tự đổi tiền, bù thuế hoặc thay số thiếu bằng 0.
- Theo quy tắc hiện tại, hóa đơn thay thế, bị thay thế, điều chỉnh chưa giải quyết và chứng từ không có dòng tính tiền đều cần kiểm tra. Không tự cộng cả hai phiên bản. Tệp bị loại không bị xóa.
- Nếu dữ liệu thay đổi khi lưu, số liệu xem trước được cập nhật và cần xác nhận lại. Nếu khóa hoặc bản gốc thay đổi, đóng hộp thoại rồi mở lại lượt trong **Lịch sử thu thập**. Khi không còn hóa đơn đủ điều kiện, nút lưu bị vô hiệu hóa.
- Chỉ chọn thư mục đích mà bạn có quyền ghi. Bảo quản tệp Excel như dữ liệu hóa đơn của doanh nghiệp. Xác minh tệp bằng SHA-256 và so khóa không thay thế kiểm tra chữ ký số.
