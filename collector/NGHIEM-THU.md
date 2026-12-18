# Báo cáo kiểm thử MTL Invoice Collector 1.0.0

Ngày 18/12/2026 • Windows x64 • .NET SDK 10.0.404 • Playwright .NET 1.66.0 • SQLite 10.0.16 (Microsoft.Data.Sqlite) • nhánh codex/collector-c1-c4 từ main@bd48c2d

## Kết luận

Bản portable đã chạy sau khi giải nén mới trên máy Windows. Luồng tải tự động được kiểm thử bằng bộ kết nối Playwright với trang mô phỏng trong trình duyệt. Chưa kiểm thử danh sách và tải trên tài khoản MISA thật. Người dùng chọn tự thử sau. **Chờ kiểm thử với bộ nhập bán ra P8**. Bản P6 hiện tại kiểm tra bên mua. Không đưa gói mẫu hoặc gói bán ra vào chức năng nhập lịch sử P6.

## Bằng chứng theo giai đoạn

| Phần | Phép thử thực hiện | Kết quả |
|---|---|---|
| C1 | Xây dựng bản tự chứa, mở WPF bằng --smoke ở thư mục TEMP mới, truy cập cả năm màn hình, khởi tạo kho SQLite, chạy Playwright trang cục bộ | Đạt, tiến trình trả 0. Bố cục được kiểm tra bằng ảnh kho trống, đã chỉnh lỗi tràn ngang ở khung 1260. Chưa kiểm tra tất cả mức DPI |
| C1 | Mở riêng phiên trình duyệt tương tác cho người dùng | Đã khởi chạy, đóng phiên theo lựa chọn người dùng, không chạy kiểm tra sau đăng nhập |
| C2 | Đọc trang mô phỏng bằng cùng Misa.cs và Surface.js, chế độ chỉ liệt kê | 205 thường qua các trang 100, 100, 5 và 32 máy tính tiền. 237 khóa, 0 lệnh tải. Phân biệt số trùng giữa ký hiệu. Kiểm tra một ngày lập đúng hai đầu mút, lọc riêng 32 hóa đơn |
| C2 | 200 XML đúng sẵn có, tải 37 còn lại | Lô 5 và 32. Cố tình thiếu 3 trong lô 32, hai lượt tiếp theo mỗi lượt chỉ yêu cầu 3. Gói đầu gồm 234, thiếu 3 |
| C2 | Tải lại phần thiếu và chạy lại cùng kỳ | Chỉ yêu cầu 3, sau đó 237 XML hợp lệ. Tùy chọn chỉ mới xuất 3. Chạy lại không có yêu cầu tải mới, tập SHA-256 giữ nguyên |
| C2 | PDF đến trước, ZIP kèm PDF, thông báo cũ và mã tác vụ mới, HTML giả XML | Không lấy nhầm thông báo cũ. Loại PDF và HTML. Trong kịch bản mô phỏng, phần không trả tệp gây timeout, giới hạn số lần thử được kiểm tra với lô thiếu |
| C2 | MST khác chi nhánh, chuyển công ty, hết phiên, từ chối quyền, lặp trang, hủy | Đều dừng hoặc từ chối và giữ lịch sử. Không thử vượt quyền hoặc tự xác thực |
| C3 | XML có namespace, khách lẻ, trùng SHA, cùng khóa khác tiền, sai MST, sai kỳ, ngoài lô, thiếu tiền tệ, điều chỉnh, thay thế, tổng lệch, số âm | Đúng quy tắc lưu, giữ riêng hoặc chờ. Không kiểm chứng chữ ký số. Tệp mẫu chứa chuỗi minh họa thay chữ ký |
| C3 | DTD, độ sâu, ZIP lỗi, đường dẫn thoát, tên trùng, ZIP con, quá số mục hoặc kích thước | Bị từ chối. Tính SHA trên byte gốc |
| C3 | Mở kho đồng thời, đóng rồi mở khi còn lượt chạy, mất tệp, tệp bị đổi, tệp chưa kịp vào chỉ mục | Khóa kho, giữ lượt gián đoạn và phục hồi khi nhận lại XML. Giả lập ổ thiếu chỗ bằng bộ đo dung lượng trả 0. Không làm đầy ổ thật hoặc cưỡng bức tắt máy |
| C4 | Xác minh độc lập bằng trình chạy --verify và Python zipfile, ElementTree, hashlib | 2 phần 200 + 37, 237 SHA riêng biệt trùng bảng kê. CSV đối chiếu 237 dòng, CSV cần kiểm tra 0 dòng ở lần cuối. Bản sao thay đổi trong TEMP bị từ chối với mã 2 |
| C4 | Bộ so sánh cho lần nhập P8 sau này | JSON giả trùng khớp được chấp nhận, thay một khoản tiền bị phát hiện. Không có thao tác nhập P8 thực tế |

## Số liệu bộ mẫu

MST giả 0000000001-001. Kỳ 01/05/2026 đến 31/05/2026. Mỗi hóa đơn có một dòng. Đơn vị VND.

| Ký hiệu | Số hóa đơn | Dòng | Trước thuế | Thuế | Thanh toán |
|---|---:|---:|---:|---:|---:|
| 1C26TAA | 205 | 205 | 20.500 | 1.640 | 22.140 |
| 1C26MBB | 32 | 32 | 3.200 | 256 | 3.456 |
| Tổng | 237 | 237 | 23.700 | 1.896 | 25.596 |

## Tái lập

Từ collector, chạy PowerShell 7 với các lệnh trong README. Lệnh ./build.ps1 chạy dotnet restore Checks --locked-mode, dotnet build Checks -c Release, Checks.exe sample, dotnet restore Desktop --locked-mode -r win-x64 với SelfContained=true, dotnet publish Desktop -r win-x64 --self-contained true -c Release, giải nén, chạy --smoke và --verify. Nhật ký từ Checks có trong dist/20261218-165845/tests.log của bản bàn giao. Không đưa thư mục dist hoặc hồ sơ thử vào Git.

Các lỗi phát hiện khi phát triển đã được xử lý gồm ánh xạ dữ liệu Playwright sang kiểu C#, kích thước vùng cuộn WPF và tham số MSBuild qua PowerShell. Kết quả cuối không có lỗi build. Gói mẫu được kiểm tra lại bằng bộ đọc Python tách biệt với mã C#. Đã chạy dotnet run --project tests -c Release trong bản sao tạm chỉ có app và tests ở bd48c2d. Bộ kiểm thử mặc định trả 0, bao gồm mẫu Excel, số âm, làm tròn, chiết khấu, khôi phục chỉ mục và xung đột SHA. Không chạy quét IMAP thật, không thay đổi app, web, cơ sở dữ liệu, dữ liệu cũ hoặc Production.

## Tệp phát hành kiểm tra

- MTL.Invoice.Collector-win-x64.zip • 110.769.210 byte • SHA-256 f87ad163d011e61b1d868cc52b05c99d12e86d2519108ed39f763ba436d2fc94
- Mau-237.zip • 48.271 byte • SHA-256 06dfbb30d319bbb1d36cf4a21e01c0f97484c61ea5322ce1ddb042556197441d

## Điểm cần xác nhận trước khi dùng diện rộng

Người dùng cần thử một ngày sau đăng nhập thật, kiểm tra MST, nhãn, bộ lọc, phân trang, menu ba chấm, mục máy tính tiền và dạng thông báo nền trên đúng phiên bản MISA. Nếu không hiển thị MST liên tục hoặc bảng ảo, bộ lọc, tab, iframe, mã yêu cầu, nút tải không được nhận diện chắc chắn thì Collector dừng. Chưa kiểm thử việc chuyển hướng giữa các tên miền khác. Tùy chọn tải thủ công vẫn đi qua cùng bộ kiểm tra. Bộ thử không chứng minh tính đầy đủ ngoài danh sách người dùng được xem. Chưa đánh giá chấp nhận hóa đơn điều chỉnh, thay thế hay chống nhập trùng trên P8 thật.
