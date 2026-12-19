# Nghiệm thu Collector C5 · Đối chiếu XML và Theo Viettel

Bản Windows x64 ngày 18/12/2026, thư mục [20261218-230834](dist/20261218-230834). Mã nguồn thuộc nhánh `codex/collector-c5-viettel`, chỉ thay đổi trong Collector. [Hướng dẫn thao tác](DOI-CHIEU.md).

## Kiểm tra kho thực tế

Đối chiếu kho được cấp quyền ở chế độ chỉ đọc, bằng cả công cụ .NET và phép kiểm tra độc lập trên SQLite, XML gốc, bảng kê Viettel, manifest và ZIP. Báo cáo có mã chứng từ, tiền và bảng chi tiết được lưu riêng trên máy. Các tệp nghiệp vụ và thông tin hồ sơ được loại khỏi gói ứng dụng và mã nguồn.

- Lượt lưu theo **ngày phát hành 18/01–15/12/2026** có 54 khóa duy nhất, 54 XML nguyên vẹn, 0 thiếu, 0 xung đột. Trong 50 XML đạt có 49 tệp tải mới và một tệp từ lần thử trước. Cả 50 thành viên ZIP khớp tên, khóa và SHA-256.
- So hiệu hai tập khóa cho đúng bốn chứng từ còn lại. Hai chứng từ gốc bị thay thế và hai chứng từ thay thế có tham chiếu XML tương ứng. Trạng thái nguồn qua `Row.Hold` giữ cả bốn. `Reader.Parse` cũng nhận diện tham chiếu trên hai bản thay thế. Giữ nguyên cả hai cặp để kiểm tra nghiệp vụ trước khi nhập.
- Bảng kê cũ có 5 trang đủ 10 dòng và trang 6 có 4 dòng. Cả bốn dòng cuối đều vào ZIP. Chưa có chữ ký của từng trang từ lần chạy cũ. Phiên xem lại dùng ngày bắt đầu **01/01/2026**, thứ tự khác. Đối chiếu theo khóa, không so theo vị trí.
- XML và manifest khớp đủ ba khoản trên 54 dòng. Trên 50 dòng có số tiền đọc trực tiếp từ Viettel, cả loại tiền, trước thuế, GTGT và tổng thanh toán đều khớp. Chưa có số tiền web để kiểm tra 4 dòng khác trong phần chưa đọc của phiên xem lại. Không suy rộng thành xác nhận đủ 54 dòng từ web. Không đăng nhập lại, không thu thập lại, không tự sửa dữ liệu.
- Dữ liệu cũ không lưu một số trường của trang web. Chế độ Theo Viettel giữ trống các khoản chưa biết. Xem số XML trong Đối chiếu XML và khung chi tiết. Mã băm là kiểm tra toàn vẹn, chưa xác nhận chữ ký số, kết quả của cơ quan thuế hay việc nhập hóa đơn.

## Các phép thử trên kho tách biệt

Chạy `./build.ps1` trong PowerShell tại thư mục collector. Kiểm thử trình duyệt dùng trang mô phỏng cục bộ. Không chạy lại toàn kỳ bằng bản mới trên cổng thật.

| Phạm vi | Kết quả |
|---|---|
| [MISA và lõi](dist/20261218-230834/tests.log) | 15 dòng PASS. 237 XML, 2 ZIP, thử lại riêng 3 số, trùng, xung đột, lỗi mạng, phân quyền, thiếu đĩa, tiếp tục, đổi công ty, trang lặp. |
| [Viettel, tệp và đối chiếu](dist/20261218-230834/tests-c5.log) | 30 dòng PASS. 54 dòng trên 6 trang, 2 ký hiệu, cập nhật chậm, ngày phát hành khác ngày lập, cuối ngày, tiền lẻ, tách gửi và mã CQT, thay thế, đăng nhập hết hạn và giới hạn tải. |
| Bộ đếm và ngoại lệ | 50 có sẵn, 0 mới, 4 cần kiểm tra, 0 thiếu, 50 trong ZIP. Tách 4 tệp lạ khỏi 4 số thiếu. Thử kỳ trống, chỉ tệp mới, kho chỉ có tệp, mất bản gốc, CSV đã lọc. |
| Toàn vẹn | Bỏ một thành viên hoặc thay nội dung trong gói thử 54 XML. Mỗi ca vẫn có 54 XML nguồn đạt, chỉ 53 thành viên khớp và định vị được đúng khóa lỗi. Kiểm tra Python độc lập trên gói 7/10 và 10/10 qua `Checks/verify_samples.py` đạt cả hai. |
| WPF | Trang 5 giữ lựa chọn khi đổi chế độ, trang 6 hiển thị 4 dòng. Đã thử tìm không dấu, lọc đúng 4 khóa, cỡ trang 10/20/50/100, chi tiết trước/sau và trả về đúng dòng. |
| [Bố cục](dist/20261218-230834/Kiem-thu-WPF/layout.txt) | 18/18 lượt đạt. Hai chế độ × 1366×768, 1920×1080, 2048×1120 × 100%, 125%, 150%. Quy đổi vùng cửa sổ sang DIP, giữ DPI Windows hiện tại. Còn thấy phân trang và nút chính, độ cuộn ngang bằng 0 với cột mặc định. |
| Bản giải nén | WPF, SQLite, trình duyệt ngoại tuyến và xác minh 237 XML cùng cả hai bộ Viettel đều đạt. Kiểm tra CRC, nội dung 540 tệp khớp thư mục xuất bản và SHA-256 của ZIP. |

## Ảnh WPF của bản giải nén

Các ảnh dùng kho thử riêng do bộ kiểm thử sinh ra. Chúng không phải ảnh chụp khách hàng thực tế.

[Đối chiếu XML](dist/20261218-230834/Kiem-thu-WPF/doi-chieu.png) · [Theo Viettel](dist/20261218-230834/Kiem-thu-WPF/viettel.png) · [Chi tiết](dist/20261218-230834/Kiem-thu-WPF/chi-tiet.png) · [Cửa sổ hẹp](dist/20261218-230834/Kiem-thu-WPF/small-WebTab.png)

SHA-256 gói Windows `3fab8b99bc5932730908aedf2e09c8559b89c2b3ad35fa84f60ea059194f40a6`. Giữ toàn bộ thư mục MTL-Collector sau khi giải nén. Tệp thực thi dùng các thư viện đi kèm.
