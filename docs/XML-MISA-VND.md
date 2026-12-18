# Tải XML MISA và duyệt VND khi XML thiếu DVTTe

## Phạm vi thay đổi

Mã dùng chung cho Web và Windows chỉ nhận sự kiện tải MISA kể từ khi bấm mục XML. Trong khoảng chờ tối đa 18 giây sau thao tác, ứng dụng bỏ qua tệp lỗi hoặc tệp không chứa hóa đơn XML đọc được, kể cả PDF mang tên .xml. Vẫn giữ giới hạn dung lượng hiện có và cho phép ZIP. Mỗi lần tải dùng ngữ cảnh trình duyệt riêng. Web bỏ qua dữ liệu ngoài định dạng hóa đơn ở bước giải nén từ cổng. Chính sách xem xét tệp đính kèm không thay đổi.

Nếu không thu được XML, Web không gắn PDF vào kho XML và không đánh dấu thành công. Lịch thử lại cũ vẫn áp dụng với các lần chờ 15 và 30 phút, tối đa ba lượt tự thử. Thời điểm thực tế phụ thuộc lần quét, chính sách cổng và trạng thái tác vụ. Chế độ off không tải liên kết. Nút thử lại qua lượt quét có thể xử lý nhiều việc đủ điều kiện. Không dùng để thử riêng một liên kết trên dữ liệu thật.

Các phiên bản trước có thể đã đóng việc liên kết, xóa URL được bảo vệ và tạo việc mới cho PDF nhận nhầm. Phiên bản này nhận diện PDF khi mở chi tiết. Không tự mở lại việc đã đóng, sửa hoặc xóa tệp. Đối chiếu XML đã lưu từ nguồn được phép theo khóa liên kết, SHA-256, định danh người mua và người bán, số, ký hiệu, ngày và số tiền. Nếu không có tệp đúng, lấy XML từ thư gốc hoặc yêu cầu người bán gửi lại. Không đổi đuôi PDF hoặc dựng XML thay thế.

## Xác nhận tiền tệ theo từng chứng từ

1. Trong công ty cần xử lý, mở **Thư cần xử lý** và chọn **Chi tiết**. Tìm DVTTe cho hồ sơ nhận từ phiên bản mới. Hồ sơ cũ có thể vẫn mang lý do chung trong danh sách. Mở chi tiết để kiểm tra lại tệp gốc.
2. Đối chiếu nhà cung cấp, MST, số, ký hiệu, ngày, ba khoản tiền và tiền bằng chữ với chứng từ độc lập. Ưu tiên yêu cầu bên bán cấp lại XML đầy đủ. Nếu có mâu thuẫn, giữ nguyên trạng thái chờ xử lý.
3. Chỉ Admin hoặc Super Admin có quyền trên công ty mới thấy phần xác nhận khi đủ điều kiện. Ghi căn cứ, đánh dấu xác nhận và bấm **Ghi nhận hóa đơn bằng VND**. Hành động này đưa hóa đơn vào trạng thái Chờ đối soát, đóng các việc đang mở của cùng tài liệu và ghi nhật ký. Nút Lưu kết quả thông thường không tạo hóa đơn.
4. Kiểm tra lại Tổng quan, Hóa đơn đầu vào, lịch sử, tệp gốc và hai sheet Excel. Nếu số liệu đã thay đổi, tải lại trước khi xử lý tiếp.

Điều kiện bắt buộc gồm XML đúng một DLHDon, MST người mua khớp công ty, không có DVTTe hay TGia trong dữ liệu hóa đơn, ký hiệu dạng C/K + hai chữ số + M + hai chữ hoặc số, tiền bằng chữ theo danh sách từ tiếng Việt kết thúc bằng đồng, đủ ba trường tiền, tổng trước thuế cộng thuế khớp thanh toán và tổng thành tiền dòng khớp trước thuế. Trường tiền bằng chữ là dấu hiệu hỗ trợ, không phải phép kiểm tra tự động rằng số viết bằng chữ tương ứng số viết bằng chữ số. Không cho phép ghi đè ngoại tệ, thẻ đơn vị rỗng, hồ sơ cách ly hoặc khóa nghiệp vụ đã có.

API POST /api/v2/companies/{companyId}/review-tasks/{id}/confirm-vnd sử dụng phiên đăng nhập, CSRF, phiên bản công việc, xác nhận rõ ràng và căn cứ dài tối đa 1.000 ký tự. Trong giao dịch có khóa theo công ty, hệ thống kiểm tra SHA-256 tại kho, phiên bản, quyền, điều kiện đọc và trùng khóa. Tệp gốc không đổi. Nhật ký lưu người thao tác và căn cứ. Dấu mtl-2.1-confirmed-vnd trên tài liệu cho phép Excel và xem trước nhập lịch sử phát lại đúng quyết định của cùng công ty, cùng XML. Không có migration hay tác vụ tự động sửa dữ liệu. Sau khi đã có quyết định, không hạ về bản đọc cũ mà chưa thử xuất lại Excel trên bản sao.

## Kiểm thử cô lập trên Docker Desktop

Tại thư mục gốc dùng PowerShell với Docker Desktop đang chạy. Các dự án Compose thử nghiệm dùng tên riêng, dữ liệu giả, mạng nội bộ và tự dọn volume của chúng.

~~~powershell
./integration/test.ps1 -Xml
docker build --network none --build-arg WEB=mtl-invoice-web:xml-check -t mtl-invoice-web:xml-probe integration/xml-probe
docker run --rm --network none --init --shm-size=512m --cap-drop ALL --security-opt no-new-privileges --security-opt "seccomp=./deploy/chromium-seccomp.json" mtl-invoice-web:xml-probe
./integration/test.ps1 -P3
./integration/test.ps1 -P6
~~~

- Xml kiểm tra quyền, sai công ty, xung đột phiên bản, từ chối thiếu xác nhận, trình duyệt, xuất và tải XML nguyên bản, chống nhập lặp, xem trước lịch sử và Excel.
- xml-probe nạp DLL đã build, không khởi động dịch vụ. Chromium mô phỏng PDF đến trước, PDF giả XML, ZIP hỗn hợp và chỉ có PDF, không truy cập MISA thật. Có các tình huống tiền tệ sai và sai MST.
- P3 và P6 kiểm tra sổ, xuất theo bộ lọc và hộp thư, Excel, quyền và các luồng quản trị.
- Tùy chọn --verify kèm MST dành cho kiểm tra nội bộ tệp đã chọn, chỉ dùng trong container không mạng, truyền từng tài liệu được phép dưới dạng Base64 qua stdin. Không đưa nội dung tài liệu lên dòng lệnh hoặc ghi vào Git. Chỉ kiểm tra tính toàn vẹn chữ ký XML bằng chứng thư đính kèm và tham chiếu nội bộ rõ ràng. Không xác minh chuỗi tin cậy, thu hồi, trạng thái hóa đơn, thay thế hoặc điều chỉnh.
