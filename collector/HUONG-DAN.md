# MTL Invoice Collector • Hướng dẫn Windows

**C5 API r5.4.1** · [Sổ tay vận hành và chuyển máy](VAN-HANH.md). Trong ứng dụng, chọn **Hướng dẫn → Mở hướng dẫn vận hành** để đọc ngoại tuyến.

**C5 hỗ trợ MISA meInvoice và Viettel S-Invoice.** Xem [C5.md](C5.md) để thử với tệp giả, nhập XML/ZIP, ánh xạ bảng kê và dùng Viettel. Mở **… → Web và tệp** ở góc trên bên phải để truy cập bảng cấu hình Web cũ. Xem [Đối chiếu XML và đọc kết quả](DOI-CHIEU.md). Chọn đúng nhà cung cấp và nguồn trước khi thao tác.

Phần đầu hướng dẫn Viettel API. Các bước cho MISA meInvoice nằm cuối tài liệu. Chương trình giữ nguyên byte XML và làm việc với kho riêng theo tài khoản Windows. Không cần cài .NET, Docker, PostgreSQL hoặc Thunderbird.

## Giao diện r5 trên Windows

1. Vào **Công ty & API** → **Thêm công ty**. Nhập MST người bán, thư mục cha và tài khoản S-Invoice. Chọn ghi nhớ để Windows bảo vệ mật khẩu cho đúng MST và tài khoản. Để trống mật khẩu đã lưu khi sửa. Bỏ ghi nhớ và nhập mật khẩu để dùng một lượt. Thay thư mục chỉ đổi vị trí làm việc, các tệp cũ giữ nguyên.
2. **Kiểm tra kết nối** đọc trang đầu. **Tải thử 20 HĐ** đọc danh sách và tải tối đa 20 khóa riêng biệt vào thư mục thử. Xem lại ngày trong phần mở rộng. Các thử nghiệm này không thêm lịch sử sản xuất. Biểu tượng cấu hình cho biết đã lưu thông tin, trạng thái đăng nhập được xác định khi gọi API.
3. Mở **Tải hóa đơn** và chọn kỳ theo ngày lập. Màn hình này dùng trực tiếp Viettel API. Mặc định tháng này theo giờ Việt Nam. Nâng cao có loại hóa đơn, nhóm điều chỉnh, kiểm tra lại phiên bản và thử mọi trang ngoài kho. Nút tải chính lấy mọi trang của kỳ. Collector phân biệt kỳ trống với lỗi tra cứu. Nếu trang đầu trả HTTP 400 kèm báo không tìm thấy hoặc lỗi chung không có chi tiết phù hợp, Collector có thể kiểm tra lại qua getInvoicesAll với cùng MST, ngày lập, loại và nhóm. Nếu chưa xác nhận được danh sách, không ghi nhận kỳ trống. Nút **Chọn ngày** kèm ngày có XML trong lịch sử chỉ thay đổi bộ lọc. Để tải, xem lại ngày rồi bấm **Tải hóa đơn**.
4. **Mở thư mục** mở Ban-xuat trong thư mục Viettel theo MST. Bản đọc được chia theo năm, tháng và loại tệp. Nếu thiếu XML, PDF có thể tạm dùng ngày phát hành trong danh sách. Tên gốc lấy từ ZIP hoặc tên PDF an toàn. Nếu thiếu, dùng mẫu số, ký hiệu và số. Khi tên xung đột, giữ bản cũ và phân biệt cả cặp mới bằng hậu tố. Dấu ba chấm có **Mở kho gốc** và **Tạo lại bản xuất** từ tệp đã kiểm tra.
5. Xem **Cần kiểm tra** để tải bù cả lượt. Mở chi tiết để chỉ tải phần thiếu của một hóa đơn. Giữ Ctrl hoặc Shift hay dùng ô chọn để xuất riêng. **Xuất Excel** lấy các trang đã lọc, cho chọn một tiền tệ và hiển thị dòng bị loại. Kiểm tra tệp không xác nhận chữ ký số.
6. Dùng **… → Web và tệp** ở góc trên bên phải để trở về kho Web, đăng nhập MISA hoặc Viettel thủ công, hoặc nhập tệp trên máy. Mở menu ba chấm để đối chiếu kho, đọc lại mã, đồng bộ, xuất CSV hoặc đóng phiên.

### Danh sách Viettel r5.4

- Vào **Hóa đơn bán ra** để xem bảng hóa đơn đã phát hành của lượt Viettel. Chọn biểu tượng góc nhìn bên phải **Bộ lọc** để chuyển giữa **Danh sách Viettel**, **Danh sách gọn**, đối chiếu XML và bảng số tiền nguồn.
- Chọn **Cột hiển thị → Hiện đủ 16 cột** để xem cả các cột ẩn trên màn hình nhỏ. Kéo ngang phần bảng. Chọn **Tự động theo cửa sổ** để trở về bố cục thích ứng. Bấm tiêu đề để sắp xếp trên tất cả các trang. Dùng nút thông tin hoặc nhấn Enter trên dòng đã chọn để xem chi tiết. Biểu tượng XML và PDF mở bản đã lưu sau khi kiểm tra tệp.
- Trong **Tìm nâng cao**, chọn ngày phát hành hoặc ngày lập, mẫu, ký hiệu, trạng thái hóa đơn, trạng thái gửi CQT và báo cáo 04SS rồi bấm **Tìm kiếm**. Các điều kiện kết hợp với ô tìm nhanh và bộ lọc tệp trên dữ liệu của lượt hiện tại. **Đặt lại** gỡ các điều kiện. Muốn tìm ngoài lượt hiện tại, mở lượt khác trong **Lịch sử tải** hoặc tải kỳ khác.
- Nhãn xanh dương **Đã phát hành**, cam **Hóa đơn thay thế** và xám **Bị thay thế** mô tả nghiệp vụ. Khi chỉ có API, Collector dùng nhóm hóa đơn, ngày phát hành và XML đã kiểm tra, gồm cả các tham chiếu thay thế khớp trong lượt. Mở chi tiết để xem nguồn và tình trạng tệp. Tổng theo danh sách có thể gồm cả hai chứng từ của một cặp thay thế.
- Dấu **—** nghĩa là chưa có dữ liệu cho ô đó. Giờ chỉ hiện nếu được nguồn cung cấp. XML có MCCQT không tự xác nhận trạng thái gửi, kê khai hoặc chuyển đổi.
- Muốn bổ sung thông tin Web cho hóa đơn API, chọn **Đồng bộ Web** hoặc **… → Đồng bộ trạng thái Viettel**. Đăng nhập thủ công trong cửa sổ riêng của Collector. Mở **Hóa đơn đã phát hành**, chọn **Ngày phát hành**, tất cả trạng thái và bỏ giới hạn bổ sung. Quay lại Collector rồi bấm đồng bộ lần nữa. Ứng dụng kiểm tra MST và đối chiếu khóa, mẫu, ngày phát hành cùng các khoản tiền có thể so sánh. Thao tác chỉ đọc trạng thái từ Viettel, ghi kết quả đối chiếu vào lịch sử cục bộ và giữ nguyên XML, PDF, gói nhập. Nhãn không đọc được vẫn để trống hoặc ghi rõ dữ liệu cũ.

### Tải cả năm bằng Viettel API r5.4

**Đã đối soát hóa đơn có số** cho biết các hóa đơn có số đã khớp giữa danh sách tháng, báo cáo đối soát kỳ và tệp đã tải. Mở **Chi tiết đối soát theo tháng** để xem khoảng Viettel báo không tìm thấy bản ghi và các dòng chỉ có ký hiệu, số âm. Chọn **Tra lại cả kỳ** khi cần. Các lượt cũ giữ nguyên thông tin tại thời điểm thu thập.

- Thẻ thống kê tính trên tất cả các trang theo bộ lọc. Khi tổng toàn kỳ chưa chắc chắn, nhãn ghi rõ đang tính theo danh sách. Tổng thanh toán cộng các dòng hiển thị, có thể gồm cả hóa đơn thay thế và bị thay thế. Không dùng số này làm doanh thu. Nếu khác tiền tệ hoặc thiếu số tiền, ứng dụng giữ dấu gạch.
- Bộ lọc **Thay thế / bị thay** hiển thị hai phía nếu tìm được tham chiếu đúng trong XML. Trạng thái đủ tệp tách riêng khỏi kiểm tra nghiệp vụ. Mất PDF, hỏng XML, sai số tiền và xung đột vẫn cần xử lý.
- Bộ lọc **XML không có MCCQT** giúp kiểm tra riêng các tệp không có thẻ mã. Thông tin chưa có trên API được ghi rõ trong chi tiết. Không suy ra kết quả gửi CQT, kê khai hay chuyển đổi từ việc đã tải đủ tệp.

Mở **Tải hóa đơn**, nhập khoảng ngày lập rồi bấm **Tải hóa đơn**. Collector đọc từ tháng mới đến tháng cũ. Mỗi trang tối đa 20 dòng, nút tải chính lấy các trang tiếp theo. Kiểm tra loại và nhóm trong **Tùy chọn nâng cao**. Lượt mới mặc định **Tất cả loại** và **Tất cả nhóm** để lấy cả hóa đơn gốc, thay thế và điều chỉnh. Khi tải bù, Collector dùng bộ lọc đã lưu của lượt cũ.

Nếu Viettel trả ký hiệu nhưng số âm và thiếu số hóa đơn trong invoiceNo, Collector ghi vị trí dòng trong **Xem lý do từng dòng**. Ứng dụng không đoán số, không yêu cầu tệp cho dòng đó.

Khi đã tải đủ cặp cho những tháng có danh sách nhưng vẫn còn khoảng chưa xác nhận, Collector có thể đối soát toàn kỳ một lần. Áp dụng cho lượt thường từ 2 đến 12 tháng, tất cả loại và nhóm, không tạm bỏ qua tháng theo lựa chọn. Kết quả cho biết số khóa khớp, số khóa cần tra thêm và số dòng có số âm. Báo cáo riêng có thể bao gồm cả những dòng thiếu số và trạng thái khác 1. Không cộng số dòng hai nguồn với nhau.

**Ban-xuat** chứa các cặp XML và PDF đã xuất. **Gói nhập XML** chỉ chứa tệp đủ điều kiện nhập. Hóa đơn thay thế cần xem xét trước khi nhập nên có thể có mặt trong thư mục xuất dù chưa nằm trong ZIP.

- Khi Viettel từ chối trang đầu vì khoảng ngày quá dài theo mã nhận diện được, hoặc cả hai lệnh tra danh sách cùng trả HTTP 400 chung thuộc nhóm có thể kiểm tra lại, Collector thử chia đôi khoảng ngày. Nếu cả hai nửa đều tiếp tục lỗi, những tháng liên tiếp bị từ chối chỉ được tra theo tháng cho đến khi có tháng trả danh sách hợp lệ.
- **Đã tải một phần · Chưa đủ kỳ** nghĩa là các số XML và PDF chỉ tính trên danh sách đã nhận. Xem dòng **Chưa xác nhận** để biết khoảng còn thiếu. Không dùng tổng tiền hoặc gói ZIP này làm kết quả đủ kỳ. Khi không nhận được dòng nào mà vẫn còn khoảng chưa xác nhận, ứng dụng không ghi lượt trống.
- Nút **Chọn** kèm khoảng ngày điền lại phần chưa xác nhận gần nhất trong một tháng. Kiểm tra rồi bấm tải nếu muốn thử riêng. Để đối chiếu lại đủ kỳ, mở lượt **Chưa đủ kỳ** trong **Lịch sử tải** rồi chọn **Cần kiểm tra → Tra lại cả kỳ**. Ứng dụng lập lượt mới với kỳ và bộ lọc ban đầu, dùng lại tệp đúng phiên bản còn nguyên vẹn. Lượt trước giữ nguyên.
- Lỗi phiên, quyền, yêu cầu xác thực, sai MST, giới hạn tần suất hoặc lỗi giữa các trang của cùng kỳ vẫn dừng. Nếu một tháng liên tục trả 400, kiểm tra khoảng ngày đó trên S-Invoice. So sánh theo cùng loại, nhóm và ngày lập. Nếu cần, cung cấp cho Viettel thời điểm thử, tên lệnh, kỳ và mã HTTP. Giữ kín thông tin đăng nhập.

#### Khi danh sách dừng giữa năm

1. Chọn **Sao chép chẩn đoán** ngay trong hộp kết quả trước khi đóng. Nút có cả ở màn hình thử. Mỗi dòng cho biết thời gian Việt Nam, phiên bản và SHA mã nền, lệnh, kỳ, thứ tự tháng, trang, số dòng tạm, loại, nhóm, HTTP, kiểu dữ liệu, tín hiệu Retry-After, điều kiện xử lý và quyết định. Nội dung này chỉ giữ trong bộ nhớ đến khi đóng hoặc bắt đầu lượt mới. Chỉ chia sẻ phần chẩn đoán cần thiết.
2. Nếu cả hai lệnh bị từ chối ở trang đầu một tháng trọn vẹn và phản hồi thứ hai thuộc nhóm cho phép xử lý thủ công, chọn **Tải các tháng còn lại**. Xem lại MST, kỳ gốc và tháng bị bỏ qua. Nhập lại mật khẩu nếu cần, sau đó xác nhận. **Quay lại** hủy lựa chọn và xóa mật khẩu vừa nhập. Ứng dụng tra lại các tháng còn lại từ đầu. Dòng tạm của lượt đã dừng chưa được công nhận.
3. **Xem lý do từng dòng** cho biết mã lỗi, khoảng ngày, trang và vị trí trong trang. Ví dụ, 12/13 dòng hợp lệ và 12/12 đủ cặp nghĩa là còn một dòng cần đối chiếu. MISSING_TEMPLATE là thiếu mã mẫu. INVOICE_NO_FORMAT là số đầy đủ chưa đúng định dạng hỗ trợ. Kiểm tra bản gốc trên Viettel trước khi xử lý. Tệp có sẵn, tệp tải mới và bản sao xuất ra được đếm riêng.
4. Muốn kiểm tra tháng 8/2026, dùng cùng công ty, loại, nhóm và ngày lập từ 01/08 đến 31/08. Nếu vẫn gặp 400 và không có cảnh báo quyền, phiên hoặc tần suất, thử 01–16 rồi 17–31. Nếu tháng riêng chạy được, so sánh giờ, thứ tự gọi và tín hiệu giới hạn với lượt cả năm. Nếu chỉ một khoảng lỗi, thu hẹp đến ngày có hóa đơn đã biết rồi nhờ Viettel đối chiếu. Dùng **Tra lại cả kỳ** để kiểm tra đầy đủ. Với lượt thiếu cũ chưa lưu chi tiết khoảng ngày, cần tra lại cả kỳ trước khi tải bù từng hóa đơn.

## 1. Mở ứng dụng để dùng MISA

Mở **… → Web và tệp** rồi chọn **MISA meInvoice** sau khi khởi động.

1. Giải nén toàn bộ ZIP vào thư mục riêng trên Windows x64. Chạy **MTL.Invoice.Collector.exe** trong thư mục MTL-Collector. Giữ cả thư mục .playwright, DLL và các tệp đi kèm. Bản nội bộ chưa ký mã.
2. Ứng dụng ưu tiên Chromium tương thích đã cài cho Playwright và dùng Microsoft Edge nếu chưa có. Nếu máy thiếu Edge hoặc chính sách máy ngăn chạy, chạy **Cai-Chromium.cmd** để tải Chromium cho người dùng hiện tại từ nguồn Playwright. Cần Internet cho bước này và khi truy cập MISA. Không có trình duyệt bên trong ZIP.
3. Nhập tên doanh nghiệp và MST 10 chữ số. Nếu là chi nhánh, thêm dấu gạch ngang và 3 số. Nhấn **Lưu hồ sơ**. Có thể nhập tên và MST tiếp theo để lưu nhiều hồ sơ.
4. Chọn khoảng ngày lập, tính cả hai đầu theo ngày Việt Nam. Giữ **Tất cả** hoặc gõ ký hiệu, ví dụ 1C26TAA. Collector đọc toàn bộ danh sách rồi lọc chính xác ký hiệu trước khi chọn dòng.
5. Kho mặc định nằm dưới %LOCALAPPDATA%\MTL Invoice Collector\MTL-Collector-Store. **Chọn kho** dùng một thư mục cha trên ổ NTFS cục bộ và tạo MTL-Collector-Store bên dưới. Dùng nơi riêng, ngoài thư mục chương trình, mã nguồn, mua vào, hộp thư, OneDrive, data và history. Đổi kho không di chuyển dữ liệu. Đóng ứng dụng trước khi sao lưu nguyên thư mục kho, kể cả tệp SQLite. Kho giới hạn quyền Windows, không mã hóa riêng.

## 2. Thử một kỳ nhỏ

- Chọn một ngày có ít hóa đơn. Nhấn **Mở MISA và đăng nhập**. Tự nhập thông tin trong cửa sổ trình duyệt mới. Nếu có OTP hay CAPTCHA, hoàn thành trực tiếp. Không cung cấp các thông tin này cho người hỗ trợ.
- Dùng phân hệ **Phát hành hóa đơn** tại https://app3.meinvoice.vn/v3/. Chọn đúng doanh nghiệp. Mở Hóa đơn → Hóa đơn. Giữ một tab phát hành, bỏ tìm kiếm cũ và giới hạn số hóa đơn. Hiển thị tên, MST đơn vị đang hoạt động, tổng dòng, ngày lập, mẫu và ký hiệu, số hóa đơn, trạng thái hoặc thời gian phát hành. Để bộ lọc đơn vị ở Tất cả trong phạm vi được cấp quyền.
- Nhấn **Kiểm tra MST**. Nếu chưa đọc được, mở khu vực thông tin đơn vị đang hoạt động ngay trên màn hình danh sách. Nếu chỉ thấy trang đăng nhập hoặc MST khác, không chạy. Nếu giao diện không cung cấp trường cần thiết, dùng nhập thủ công và báo tên bước lỗi. Không gửi ảnh đăng nhập, URL chứa mã, hóa đơn, cookie hoặc mật khẩu.
- Đánh dấu **Chỉ lập danh sách** rồi bấm **Lập danh sách**. Đối chiếu số khóa, ký hiệu và mục máy tính tiền với giao diện. Nếu MISA không hiển thị mục máy tính tiền riêng, phạm vi được ghi rõ trong báo cáo. Kết quả này chưa bao gồm phần bị ẩn hoặc chưa được cấp quyền.
- Bỏ dấu kiểm, bấm **Thu thập XML** một lần để chạy thông thường. Không thao tác trên tab MISA khi đang chạy. Collector lập danh sách trước, đối chiếu XML cũ, chọn từng lô cùng mẫu và ký hiệu, chờ tải, kiểm tra từng XML rồi duyệt lại danh sách. Tối đa 100 dòng mỗi lô, giảm theo giới hạn hiển thị. Không chọn chéo trang. Lô thiếu chỉ thử lại phần thiếu, tối đa ba lượt gồm lượt đầu.
- Nếu MISA chuẩn bị tệp nền, Collector chỉ tự chọn thông báo gắn được với mã yêu cầu mới. Trường hợp không rõ, tự chọn đúng thông báo và dùng **Nhập XML / ZIP**. Collector không nhập email thông báo hoặc vượt giới hạn. Không có bước tự động lập, ký, phát hành, chỉnh sửa hay hủy hóa đơn.

## 3. Gián đoạn và ngoại lệ

- **Tạm dừng** và **Hủy** dừng công việc tại điểm an toàn. Có thể chờ thao tác trình duyệt đang thực hiện kết thúc. Không xóa chứng từ. **Lịch sử** → chọn lần chạy → **Mở lần đã chọn**. Đăng nhập lại nếu cần. **Tiếp tục** và **Thử lại phần thiếu** tạo lượt đối chiếu mới, kiểm tra MST, lập lại kỳ và chỉ tải khóa chưa có bản dùng được. Nếu danh sách mất khóa so với lần trước, đối chiếu với MISA rồi bắt đầu lượt mới. Khi MISA đổi trang, tab, yêu cầu xác thực hoặc chặn quyền, chương trình có thể dừng an toàn.
- **Kiểm tra lại phiên bản cả kỳ** yêu cầu tải lại cả bản đã có để so SHA-256. Dùng với Bắt đầu mới. Cùng khóa khác byte sẽ giữ mọi phiên bản và loại khỏi gói. Không chọn bản thay thế tự động.
- **Nhập XML / ZIP** cho phép chọn nhiều tệp. Mở lần liệt kê đúng kỳ trước để đối chiếu danh sách cũ. Nếu chưa có danh sách, chương trình ghi nhận các XML hợp lệ trong phạm vi như một bộ chưa xác minh đầy đủ. ZIP lẫn PDF được đọc theo nội dung. Tệp cần kiểm tra có thể nằm trong Can-kiem-tra dưới dạng .bin. Không chạy tệp này hoặc đổi đuôi để nhập. Nếu tệp vượt 128 MiB, giữ tại nguồn và chia nhỏ bên ngoài Collector.
- **Cần kiểm tra** liệt kê ngoại lệ của lượt đang chọn. Nhấn vào dòng để đọc lý do. Thiếu tiền tệ, lệch tổng, chiết khấu cần xác minh, hóa đơn liên quan hoặc có nhiều phiên bản sẽ được giữ riêng. Không tự gán VND. Thiếu MST bên mua ở khách lẻ vẫn được chấp nhận. Chữ ký được giữ nguyên, chưa kiểm chứng tính hợp lệ.
- Sau sự cố ổ đĩa, giải phóng dung lượng, mở lại đúng kho, kiểm tra lịch sử rồi Tiếp tục. Tệp chưa hoàn tất không được tính. Nếu thấy bản .damaged, giữ riêng để điều tra. Không mở cùng kho bằng hai phiên.

## 4. Nhận kết quả và kiểm tra lại

1. Mở **Gói nhập**, chọn gói rồi **Mở gói đã chọn**. Có thể **Tạo lại gói** từ kết quả lịch sử mà không truy cập MISA. Mặc định lấy cả XML hợp lệ từ các lượt trước trong danh sách đang chọn. Tích **Chỉ XML mới của lần này** nếu chỉ muốn tệp lần đầu được lưu ở lượt đó.
2. Trong thư mục kết quả có manifest.json, doi-chieu.csv, can-kiem-tra.csv và các ZIP phẳng theo từng phần. Dùng Excel nhập CSV với cột định danh kiểu văn bản để giữ số 0 đầu. CSV không phải mẫu Excel mua vào. Mỗi ZIP tối đa 200 XML, 32 MiB nén và tổng sau bung, từng XML tối đa 16 MiB.
3. **Kiểm tra gói** chọn cả thư mục kết quả. Có thể kéo thư mục này vào **Kiem-tra-goi.cmd**. Trình kiểm tra đối chiếu bảng kê, từng ZIP và từng XML. Lệnh MTL.Invoice.Collector.exe --verify "đường dẫn thư mục" trả mã 0 nếu khớp và 2 nếu không khớp. Bảng kê không có chữ ký, nên giữ bản gốc ở nơi được bảo vệ.
4. **Gói chưa đủ** chỉ chứa phần hợp lệ. Xem danh sách thiếu trước khi dùng. Không có XML hợp lệ thì chỉ có báo cáo. Không cộng gộp các loại tiền.
5. **Chờ kiểm thử với bộ nhập bán ra P8.** P6 kiểm tra MST bên mua. Không chép vào kho mua vào, không dùng Nhập lịch sử P6. Khi P8 sẵn sàng, kiểm tra giới hạn mới, chọn đúng doanh nghiệp và nhập từng ZIP bằng chức năng bán ra. So bản xem trước với CSV theo tiền tệ, xử lý ngoại lệ rồi mới xác nhận. Collector chỉ báo Chờ nhập và không tự xác định đã nhập.
6. Mục Cấu hình có nút **Đóng phiên Web**. Thoát ứng dụng cũng đóng phiên tạm.

Bản hiện tại đã thử trên trang mô phỏng. Cần thử danh sách một kỳ ngắn sau đăng nhập thật vì cách đặt tên và bố cục các tài khoản MISA có thể khác nhau.
