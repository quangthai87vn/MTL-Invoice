# Nghiệm thu C5 • MTL Invoice Collector

**18/12/2026** · Windows x64 · SDK .NET 10.0.404 · Nhánh cục bộ codex/collector-c5-viettel · Nền C4 tại 5a68d62. Phạm vi thay đổi chỉ trong collector/. Dùng SQLite riêng trong thư mục tạm và dữ liệu giả. Không mở cổng thật, không đọc tài khoản, không liên hệ máy chủ MTL Invoice hoặc IMAP. Không thay đổi dữ liệu mua vào, mã xuất Excel hay PostgreSQL. Không có migration SQLite.

## C5.1 và C5.3 • Đối chiếu ngoại tuyến

Bộ mẫu dùng đơn vị giả 0000000001-001, mẫu 1, ký hiệu C26TAA, 10 số chẵn từ 2 đến 20, ngày lập 12/05/2026. Trên bảng kê số 2 khớp số 00000002 trong XML. Số hiển thị từ XML giữ số 0. Mỗi hóa đơn có một dòng hàng.

| Lượt | Mới | Đã có | Thiếu | XML trong ZIP | Trước thuế | GTGT | Thanh toán |
|---|---:|---:|---:|---:|---:|---:|---:|
| KQ-07 | 7 | 0 | 3 | 7 | 700 | 56 | 756 |
| KQ-10 | 3 | 7 | 0 | 10 | 1.000 | 80 | 1.080 |

- Cả ba khoản tính theo VND giả lập. CSV, XLSX tĩnh và XML được đọc qua mã ứng dụng. Bảng kê có công thức bị chặn. Chọn nhầm tiền tệ hoặc sai số tiền thì giữ lại để kiểm tra. Bộ thử sai số liệu loại 2 trong 10 khỏi gói. Không tự gán VND.
- ZIP đầu có các đường dẫn trùng tên. Đúng 1 lần nhận trùng SHA-256, 1 XML sai MST và 1 PDF. Thiếu chính xác 16, 18 và 20. Kết quả thứ hai dùng lại 7 bản hợp lệ. Xuất riêng phần mới cho 3 bản. Nhập lại cả hai ZIP vẫn có 10 khóa, tổng 1.080. Không có danh sách thì không xác nhận toàn kỳ.
- Đã thử bán lẻ không MST mua, phiên bản khác hash, trùng giữa hai nguồn, cùng số khác ký hiệu, hóa đơn điều chỉnh USD âm, thay thế, tham chiếu, XML mất, sai SHA, DTD, ZIP vượt phạm vi, tệp kèm, thiếu dung lượng, khóa kho, khởi động lại. Bản nháp đã biết không được tự đưa vào gói khi bổ sung tệp không kèm bảng kê.
- Kiểm tra độc lập bằng **Checks/verify_samples.py** trên cả hai thư mục. Đã đối chiếu từng SHA gốc, nội dung ZIP, MST người bán, tập số, tổng XML với bảng kê, manifest, cấu trúc của hai CSV và danh sách thiếu. Đã sửa trường hợp CSV thêm nháy đơn trước mã băm bắt đầu bằng hai chữ số có số đầu là 0. Định danh số có số 0 đầu vẫn được bảo vệ.

## C5.2 • Trình duyệt mô phỏng

Dùng Playwright với trang Checks/viettel.html được phục vụ cục bộ. Chặn yêu cầu ngoài trang thử. Trình duyệt phát sinh tệp tải thật từ dữ liệu giả. Mô phỏng không chứng minh giao diện thật tương thích.

- Chỉ kiểm tra danh sách qua 2 trang, 10 khóa, không yêu cầu tải. Lô tối đa 2 theo nhãn trên trang. Đã thử nút tải chỉ bật sau khi chọn, chi tiết, tải nhiều, lưu trữ ZIP và tệp PDF đến trước ZIP. Đã xử lý bảng tải xuống nội bộ của Edge để không nhận nhầm là chuyển sang công ty khác.
- Tạm dừng khi tác vụ offline chưa xong sau 6 khóa. Đóng và mở lại trình duyệt cùng kho, tiếp tục đúng mã yêu cầu, bỏ tác vụ quá cũ hoặc sai mã, không gửi lại lô cũ. Nhận 4 khóa còn lại, kiểm tra gói 10 XML.
- Lô thiếu chỉ thử phần chưa nhận. Kiểm tra giới hạn thử lại, mất mạng mô phỏng bằng tình huống không có tệp trả về, sai tên đơn vị, MST chi nhánh sai, đổi công ty, đổi ngày lọc, trang lặp, thiếu quyền và hết phiên. Luồng không tự xử lý mật khẩu, OTP hay CAPTCHA.

## MISA và bản Windows

- Kiểm thử hồi quy MISA mô phỏng với 237 khóa. Có sẵn 200 bản, chọn 37 bản, thiếu 3 sau các lượt thử. Tiếp tục đúng 3 khóa, tổng 237 trong 2 ZIP. Kiểm tra tải lại, thông báo cũ, tạm dừng, phiên, quyền và chuyển công ty. Xác minh lại gói mẫu 237 XML lưu từ C4.
- Bản Windows tự chứa chạy từ thư mục giải nén tạm. Bài thử WPF đọc hồ sơ định dạng C4, lưu và chuyển qua lại hai nhà cung cấp cùng MST, kiểm tra nhà cung cấp mặc định, mở ánh xạ bảng kê, nhập ZIP thử qua bộ xử lý chung, mở chi tiết, chuyển 5 màn hình, mở SQLite và chạy trình duyệt mô phỏng. Đã chỉnh cột bị co và kiểm tra lại hiển thị số hóa đơn có số 0 đầu.
- Chạy lại bằng PowerShell 7 trong collector với `./build.ps1`. Thư mục dist/20261218-174640 có tests.log, tests-c5.log và các gói ZIP đi kèm SHA-256. Bản ZIP Windows nặng 110.826.869 byte, SHA-256 `41763ad61a1d3d1accc6cc408cce981b95042e7d94d38e15bee2551cd4e875d6`. Kiểm thử độc lập bằng `python Checks/verify_samples.py dist/20261218-174640/Mau-Viettel`.

## Chờ xác minh

| Hạng mục | Trạng thái | Cách kiểm tra tiếp |
|---|---|---|
| Viettel thật | Chưa thử theo lựa chọn của người dùng | Đăng nhập trực tiếp. Thử một ngày theo [C5.md](C5.md), đối chiếu số dòng, quyền, từng mẫu và máy tính tiền trước khi tải. |
| MISA thật | Chưa thử | Làm theo [HUONG-DAN.md](HUONG-DAN.md), kiểm tra danh sách trước. |
| P8 | Chờ kiểm thử nhập bán ra | Chưa có bộ nhập trong phiên bản này. Khi P8 có sẵn, chỉ thử nhập hai lần bằng dữ liệu giả theo [P8.md](P8.md). |
| Chữ ký | Chưa xác minh chữ ký số và bản Windows chưa ký mã | SHA-256 chỉ kiểm tra byte. Dùng công cụ nghiệp vụ phù hợp để xác minh chữ ký. |

Cổng thật có thể khác SSO, nhãn, loại bảng hoặc trường đang hiển thị. Nếu không nhận diện đủ tên và MST, phạm vi, quyền, danh sách hoặc tác vụ offline, ứng dụng dừng. Chọn đúng tệp từ cổng đã đăng nhập rồi dùng **Tệp trên máy**. Không gửi thông tin đăng nhập cho người hỗ trợ.
