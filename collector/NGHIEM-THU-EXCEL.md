# Nghiệm thu Excel bán ra cho MTL Invoice Collector

Ngày 19/12/2026 trên nhánh `codex/collector-c5-viettel`. Bản Windows x64 nằm trong [thư mục phát hành](dist/20261219-125539). [Cách sử dụng](XUAT-EXCEL.md).

## Thay đổi

Bảng WPF dùng một nút chung sau bộ lọc, trước CSV. `Desktop/Board.cs` chốt tập `filtered` trước Skip và Take. Danh sách các khóa được chọn tồn tại khi đổi trang và chế độ, giảm theo bộ lọc và được xóa khi đổi lượt. Tìm tên và mã hàng giữ nguyên toàn bộ hóa đơn.

`Core/SalesExport.cs` đối chiếu lượt với chỉ mục, sử dụng Store.Check, đọc lại tệp theo đường dẫn được kiểm soát, so SHA-256, kiểm tra cấu trúc, khóa người bán và số liệu bằng decimal. Bộ đọc Collector và hàm chuyển Excel dùng cùng DLHDon. Hộp thoại chia nhóm theo loại tiền, chỉ cộng các chứng từ thực xuất và cho xem lý do còn chờ. Lệnh lưu kiểm tra lại trước khi ghi, đọc lại cấu trúc, khóa, giá trị và tổng trên tệp tạm. Khi có thay đổi phải xác nhận lại. Không gọi IMAP, không ghi trạng thái đã nhập. Không xác thực chữ ký số.

Bộ ghi được tách từ `app/InvoiceWorkbook.cs` sang `app/InvoiceSheets.cs`. Hai ứng dụng dùng chung tệp này, `app/InvoiceItems.cs` và tài nguyên `app/InvoiceTemplate.xlsx`. Dự án Web thêm liên kết biên dịch tương ứng. Giữ nguyên API và cách xuất mua vào. Dữ liệu mẫu 207 hóa đơn chỉ được đọc để so bố cục. Không dùng mẫu có dữ liệu làm tài nguyên nhúng.

## Kết quả

| Bài kiểm tra | Quan sát |
|---|---|
| Đối chiếu mẫu mua vào | Hai sheet, mỗi sheet 10 cột, trùng độ rộng cột và styles.xml với mẫu sạch. Báo cáo 207 hóa đơn kết thúc ở dòng 213, hàng tổng hàng hóa ở 355. Mẫu gốc vẫn dùng dòng 35. |
| Kho hiện có | Chỉ xem trước ngoại tuyến. Trong 54 dòng có 50 hóa đơn VND đủ điều kiện, 63 dòng hàng, 4 chờ. Ba tổng cân đối. Không ghi ra file từ kho thật. |
| Viettel mô phỏng | Nguồn có 6 trang. WPF chia 20, 20 và 14 dòng. Khi đang ở trang cuối, xuất 50 hóa đơn với đủ 50 dòng hàng của bộ thử. Chọn 2 qua nhiều trang, lọc còn 3, 0 và nhóm chờ đều đúng. Kiểm tra ngày lập XML khác ngày phát hành. |
| MISA mô phỏng | Xuất được 234 trong 237 dòng ở lượt đầu, gồm 200 có sẵn và 34 tải mới. Sau thử lại đủ 237 XML trong hai ZIP. |
| XML và ZIP nhập tại máy | 3 hóa đơn giả, 5 dòng hàng. Trước thuế 632.376,313 VND, thuế 44.590,025 VND, thanh toán 676.966,338 VND. Tìm một sản phẩm trong hóa đơn 3 dòng giữ cả 3 dòng. |
| Biên và sai lệch | Đạt với 1, 494, 495, 510 hóa đơn. Bộ ghi xử lý được 0 dòng hàng. Quy tắc kho giữ chờ hóa đơn thiếu dòng tính tiền. Không tạo tệp khi kết quả trống. Thiếu tiền tệ, lệch tổng, điều chỉnh âm chưa xử lý, xung đột, sai MST, mẫu, ký hiệu, kỳ đều bị chặn. |
| Dữ liệu và công thức | Đã thử số 0 thật, số 0 đầu, chi nhánh, khách lẻ, số âm, cùng số khác ký hiệu, ngoại tệ, KCT, 0%, thuế lẻ, nhân, ROUND, chiết khấu, dòng diễn giải và chuỗi bắt đầu bằng =, +, - và @. Kiểm tra đầu vào khóa, đầu ra trùng tên bị khóa, thay đổi XML, hủy và dọn tệp tạm. |
| WPF và đóng gói | Chạy trên bản giải nén. 18 tổ hợp kích thước, chế độ và tỉ lệ quy đổi theo DIP đều đạt, không cuộn ngang ở các cột mặc định. Mở hộp thoại WPF và lưu vào đường dẫn thử, không tự bấm hộp thoại chọn tệp Windows. ZIP đã kiểm CRC, SHA-256, đối chiếu từng byte 541 tệp với thư mục phát hành. |
| Đọc độc lập | openpyxl 3.1.5 kiểm tra dữ liệu, định dạng và công thức. LibreOffice 26.2.6.3 mở bản sao bỏ giá trị lưu sẵn của 12 công thức, tính lại đúng và xuất PDF hai trang A4 ngang. Đã xem cả hai trang. Chưa thử Microsoft Excel. |
| Hồi quy | Mua vào 73 dòng PASS. Lõi và MISA 16, Viettel 37, bộ thử bán ra 6 nhóm PASS, có bài dùng chung. Web biên dịch thành công. Kiểm tra độc lập ZIP, bảng kê, SHA và CSV cho 7/10 và 10/10. Không thử tài khoản Web thật, không push, merge hoặc triển khai máy chủ. |

## Chạy lại

Giữ thư mục `app` và `collector` cạnh nhau. Tại thư mục gốc dùng Windows x64, PowerShell 7, .NET SDK 10 và trình duyệt đã cấu hình cho bộ kiểm thử Collector. Bản chạy đã đóng gói không cần SDK, Python hoặc Office để tạo Excel.

```powershell
pwsh -NoProfile -File ./collector/build.ps1
dotnet run --project collector/Checks -c Release -- sales ./collector/dist/thu-ban-ra
$sample = Get-ChildItem ./collector/dist/thu-ban-ra -Filter '*.xlsx' | Select-Object -First 1
python -X utf8 collector/Checks/verify_sales.py $sample.FullName
```

Để tính lại, thêm `--office "C:/Program Files/LibreOffice/program/soffice.com" --out ./collector/dist/thu-calc` vào lệnh Python. Đích phải là thư mục mới. Tập lệnh Python chỉ dùng với tệp giả do bộ thử tạo. Trong repository đầy đủ, chạy thêm `dotnet run --project tests -c Release` không kèm tham số và `dotnet build web -c Release` để kiểm tra mua vào và Web.

## Minh chứng

[Thanh công cụ Đối chiếu XML](dist/20261219-125539/Kiem-thu-WPF/normal-AuditTab.png) · [Theo Viettel](dist/20261219-125539/Kiem-thu-WPF/normal-WebTab.png) · [Hộp thoại trước khi lưu](dist/20261219-125539/Kiem-thu-WPF/xuat-excel.png) · [Tệp giả](dist/20261219-125539/Excel/MTL-BANRA-0000000001-001-20260501-20260531-3HD-VND.xlsx) · [Kết quả bán ra](dist/20261219-125539/tests-sales.log) · [Kết quả mua vào](dist/20261219-125539/tests-purchase.log)

SHA-256 gói Windows `06ebc33a751a7050a7c4acf041867d62ad4dc059e15e3b911164fed6bbfac1d0`.
