# Collector C5 · Trạng thái Viettel và xác minh tệp

Bản Windows x64 ngày 19/12/2026. [Cách dùng](DOI-CHIEU.md) · [Bản phát hành](dist/20261219-121849) · [Kết quả bố cục](dist/20261219-121849/Kiem-thu-WPF/layout.txt).

## Kết quả kho thật

Đã đối chiếu SQLite ở chế độ chỉ đọc, đọc XML tại đường dẫn đã ghi nhận và kiểm tra ZIP. Dùng cả phép đo độc lập trên từng tệp lẫn `Checks.exe audit-readonly` của lần build này. Kho thật được giữ nguyên. Không đăng nhập Viettel, tải lại hoặc sửa gói.

| Trường | Bằng chứng đã lưu trước sửa | Đọc lại ngoại tuyến | Chưa xác nhận |
|---|---:|---:|---:|
| Gửi CQT | 0/54 | 0/54 | 54 |
| Mã CQT | 0/54 | 50/54 | 4 |
| Kê khai thuế | 0/54 | 0/54 | 54 |
| Chuyển đổi | 0/54 | 0/54 | 54 |

Số 0 nghĩa là chưa đọc được bằng chứng cho trường tương ứng. Không suy ra bất kỳ hóa đơn nào chưa gửi, chưa được cấp mã, chưa kê khai hoặc chưa chuyển đổi. Số liệu trên là kết quả đọc, chưa ghi vào chỉ mục gốc. Để lưu, dùng **Đọc lại mã từ kho** rồi xác nhận trong cửa sổ xem trước.

- Kỳ **18/01–15/12/2026** theo ngày phát hành có 54 khóa, 54 tệp khớp SHA-256, người bán, mẫu, ký hiệu và số. 50 tệp có thẻ MCCQT trực tiếp, cả 50 mã dài 34 ký tự chữ số hoặc chữ cái. Bốn tệp còn lại có DLHDon và DSCKS, không có MCCQT. Cả 54 XML đều ghi phiên bản 2.1.0.
- Trước đây màn hình gộp kết quả xét gói vào bộ đếm xác minh nên hiển thị 50/54. Bây giờ kiểm tra tệp cho 54/54, thiếu 0. Có 4 chứng từ liên quan nằm trong 54 tệp đã xác minh. 50/54 vào ZIP, khớp bảng kê và nội dung lưu. Không có xác nhận nhập. Bốn tệp không chứa MCCQT đều nằm trong ZIP. Hai tập bốn phần tử không giao nhau.
- Tài liệu mô tả hai kỳ bắt đầu 01/01 và kết thúc 15/12 hoặc 19/12. Không có bản chụp 56 khóa tương ứng trong các lượt đầy đủ đã kiểm tra. Không lấy 56 trừ 54 để khẳng định thiếu hai hóa đơn. Chưa tái hiện trực tuyến trên phiên thật. Ba ảnh nhắc trong tài liệu không có trong hai tệp đính kèm lần này. Bố cục và dữ liệu HTML chỉ dùng làm tham khảo.

## Truy vết nguyên nhân

| Tầng | Bằng chứng trước sửa | Cách xử lý |
|---|---|---|
| Playwright và DOM | Hàm meaning trong Core/Viettel.js chỉ xét văn bản và một số thuộc tính. Không rê vào ô để lấy tooltip nổi, bỏ qua alt và một số SVG. Không thể kết luận cách cổng thật dựng từng biểu tượng từ kho cũ. | Ghép cột theo tiêu đề, loại phần tử ẩn và tiêu đề cố định. Đọc cả SVG title, alt, aria, nhãn con. Hover theo ô đúng khóa. Loại tooltip đã hiện trước, ưu tiên liên kết aria-describedby, kiểm tra vị trí khi không có liên kết. |
| Thu thập | WebFields lưu chuỗi có trên bảng. Không có lệnh bổ sung riêng cho lượt đã kết thúc. | Workflow.Collect gọi Viettel.CapturePage trước khi chọn các khóa cần tải. ReadStatuses đọc theo lượt đang mở, so trang và khóa, xem chi tiết được định danh, kiểm tra gửi CQT theo nhóm lựa chọn thực sự có trên trang. Không suy ra bằng loại trừ. |
| XML | Reader.Parse trước đây không trả MCCQT. | Bộ đọc cấm DTD, tách namespace và chỉ nhận thẻ trực tiếp của HDon chứa DLHDon duy nhất. Không chọn mã tham chiếu. Store.Check đối chiếu tệp, mã băm và nhận diện trước khi dùng. |
| SQLite | 54/54 dòng wanted của lượt gốc không có Web. Không có bằng chứng mất giá trị do SQLite hoặc WPF ghi đè. | Sao lưu chỉ mục bằng SQLite Backup khi nâng cấp từ kho cũ. Bổ sung vt_events theo lượt, khóa và thời điểm. Các lần sau không thay đổi wanted, XML hoặc manifest cũ. Đọc ngoại tuyến lặp lại không nhân bản cùng tệp. Mất phiên hoặc thiếu trường giữ kết quả hợp lệ gần nhất kèm dấu dữ liệu cũ. |
| Giao diện | DisplayRow.State dùng dòng phụ từ Web.Sent. Cột mã từng ghép với gửi, kê khai và chuyển đổi là cột tùy chọn. Cỡ trang khởi tạo 10. | Bốn cột riêng, nguồn và thời gian trong chi tiết. Tách xác minh kỹ thuật, chờ nghiệp vụ và ZIP. 20 dòng mặc định, nhớ lựa chọn trong results-page-size.txt. |

Các trường hợp bất đồng cần xem lại thủ công. Chưa xác minh chữ ký số. Mã CQT không xác nhận trạng thái gửi hoặc kết quả xử lý. Bộ lọc dự phòng yêu cầu chọn đúng công ty và chế độ ngày phát hành, bỏ giới hạn số, mẫu, trạng thái gửi và bộ lọc nâng cao. Khi 403, 429 hay mất phiên, ngừng đọc. Có thể cần tự khôi phục màn hình trong trường hợp đó.

## Kiểm tra bằng dữ liệu mô phỏng

- Trên trang chỉ có biểu tượng và chi tiết được phép xem, hàng thử ban đầu không có bằng chứng cho cả 4 cột. Sau khi kiểm tra chi tiết có đủ 4/4. Ca khác dùng SVG, alt, tooltip động và bộ lọc gửi. Đã thử cột đảo vị trí, tiêu đề lặp, ô ẩn, biểu tượng xám và tooltip cũ. Không phát sinh hành động ký, gửi hoặc tải trong kiểm thử đồng bộ trạng thái.
- Kiểm tra hủy khi đang lọc trả về tất cả trạng thái và trang 2. Kiểm tra hết phiên, lưu nhãn từ chối, không suy diễn phản hồi khi chỉ có nhãn đã gửi. XML thử gồm thẻ đúng cấp, thẻ trong hóa đơn liên quan, thẻ trùng, thiếu mã, loại không mã, mã khác giữa XML và web. Mở lại SQLite xác nhận dữ liệu cũ và byte gốc không thay đổi.
- Hai danh sách mô phỏng 54 và 56 khóa có lần lượt 4 và 6 dòng trang cuối khi nguồn hiển thị 10 dòng. Hiệu hai tập cho đúng hai khóa thêm trong dữ liệu thử. WPF mặc định chia 20 + 20 + 14 và 20 + 20 + 16. Bốn dòng chờ nghiệp vụ cùng một trang. Đã thử chọn lại 10 và đặt lại 20.
- Số liệu nghiệp vụ không trộn với kết quả mô phỏng. Ảnh WPF dùng kho thử tách biệt, chỉ có trong bộ kiểm thử.

## Kiểm thử bản Windows

- [MISA và lõi](dist/20261219-121849/tests.log) có 15 dòng PASS, gồm cả ca 237 XML trong hai ZIP. [Viettel và đối chiếu](dist/20261219-121849/tests-c5.log) có 36 dòng PASS. Công cụ kiểm chứng Python kiểm tra độc lập hai gói 7/10 và 10/10, báo cáo CSV và bảng kê.
- Bản giải nén đã chạy thử WPF, SQLite, Playwright ngoại tuyến và xác minh lại các gói thử. Cả 18 tổ hợp 2 chế độ, 3 kích thước và 3 hệ số hiển thị đều đạt. Đã quy đổi vùng cửa sổ ra DIP, không thay DPI Windows. Các cột mặc định có độ cuộn ngang bằng 0 trong 18 lần đo.
- [Ảnh Theo Viettel](dist/20261219-121849/Kiem-thu-WPF/viettel.png) · [Ảnh Đối chiếu XML](dist/20261219-121849/Kiem-thu-WPF/doi-chieu.png) · [Chi tiết](dist/20261219-121849/Kiem-thu-WPF/chi-tiet.png).
- ZIP Windows 110.913.942 byte, 540 tệp. CRC và từng byte so với thư mục phát hành đều khớp. SHA-256 `c50ed6ab0627ef450abe552118837f9957fe22985a11e262d1d286f75b5d3a79`.
- Chỉ sửa Collector. Chưa thao tác Production, GitHub, IMAP, Excel nghiệp vụ hoặc kho thật ở chế độ ghi.

## Tệp thay đổi so với gói mã nguồn ngày 18/12

| Vị trí | Tệp |
|---|---|
| Core | Domain.cs, Store.cs, Audit.cs, TaxFacts.cs, Viettel.cs, Viettel.js, ViettelStatus.cs, Workflow.cs |
| Desktop | Board.cs, Details.cs, MainWindow.xaml, MainWindow.xaml.cs, StatusPanel.cs, TestBoard.cs |
| Checks | BoardChecks.cs, Issued.cs, Program.cs, StatusChecks.cs |
| Thư mục Collector | build.ps1, DOI-CHIEU.md, NGHIEM-THU-TRANG-THAI.md |
