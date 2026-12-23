# Đối chiếu XML trong MTL Invoice Collector C5

## Bốn trường Viettel

1. Đóng bản cũ sau khi hoàn tất công việc. Dùng bộ cài hoặc giải nén ứng dụng vào thư mục mới rồi mở tệp MTL.Invoice.Collector.exe. Kho cũ có chỉ mục sẽ được sao lưu thành pre-vt-*.sqlite bên trong kho trước lần nâng cấp đầu tiên. Giữ kín bản sao này. Không chép đè tệp SQLite khi Collector đang chạy.
2. Mở **Lịch sử thu thập**, chọn lượt đúng công ty và kỳ, nhấn **Xem kết quả**. Xem số XML đã xác minh riêng với số chờ nghiệp vụ và số vào ZIP. Các nhóm có thể giao nhau. **Đọc lại mã từ kho** xem trước kết quả kiểm tra tệp gần nhất. Chọn lưu để kiểm tra lại SHA-256, đúng khóa và ghi nhận mới vào lịch sử quan sát. Thao tác này chạy ngoại tuyến. Nếu không lưu, kết quả đọc XML vẫn hiển thị trong lần xem hiện tại. Lặp lại trên cùng XML không thêm bản trùng.
3. **Đồng bộ trạng thái Viettel** dùng cho lượt Web đã lưu theo ngày phát hành và lượt API có ngày phát hành để đối chiếu. Nếu chưa có phiên, mở trình duyệt riêng từ nút này, tự đăng nhập, chọn Hóa đơn đã phát hành, đúng nhà cung cấp, Ngày phát hành, tất cả trạng thái gửi, bỏ chọn hóa đơn và xóa bộ lọc phụ kể cả nâng cao. Nhấn lại nút đồng bộ. Giữ một tab, đợi kết thúc. Hãy kiểm tra lại bộ lọc sau khi dừng nếu quyền hoặc phiên bị mất. Có thể cần chọn lại kỳ nếu trang không cho sửa ngày.
4. Đồng bộ chỉ đọc nhãn, chi tiết xác định được và các lựa chọn bộ lọc gửi có bằng chứng trùng khóa. Bộ lọc gốc và trang được khôi phục khi phiên vẫn hoạt động. Mỗi đợt quan sát gắn với đúng lượt và khóa cũ. Dùng **Tải hóa đơn** cho API hoặc **… → Web và tệp** cho nguồn Web khi cần danh sách của kỳ khác. Không tự hợp nhất danh sách.
5. Tab **Theo Viettel** hiển thị bốn cột. Nhấn dòng hoặc Enter để xem nguồn, thời điểm, lý do và mã XML / web nếu có. **Thiếu trạng thái** ở thanh phía trên bảng mở thống kê và so sánh kỳ. Có thể xuất **CSV → Chẩn đoán trạng thái** với khóa che, không chứa mã MCCQT hay tên khách. Báo cáo đối chiếu thông thường vẫn có dữ liệu kinh doanh.
6. Thiếu nhãn, chỉ có biểu tượng hoặc chưa từng đọc không có nghĩa là chưa thực hiện. Không suy ra CQT chấp nhận từ mã. Đánh dấu kê khai chỉ mô tả trạng thái trên Viettel. Chuyển đổi là lập bản giấy. Nếu lần đọc mới thất bại, kiểm tra mốc **Dữ liệu cũ** trong chi tiết. Mã không khớp cần đối chiếu cả hai nguồn.
7. Mặc định 20 dòng, đổi sang 10/20/50/100 ở chân bảng. Nút ↺ đặt lại 20. Lựa chọn được lưu riêng theo tài khoản Windows và không đổi số dòng trên Viettel.

## Xem lại dữ liệu

1. Đóng phiên Collector cũ sau khi kết thúc công việc, giữ nguyên kho. Cài chương trình hoặc giải nén ZIP Windows sang thư mục mới. Chạy MTL.Invoice.Collector.exe. Chỉ mở một phiên cho mỗi kho.
2. Chọn **Lịch sử thu thập**, mở đúng MST, kỳ và nguồn. Nút **Kiểm tra kho** đọc lại XML và ZIP. Thống kê ở lịch sử là ảnh chụp lúc kết thúc, còn màn hình kết quả phản ánh các tệp hiện có sau lần kiểm tra. Mở **Gói XML bán ra** để chọn riêng lần tạo ZIP cũ.
3. Trong **Đối chiếu XML**, nhấn thẻ để lọc, tìm không dấu hoặc bấm Enter trên một dòng. Trong **Theo Viettel**, xem số tiền do trang cung cấp. Dùng **Cột hiển thị** để xem giờ, mẫu hoặc thông tin bổ sung. Dùng **Thứ tự gốc** sau khi sắp xếp. STT thuộc từng lần quét. Trạng thái gửi, mã và phản hồi thuế là ba trường riêng.
4. Bấm **… → Đối chiếu gói XML** để so số khóa với số tệp trong ZIP, xem trang đã đọc, mở thư mục hoặc tạo lại gói trong thư mục mới. **CSV** xuất toàn bộ dòng sau lọc hoặc báo cáo toàn kỳ. Chọn tên mới. CSV có thông tin kinh doanh, chỉ lưu trong nơi được phép.
5. Chọn **… → Web và tệp** để nhập hồ sơ và kho. Đăng nhập trực tiếp trên cổng, kiểm tra MST. Dùng **Chỉ lập danh sách** trước, bỏ chọn rồi nhấn **Thu thập XML** khi cần tải. Chọn toàn kỳ hoặc chỉ tệp mới. Kỳ Viettel trên màn hình phát hành là kỳ phát hành, có thể khác ngày lập XML. MISA và nguồn tệp theo căn cứ ngày đã lưu. Xem C5.md và HUONG-DAN.md.

## Cách đọc trạng thái

- **Đã xác minh** yêu cầu tệp đọc được, khớp SHA-256, đúng người bán và khóa, đúng phạm vi. Việc giữ lại để kiểm tra thay thế, bị thay thế, điều chỉnh hay số tiền được xét riêng ở bước đóng gói. Tải mới và có sẵn mô tả cách nhận. Nếu không có danh sách nguồn, chỉ biết số tệp đạt, chưa biết đủ kỳ.
- **Cần kiểm tra** gồm cả xung đột phiên bản, chứng từ liên quan và số tiền khác nhau. Bấm xem từng bản. Đối chiếu theo cùng tiền tệ, dùng XML trừ nguồn. Dấu gạch là chưa có số liệu, không thay bằng 0. Chỉ nối chứng từ khi XML tham chiếu đầy đủ khóa và ngày lập gốc.
- **Thiếu XML** là khóa chưa có tệp đúng sau lượt xử lý. Chọn thử lại phần thiếu hoặc thử riêng trong chi tiết sau khi đăng nhập. Tệp không ghép được và tệp phụ được liệt kê riêng. Nếu tải đã xong nhưng gói hỏng, kiểm tra kho và tạo lại gói. Nếu gói báo lỗi, không nhập kể cả khi một số thành viên khớp.
- **Đã vào gói** chỉ ra tệp khớp bảng kê và mã băm trong gói được chọn. Phạm vi chỉ tệp mới loại các bản có sẵn. Chưa có xác nhận nhập bán ra. Không nhập vào hệ thống mua vào. Collector không xác nhận chữ ký số, không ký, gửi hoặc thay thế hóa đơn.
- Lịch sử trước bản nâng cấp có thể thiếu STT, số tiền nguồn, giờ, thông tin CQT và chữ ký từng trang. Dòng không lưu tiền web có thể hiện số từ tệp với nhãn XML. Cột nguồn trong chi tiết vẫn để trống nếu chưa đọc được. Nút kiểm tra kho không gọi Viettel. Dùng đồng bộ trạng thái để kiểm tra lại mà không cần tải XML.

## Kiểm thử nội bộ

Chạy build.ps1 bằng PowerShell 7 trên Windows x64 có .NET 10 SDK. Thư mục dist theo thời điểm có ứng dụng, ZIP, SHA-256 và các kết quả kiểm thử riêng. Không nhập các bộ thử vào kho thật. Kích thước giao diện được thử bằng cách quy đổi vùng cửa sổ sang DIP, không thay DPI hệ điều hành. Tệp ảnh được dựng từ WPF với kho thử độc lập.

Kiểm tra kho chỉ đọc bằng công cụ Checks đã build với lệnh `Checks.exe audit-readonly "<đường dẫn MTL-Collector-Store>" "<ID lượt>"`. Chỉ dùng với kho được phép truy cập, ưu tiên khi ứng dụng rảnh. Dữ liệu lịch sử gốc được giữ nguyên.
