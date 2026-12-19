# Kiểm thử tải XML Viettel và chuyển kho

**19/12/2026 · Windows x64 · Bản 20261219-134333**

## Lỗi và cách xử lý

Lượt gặp lỗi đã đọc được danh sách rồi dừng khi mở chi tiết hóa đơn đầu tiên. Trước khi sửa, bài thử Playwright đặt thuộc tính aria-hidden trên phần danh sách khi mở chi tiết. Collector dừng đúng tại Viettel.Panel → Stable → Guard với thông báo “Hiển thị tên doanh nghiệp và MST nhà cung cấp trên S-Invoice để xác minh.” Đây là cách tái hiện lỗi ở ứng dụng. Chưa có bản chụp DOM của thời điểm xảy ra lỗi thật để xác nhận chính xác thuộc tính nào đã thay đổi trên cổng.

Với màn hình Hóa đơn đã phát hành, ứng dụng xác minh doanh nghiệp và bộ lọc trước khi chọn dòng. Khi chi tiết mở, ứng dụng kiểm tra bên bán, mẫu, ký hiệu và số ngay trong bản thể hiện, bao gồm trường hợp hiển thị trong iframe cùng nguồn. Ngày lập phải hợp lệ và có thể khác ngày phát hành. Nếu còn hiển thị lựa chọn nhà cung cấp, ứng dụng đối chiếu thêm lựa chọn đó. Chỉ nhận đúng nút tải XML duy nhất. Sau khi đóng chi tiết, ứng dụng chờ bảng hiện lại, kiểm tra nhà cung cấp, bộ lọc và trang trước khi chuyển tệp cho bộ kiểm tra XML.

Kho được chọn có chỉ mục SQLite, tệp và lịch sử riêng. Collector ghi nhớ đường dẫn khi đổi kho thành công. Nếu lưu cấu hình thất bại, ứng dụng giữ kho trước đó. Việc đổi kho không sao chép hay di chuyển hóa đơn. **Mở XML** xác định thư mục từ các đường dẫn XML của lượt đang xem.

## Kết quả trên dữ liệu giả lập

| Phép thử | Kết quả |
|---|---|
| Ca gây lỗi trước đây, ẩn bảng và khôi phục chậm | 1 XML đúng khóa, 1 XML trong ZIP |
| Sai tên hoặc MST bên bán, thiếu MST, MST người mua trùng hồ sơ, sai mẫu, ký hiệu hoặc số | Dừng trước khi tải |
| Hai nút XML, đăng nhập hết hạn, thay nhà cung cấp trong chi tiết | Dừng trước khi tải |
| Đổi công ty sau khi tệp đến | Dừng trước khi ghi nhận XML |
| Cùng phiên trình duyệt, kho cũ có 55 XML, kho mới trống, 56 hóa đơn qua 6 trang | Kho mới có 56/56 tệp đúng SHA-256 so với nguồn và 56 XML trong gói. Kho cũ giữ đủ 55 tệp và lịch sử |
| Mở lại kho mới và chạy lại cùng kỳ | 56 tệp có sẵn, 0 lượt tải bổ sung |
| WPF đổi kho và quay về kho cũ | 7 XML ở kho đầu, 3 XML ở kho thứ hai. Kiểm tra cấu hình đã lưu, từ chối kho lồng nhau, đối chiếu lại 7 tệp cũ |
| Hồi quy | MISA 237 XML, Viettel 7/10 rồi 10/10, xuất Excel bán ra, đọc lại XLSX độc lập, WPF 18 tổ hợp giao diện |
| Bản giải nén | Khởi động WPF, SQLite, Playwright ngoại tuyến và kiểm tra các gói mẫu đạt. CRC và nội dung của 541 mục trong ZIP đã được kiểm tra |

Không đăng nhập cổng thật, không tải hóa đơn thật, không thay đổi hai kho của người dùng. Các số lượng trong bảng là số liệu thử. Kết quả chưa xác nhận tương thích với từng mẫu hóa đơn của Viettel thật.

## Kiểm tra lại

Tại thư mục collector, chạy lệnh dưới bằng PowerShell 7 trên Windows x64 có .NET 10 SDK và Edge hoặc Chromium. Chương trình sử dụng các kho thử trong thư mục tạm.

```powershell
pwsh -NoProfile -File .\build.ps1
```

Thư mục phát hành là **dist/20261219-134333**. Xem **tests-c5.log**, **tests.log**, **tests-sales.log** và **Kiem-thu-WPF/layout.txt**. SHA-256 của **MTL.Invoice.Collector-win-x64.zip** là `86b5e7857179fabbd3a8fa19d5cb15b110d50c8ce0692c7b95f765617e5921fd`.

Khi kiểm tra trên cổng thật, đóng bản cũ, mở bản mới, chọn đúng kho và hồ sơ, đăng nhập rồi thử một ngày có hóa đơn. Đóng chi tiết mở thủ công trước khi chạy. Bỏ **Chỉ lập danh sách**, bấm **Thu thập XML** rồi kiểm tra **Mở XML** và **Xem gói XML**. Khi mở rộng ra cả kỳ, giữ nguyên kho và tắt kiểm tra phiên bản cả kỳ để tránh tải lại các tệp đã khớp.
