# Nghiệm thu C5 • MTL Invoice Collector

**18/12/2026** · Windows x64 · SDK .NET 10.0.404 · Nhánh cục bộ codex/collector-c5-viettel · Nền C4 tại 5a68d62. Phạm vi thay đổi chỉ trong collector/. Bộ thử tự động dùng SQLite riêng trong thư mục tạm và dữ liệu giả. Bộ thử này không mở cổng thật, không đọc tài khoản, không liên hệ máy chủ MTL Invoice hoặc IMAP. Không thay đổi dữ liệu mua vào, mã xuất Excel hay PostgreSQL. Không có migration SQLite.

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

## Kiểm tra bổ sung trên Windows • 18/12/2026

- **Tệp thật**. Sau khi người dùng đăng nhập, đã mở chi tiết đúng một hóa đơn đã phát hành trên Viettel và dùng nút tải XML của cổng. Đã đối chiếu với bảng kê một dòng chép từ màn hình. Collector ở chế độ **Tệp trên máy** nhận đúng 1/1, không thiếu, trùng, xung đột hay lệch ba khoản tiền. XML trong ZIP trùng SHA-256 với tệp tải về. Bộ kiểm tra của bản mới đọc lại gói thành công. Thử nghiệm này không xác nhận số lượng hóa đơn cả kỳ hoặc khả năng tải tự động trên tài khoản thật. Dữ liệu và định danh thật được giữ ngoài dự án.
- **Web**. Bản trước báo hạn chế truy cập nhưng không lưu đủ thông tin để kết luận nguyên nhân. Cách hiển thị của cổng có cả ký hiệu, số và ngày trong cùng một cột. Bổ sung nhận diện kiểu bảng này và tùy chọn nhà cung cấp kèm MST. Phân biệt ngày phát hành với ngày lập. Khi đọc chi tiết, chỉ chọn nút thông tin xác định được và kiểm tra định danh trước khi tải XML. Dừng khi có thông báo từ chối, khi cổng giới hạn truy cập hoặc từ chối yêu cầu nghiệp vụ.
- **Mô phỏng**. Đã chạy Checks/Issued.cs với dữ liệu giả. Chế độ danh sách không tải tệp. Lượt thu thập chọn đúng một XML và bỏ qua nút thao tác, ZIP, bản thể hiện. Khi MST bán sai, đổi cơ sở lọc ngày hoặc gán nhãn thao tác khác thì ứng dụng dừng. Có ca kiểm tra HTTP 403 và 429. Bộ thử MISA, Viettel, kiểm tra ZIP mẫu độc lập và khởi động WPF từ ZIP Windows vừa giải nén đều đạt.
- **Bản chạy mới**. Thư mục dist/20261218-182623 chứa tests.log, tests-c5.log và ZIP Windows x64. SHA-256 của MTL.Invoice.Collector-win-x64.zip là `070e330e5e772690102c271c6ea75661c0150272a89a9555aa43c5f4f6886fcd`.

## Bản 20261218-213139 • Chỉ kiểm tra danh sách Viettel

- Đã kiểm tra bộ lọc theo ngày phát hành và tên doanh nghiệp, MST của đơn vị đang hoạt động trên tài khoản thật. Sau khi đóng hộp thoại quyền Edge, nút Kiểm tra MST xác nhận thành công. Không kết luận nguyên nhân chỉ từ thông báo về số tab.
- Đã chạy Chỉ kiểm tra danh sách với hai ký hiệu, gồm hóa đơn đã phát hành, thay thế và bị thay thế. Đối chiếu hai chiều từng dòng trong SQLite ở chế độ chỉ đọc với bảng kê độc lập từ các trang trên cổng. Cùng MST người bán, mẫu số, ký hiệu, số, ngày hiển thị và trạng thái. Không có dòng chênh lệch, lượt nhận tệp hay gói xuất cho lượt này. Không kiểm tra ngày lập trong XML hoặc chữ ký số.
- Kiểm thử C5 mô phỏng đạt, gồm bộ lọc nằm cùng hàng, tên công ty không khớp, hộp chọn còn mở, phân trang khi dữ liệu cập nhật chậm và hai ký hiệu có số trùng nhau. Đã thử khởi động bản giải nén. SHA-256 ZIP Windows x64 `bd9bc10c8e5473be172946ccec59207e2a98b038db983af934e65a322b2012d0`.

## Chờ xác minh

| Hạng mục | Trạng thái | Cách kiểm tra tiếp |
|---|---|---|
| Viettel thật | Đạt với 1 XML tải thủ công và kiểm tra danh sách Web tự động. Chưa xác nhận tải XML tự động | Đăng nhập trực tiếp. Thử một ngày theo [C5.md](C5.md), đối chiếu số dòng, quyền, từng mẫu và máy tính tiền trước khi tải. |
| MISA thật | Chưa thử | Làm theo [HUONG-DAN.md](HUONG-DAN.md), kiểm tra danh sách trước. |
| P8 | Chờ kiểm thử nhập bán ra | Chưa có bộ nhập trong phiên bản này. Khi P8 có sẵn, chỉ thử nhập hai lần bằng dữ liệu giả theo [P8.md](P8.md). |
| Chữ ký | Chưa xác minh chữ ký số và bản Windows chưa ký mã | SHA-256 chỉ kiểm tra byte. Dùng công cụ nghiệp vụ phù hợp để xác minh chữ ký. |

Cổng thật có thể khác SSO, nhãn, loại bảng hoặc trường đang hiển thị. Nếu không nhận diện đủ tên và MST, phạm vi, quyền, danh sách hoặc tác vụ offline, ứng dụng dừng. Chọn đúng tệp từ cổng đã đăng nhập rồi dùng **Tệp trên máy**. Không gửi thông tin đăng nhập cho người hỗ trợ.
