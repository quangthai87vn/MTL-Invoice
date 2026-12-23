# Sổ tay vận hành MTL Invoice Collector

**Collector C5 · 5.6.2 · Windows x64 · Viettel API r5.4.1**

Trước mỗi lượt, kiểm tra tên công ty và mã số thuế (MST) trên thanh trên cùng. Nếu công ty có nhiều chi nhánh, đối chiếu cả ba số sau dấu gạch ngang.

| Việc cần làm | Bắt đầu từ đâu | Kiểm tra trước khi kết thúc |
| --- | --- | --- |
| Nhận hóa đơn nhà cung cấp gửi | **Hóa đơn đầu vào → Quét email** | MST người mua, hộp thư, ngày nhận và số XML đủ điều kiện |
| Tìm thư của một người bán | **Hóa đơn đầu vào → Danh bạ** | Đúng cặp email gửi và MST người bán |
| Tải hóa đơn công ty đã phát hành | **Hóa đơn đầu ra → Tải hóa đơn** | MST người bán, ngày lập, phạm vi đã xác nhận và cặp XML/PDF |
| Xử lý chênh lệch | **Cần kiểm tra → Đầu vào** hoặc **Đầu ra** | Mở từng dòng để xem lý do và nguồn chứng từ |
| Lập bảng kê tháng | Mở đúng sổ, đặt bộ lọc rồi chọn **Xuất Excel** | Đúng kỳ, phạm vi, đồng tiền và số hóa đơn thực xuất |
| Xem một lượt trước đây | **Lịch sử thu thập → Xem kết quả** | Đúng công ty, nguồn, thời điểm và bộ lọc |

> **Một ví dụ để chọn đúng sổ.** Nhà cung cấp gửi cho bạn liên kết MISA qua email thì vào **Hóa đơn đầu vào**. Khi công ty bạn dùng MISA để phát hành và muốn lấy XML bán ra, vào **… → Web và tệp**. Collector chỉ thu thập và đối chiếu, không lập, ký, phát hành hay hủy hóa đơn trên cổng.

## Cài đặt và nâng cấp

Nếu đã có dữ liệu, chờ các lượt quét và tải kết thúc. Đóng bản cũ và sao lưu các kho cùng thư mục cấu hình trước khi nâng cấp. Chỉ mở một phiên Collector trên cùng kho.

| Gói nhận được | Cách mở |
| --- | --- |
| **MTL.Invoice.Collector-5.6.2-win-x64-Setup.exe** | Chạy bộ cài bằng tài khoản Windows sẽ làm việc. Giữ thư mục chương trình mặc định. Bộ cài tự tạo lối tắt **MTL Invoice Collector** trên Desktop và trong menu Start. |
| **MTL.Invoice.Collector-win-x64.zip** | Giải nén toàn bộ vào thư mục mới. Chạy `MTL-Collector\MTL.Invoice.Collector.exe`. Giữ nguyên DLL, thư mục `.playwright` và các tệp đi kèm. |

Chọn một trong hai gói. Cả hai đã có .NET. Có thể đối chiếu mã SHA-256 trong PowerShell bằng `Get-FileHash .\MTL.Invoice.Collector-win-x64.zip -Algorithm SHA256`. Thay tên tệp nếu kiểm tra bộ cài và so toàn bộ mã với tệp `.sha256` tương ứng.

Kiểm tra tiêu đề **5.6.2**. Mở **Hướng dẫn → Mở hướng dẫn vận hành** để xem sổ tay ngoại tuyến. Dùng **Ctrl + F** để tìm tên nút. IMAP, API và thao tác mở cổng tra cứu cần Internet. Đọc thư đã đồng bộ trong Thunderbird và mở XML trên máy có thể thực hiện ngoại tuyến.

### Tự động cập nhật từ GitHub

Từ 5.6.1, **bản cài Setup** bật tự động cập nhật theo tài khoản Windows. Người dùng 5.6.0 hoặc cũ hơn cần cài Setup mới một lần. Nếu dùng bản ZIP, bấm **… → Cập nhật phần mềm** để kiểm tra thủ công và mở trang phát hành.

- Mỗi lần mở và sau mỗi 6 giờ đang chạy, Collector kiểm tra các bản ổn định của dự án trên GitHub. Việc kiểm tra không gửi hồ sơ công ty, thư, hóa đơn hay mật khẩu.
- Khi có phiên bản cao hơn, Collector tải bộ cài trong nền, kiểm tra chữ ký của nhà phát hành và đối chiếu SHA-256. Bạn có thể tiếp tục làm việc. Nếu mạng lỗi, tệp bị thay đổi hoặc chưa có chữ ký hợp lệ, chương trình giữ phiên bản cũ.
- Khi thấy nút **Cập nhật** ở thanh trên cùng, hãy lưu công việc và đợi lượt quét hoặc tải kết thúc. Đóng các cửa sổ Collector để cài hoặc chọn **Đóng và cài**. Sau khi nâng cấp lên 5.6.2, mở lại bằng lối tắt **MTL Invoice Collector** trên Desktop hoặc trong menu Start. Không cần khởi động lại Windows.
- Trong **… → Cập nhật phần mềm**, bạn có thể tắt tự động, kiểm tra ngay hoặc thử lại lần cài trước. Tắt tự động ngăn cài khi thoát. Nếu tự động đang tắt, sau khi tải thủ công hãy chủ động chọn **Đóng và cài**.
- Nếu vẫn thấy phiên bản cũ, kiểm tra mạng, dung lượng, quyền ghi và các cửa sổ Collector khác. Có thể cài lại bằng Setup từ [GitHub Releases](https://github.com/quangthai87vn/MTL-Invoice/releases). Tệp `.sig` là chữ ký dành cho Collector, không cần tự chạy.

### Khi đã có hồ sơ Collector C5

1. Vào **Công ty & kết nối**. Mở hồ sơ hiện có, kiểm tra MST và thư mục lưu. Nếu thiếu lịch sử, kiểm tra vị trí kho trước khi tạo hồ sơ hoặc tải lại.
2. Để dùng thêm đầu vào, mở tab **Email** của chính hồ sơ đó. Giữ nguyên cấu hình Viettel đang dùng. Bấm **Áp dụng kết nối** rồi **Lưu công ty**.
3. Quét lại khoảng ngày cần bổ sung danh bạ. Không dùng bản cũ để ghi tiếp lên chỉ mục đã nâng cấp, vì bản cũ có thể làm mất thông tin người gửi và quyền truy cập cổng mới.

## Công ty và thư mục lưu

1. Vào **Công ty & kết nối → Thêm công ty**. Nhập tên, MST đúng chi nhánh và giữ số 0 ở đầu. Mỗi MST dùng một hồ sơ. Khi sửa tên hoặc kết nối, chọn **Cấu hình** trên hồ sơ có sẵn.
2. Chọn **Thư mục lưu** là thư mục cha có sẵn trên ổ cục bộ cho phép ghi, ví dụ `D:\HoaDon`. Đặt bên ngoài thư mục chương trình, hồ sơ thư, OneDrive và các kho con. Có thể dùng cùng thư mục cha cho nhiều công ty.
3. Chỉ nhận hóa đơn mua vào thì thiết lập tab **Email**. Chỉ tải hóa đơn bán ra thì dùng **Viettel S-Invoice**. Có thể cấu hình cả hai. Chọn **Lưu công ty**.
4. Bấm tên công ty trên thanh trên cùng để chuyển đơn vị. Xem lại MST sau khi chuyển, nhất là khi các công ty dùng chung một địa chỉ nhận thư.

| Dữ liệu | Vị trí tính từ thư mục cha |
| --- | --- |
| Hóa đơn mua vào | `Mua-vao-<MST>` chứa XML, `incoming-v1.json`, nguồn nhận, danh bạ, quyền cổng mới và lịch sử quét |
| Bảng kê mua vào | `Mua-vao-<MST>\Excel` và các bản cũ trong `Excel\Sao lưu Excel` |
| Hóa đơn bán ra qua API | `Viettel-<MST>\MTL-Collector-Store` chứa chỉ mục, tệp gốc, lịch sử và thông tin đối chiếu |
| Bản sao để bàn giao | `Viettel-<MST>\Ban-xuat` chứa các tệp XML/PDF theo quy tắc đặt tên đã chọn |

Đổi thư mục cha sẽ đổi vị trí mở của cả hai sổ. Dữ liệu cũ vẫn nằm ở nơi cũ. Kho **Web và tệp** có đường dẫn riêng. Đừng di chuyển hoặc sửa trực tiếp XML, tệp chỉ mục hay tệp khóa trong kho.

## Kết nối hộp thư

Vào **Hóa đơn đầu vào → Cấu hình email → Thêm hộp thư**. Chọn một cách đọc cho từng nguồn. Nếu thư nằm trong một thư mục riêng trên máy chủ, dùng IMAP và chọn đúng thư mục đó.

### IMAP trực tiếp

1. Nhập email nhận hóa đơn. Với **Máy chủ riêng**, nhập tên máy chủ và tên đăng nhập được cấp. Collector dùng TLS trực tiếp ở cổng 993 và yêu cầu STARTTLS ở cổng 143. Dùng mật khẩu ứng dụng nếu hệ thống thư yêu cầu.
2. Với Google hoặc Microsoft, chọn dịch vụ, nhập Client ID ứng dụng desktop do quản trị viên cấp rồi chọn **Đăng nhập**. Xác nhận đúng tài khoản trong trình duyệt. Quay lại Collector và kiểm tra kết nối.
3. Chọn **Ghi nhớ trên tài khoản Windows này** nếu muốn dùng lại trên máy cá nhân. Collector dùng DPAPI của tài khoản Windows để bảo vệ thông tin ghi nhớ. Khi không ghi nhớ, phiên sau cần đăng nhập lại.
4. Bấm **Kiểm tra kết nối**. Chọn INBOX hoặc một thư mục được liệt kê rồi kiểm tra lại. Đặt ngày nhận thư bắt đầu. Mỗi kết nối đọc một thư mục, gồm thư đã đọc và chưa đọc, bỏ qua thư có cờ xóa. Collector mở hộp thư ở chế độ chỉ đọc.
5. Chọn **Quét thử 20 thư** để xem trước tối đa 20 thư gần nhất trong kỳ. Bước này không mở liên kết hay ghi XML vào kho. Muốn lưu, chọn **Áp dụng kết nối → Lưu công ty**, sau đó **Quét email**.

**Dành cho quản trị viên.** Collector dùng `imap.gmail.com` với phạm vi `https://mail.google.com/` cho Google và `outlook.office365.com` với quyền `IMAP.AccessAsUser.All` cho Microsoft. Ứng dụng desktop Microsoft dùng địa chỉ trả về `http://localhost`. Nếu cấu hình Google yêu cầu client secret, cung cấp qua biến môi trường tiến trình `MTL_GOOGLE_DESKTOP_SECRET` trước khi mở ứng dụng. Không nhập secret vào ô Client ID. Gói cài đặt không kèm thông tin đăng ký OAuth.

### Thunderbird trên máy

1. Đồng bộ đầy đủ nội dung INBOX dạng mbox của tài khoản IMAP hoặc POP3 trong Thunderbird. Thư mới chỉ có tiêu đề có thể thiếu tệp đính kèm.
2. Chọn **Thunderbird trên máy → Tìm lại**, đánh dấu INBOX cần đọc. Nếu một địa chỉ có nhiều hồ sơ, xem tên hồ sơ và đường dẫn trước khi chọn.
3. Đặt ngày nhận thư sớm nhất. Bấm **Áp dụng kết nối → Lưu công ty** rồi **Quét email**. Collector đọc bản trên máy, không yêu cầu mật khẩu Thunderbird.

### Lịch quét và hộp thư dùng chung

- **Tự quét mỗi 5 phút** mặc định tắt trên hồ sơ mới. Khi bật, giữ ứng dụng mở. Lượt theo lịch xử lý các nguồn bật lịch của từng công ty, lần lượt, sau khi lượt trước kết thúc. **Quét email** chỉ xử lý công ty đang chọn.
- **Tải XML và PDF qua liên kết** mặc định bật cho công ty mới. Hồ sơ cũ giữ lựa chọn đã lưu. Tắt riêng ở hộp thư nếu chỉ muốn nhận tệp đính kèm. Cổng mới còn cần cấp quyền trong danh bạ.
- Nếu nhiều công ty dùng chung một hộp thư, thêm và xác nhận nguồn ở từng hồ sơ. Collector kiểm tra MST người mua riêng cho từng công ty.
- Nếu cùng hộp thư được đọc cả qua IMAP và Thunderbird, dùng **Gộp báo cáo với hộp thư đã xác nhận** cho nguồn thứ hai sau khi xác minh. Việc gộp ảnh hưởng báo cáo riêng theo hộp thư. Cùng một XML chỉ được tính một lần trong báo cáo tổng công ty.
- **Tạm dừng**, **Bật lại**, **Quên đăng nhập** và **Gỡ** có hiệu lực sau khi lưu công ty. XML và lịch sử đã lưu được giữ lại.

## Quét và kiểm tra đầu vào

1. Chọn **Hóa đơn đầu vào → Quét email**. Khi có nhiều kết nối, chọn một nguồn hoặc tất cả kết nối đang bật.
2. Mở **Kết quả quét**. Xem từng nguồn, số thư đã đọc, XML mới và lỗi. Một nguồn lỗi vẫn có thể đi kèm kết quả thành công từ nguồn khác.
3. Chọn **Tất cả hóa đơn**, **Đủ tệp**, **Thiếu tệp**, **Cần kiểm tra** hoặc **Chờ tải**. Lọc theo hộp thư, cách đọc, ngày, số hóa đơn, nhà cung cấp hoặc hàng hóa. Mở dòng bằng chuột hoặc Enter để xem **Nguồn nhận**, ngày thư, người gửi, cổng tra cứu và lý do. Nhấn Esc để đóng.
4. Muốn xem một lần chạy, vào **Lịch sử thu thập → Xem kết quả**. Bấm **Toàn kho** để trở lại sổ. Lịch sử giữ kết quả của lần chạy, việc mở lại XML sẽ kiểm tra tệp hiện có.

### Đọc hai sổ và tải bù

Trước khi bấm **Tải bù**, kiểm tra công ty, MST và chiều hóa đơn ở đầu màn hình. Sổ đầu vào lấy dữ liệu từ kho mua vào hoặc lượt quét đang xem. Sổ đầu ra lấy dữ liệu từ lượt thu thập đã chọn. Bấm **Đối soát Viettel** để xem bảng mở rộng, trạng thái phát hành, CQT và 04SS. Bấm **Sổ gọn** để trở về.

- **Tất cả hóa đơn** chỉ tính dòng đã nhận diện. Thư chưa có hóa đơn nằm ở **Cần kiểm tra** hoặc **Chờ tải**. Một hóa đơn đủ hai tệp vẫn có thể cần đối chiếu nghiệp vụ.
- Số trên các tab áp dụng bộ lọc hiện tại. Bốn chỉ số tính theo tab đang mở, trên mọi trang. Chọn dòng chỉ thay đổi phạm vi thao tác. Tiền mua vào theo điều kiện Excel. Tổng đầu ra theo danh sách có thể gồm cả chứng từ bị thay thế. Đủ tệp trên các dòng hiện có chưa xác nhận đã lấy đủ kỳ.
- Bấm **XML** hay **PDF** có màu để mở bản gốc trên máy. Nút viền đứt cho biết tệp chưa sẵn sàng. Xem lý do khi trỏ chuột hoặc mở chi tiết. **Trước**, **Sau** chuyển qua các trang. **Esc** đóng chi tiết. Tên, vị trí trong ZIP và thứ tự đính kèm không đủ để ghép PDF. Kiểm tra tệp không thay thế việc kiểm tra chữ ký số.

1. Với kho cũ, bấm **Tải bù** rồi **Kiểm kê tệp đính kèm · Không dùng mạng** để tìm bản PDF trong đúng thư Thunderbird. Bỏ lọc để kiểm kê toàn kho. Kiểm kê ngoại tuyến bỏ qua IMAP và cổng từ xa. Không cần đặt lại ngày quét.
2. Chọn **Thiếu tệp**, lọc hoặc đánh dấu các dòng cần xử lý. Nếu không chọn, Collector dùng mọi trang đang lọc. **Tải bù (n)** đếm tệp còn có nguồn để thử. Đối chiếu số XML, PDF, số chưa có nguồn và số cần kiểm tra trong bản xem trước.
3. Bấm **Tiếp tục** để đọc lại đúng nguồn. Kiểm tra kết nối IMAP hoặc đồng bộ INBOX Thunderbird trước. Đối với đầu ra Viettel, giữ đúng hồ sơ và lượt tải. Bấm **Hủy** để dừng. Khi tiếp tục, mở lại **Tải bù** để tính lại phần còn thiếu. Tệp đã lưu và còn khớp được sử dụng lại.
4. Đối chiếu kết quả với bộ lọc cũ. Nếu thiếu quyền cổng, mở **Danh bạ → Cổng tra cứu**, xác minh người gửi và địa chỉ trước khi quyết định. Với CAPTCHA, phiên hết hạn, liên kết hỏng hoặc PDF không nhận diện được, kiểm tra thư gốc và đề nghị bên bán gửi lại cặp gốc nếu cần.

| Trạng thái | Cách xử lý |
| --- | --- |
| Chưa kiểm tra PDF | Kiểm kê nguồn cũ. Trạng thái này chưa cho biết nhà cung cấp có gửi PDF hay không. |
| Chỉ có XML | Thư đã kiểm tra chỉ có XML. Chờ nguồn mới hoặc yêu cầu người bán gửi bổ sung. |
| Thiếu XML hoặc Thiếu PDF | Kiểm tra nguồn và quyền, xem trước rồi tải bù. Với Web hay tệp, dùng lại nguồn gốc. Có thể chọn cặp XML và PDF trong cùng lượt nhập. |
| Cần kiểm tra hoặc Lỗi PDF | Mở chi tiết, so MST, mẫu, ký hiệu, số và bản XML. Giữ tệp lỗi để đối chiếu. PDF không xác định được duy nhất không được tính đủ cặp. |

Khi nâng cấp từ 5.5, thoát Collector và sao lưu cả thư mục dữ liệu từng công ty cùng cấu hình Windows như phần **Sao lưu và chuyển máy**. Chỉ mục đầu vào cũ có bản dự phòng `incoming-v1.json.before-pdf` ở lần ghi đầu. Muốn quay lại, đóng ứng dụng, giữ riêng bản mới rồi phục hồi đồng bộ bản sao kho và cấu hình trước khi mở lại phiên bản cũ. Một mình chỉ mục dự phòng không khôi phục được các tệp.

### Chọn đúng ngày

Ngày bắt đầu quét áp dụng cho **ngày nhận thư** theo giờ Việt Nam. IMAP ưu tiên thời điểm máy chủ nhận thư, sau đó đến trường Received. Thunderbird ưu tiên Received, sau đó đến Date. Trên sổ, hóa đơn có XML dùng **ngày lập**. Dòng chưa có XML dùng ngày thư.

Ví dụ, hóa đơn lập 31/03 nhưng thư đến 02/04. Để tìm chứng từ, quét hộp thư với ngày bắt đầu không muộn hơn 02/04 rồi lọc tháng 3 trong sổ. Nếu chỉ lọc tháng 4, hóa đơn có thể đã lưu nhưng không hiện ra.

### Đọc số liệu sau khi quét

| Chỉ tiêu | Cách hiểu |
| --- | --- |
| Thư đã quét | Số thư đã xử lý trong lượt. IMAP thường chỉ lấy nội dung thư mới, thư cần thử lại hoặc cần bổ sung thông tin. Thunderbird có thể đọc lại cùng thư trong kỳ. |
| XML mới và trùng | Một thư có thể chứa nhiều XML. Cùng nội dung đến nhiều lần được ghi nhận thêm nguồn, vẫn chỉ có một bản XML trong kho. |
| Hóa đơn | Số chứng từ đã nhận diện trong tab và bộ lọc, tính mọi trang. XML còn vấn đề vẫn có thể đang được giữ trong kho. |
| Cần kiểm tra | Thư nghi có hóa đơn, lỗi nguồn hoặc XML cần đối chiếu. Mở từng dòng để biết bước xử lý. |
| Chờ tải | Liên kết đã nhận diện ở hộp thư đang tắt tải XML. Cùng một liên kết được gom lại. |
| Tổng theo bộ lọc | Chỉ cộng các hóa đơn đủ điều kiện bằng VND trong phạm vi đang lọc. |

**Ví dụ đối chiếu.** Hai thư gửi lại cùng một XML, một thư khác có ZIP chứa hai XML mới. Nếu cả ba hóa đơn đều đủ điều kiện thì Excel có ba dòng hóa đơn dù đã nhận bốn lượt XML. Nếu một XML thiếu đơn vị tiền tệ, chỉ hai dòng được cộng vào báo cáo. Kiểm tra XML còn lại trong **Cần kiểm tra**.

### Cách lọc thư đầu vào

Collector ưu tiên XML đính kèm và XML trong ZIP, kể cả thư có tiêu đề chung. Khi thiếu tệp, chương trình xét tiêu đề, tên tệp, thông tin trong thư, số hóa đơn, ký hiệu, mã tra cứu và lịch sử gửi. PDF đơn lẻ hoặc từ khóa chung có thể bị bỏ qua. Báo giá và quảng cáo thường bị loại. Nội dung PDF không được dùng để tự ghi tiền vào sổ.

MST người mua trong XML phải trùng hồ sơ, kể cả phần đuôi chi nhánh. XML khác MST bị bỏ qua khi ghi vào công ty đang quét. Thiếu hoặc có nhiều trường định danh thì cần kiểm tra lại.

## Danh bạ nhà cung cấp và cổng mới

### Tìm đúng nhà cung cấp

1. Chọn **Hóa đơn đầu vào → Danh bạ → Email nhà cung cấp**. Số địa chỉ, số nhà cung cấp và số dòng có thể khác nhau.
2. Tìm theo tên, MST hoặc email. Mỗi dòng ghép một địa chỉ gửi với một MST người bán từ XML đã đối chiếu MST người mua. Cột **Số XML** đếm các bản XML khác nhau, gồm cả bản cần đối chiếu tiền. **Nhận gần nhất** là ngày nhận thư.
3. Chọn dòng rồi **Xem hóa đơn**. Khi nhiều nhà cung cấp dùng chung địa chỉ gửi, chọn đúng MST. Để xem lại toàn bộ, bấm **Bộ lọc → Xóa bộ lọc** và chọn **Tất cả**.

Danh bạ tự cập nhật sau mỗi lần quét thủ công hoặc theo lịch, riêng cho từng công ty. Người bán mới có thể gửi XML hoặc ZIP ngay. Một doanh nghiệp đổi địa chỉ gửi sẽ có thêm dòng khi nhận được XML phù hợp. Email quen chỉ hỗ trợ lọc thư. Địa chỉ trong trường Từ không chứng minh danh tính, chữ ký hoặc tình trạng hóa đơn.

Sau nâng cấp, quét lại khoảng ngày có thư gốc để bổ sung người gửi. IMAP đọc lại các thư đã ghi nhận XML hoặc cảnh báo còn thiếu địa chỉ trong kỳ nếu thư vẫn có trên máy chủ. XML nhập từ kho cũ có thể thiếu thông tin email.

### Duyệt cổng tra cứu

- Liên kết nhận diện sẵn từ MISA, Bkav, Mắt Bão, VNPT, EasyInvoice và eHoaDonDienTu theo lựa chọn **Tải XML và PDF qua liên kết** của hộp thư.
- Tên miền mới có dấu hiệu tra cứu được ghi nhận để xem xét. Nếu XML đã đính kèm, có thể thấy tên miền trong danh bạ với **Chờ xử lý** bằng 0. Trường hợp này chưa cần cấp quyền để lấy tệp đó.

1. Mở **Danh bạ → Cổng tra cứu**. Kiểm tra tên miền đầy đủ và email gửi với bên bán qua kênh liên hệ đã biết. Nếu chưa chắc chắn, giữ trạng thái **Chưa cho phép**.
2. Chọn đúng dòng, bấm **Cho phép** và kiểm tra lại MST, email, tên miền trong hộp xác nhận. Quyền chỉ áp dụng cho cặp này ở công ty hiện tại. Địa chỉ khác hoặc tên miền con khác cần xét riêng.
3. Bật **Tải XML và PDF qua liên kết** trên đúng kết nối và lưu công ty nếu cần. Chọn **Quét lại** trong danh bạ để xử lý các nguồn đang bật, hoặc **Quét email** để chọn nguồn. Kiểm tra số dòng còn chờ và mở XML nhận được.
4. Chọn **Rút quyền** khi không còn sử dụng cổng đó. Các XML đã lưu vẫn được giữ.

Cổng mới cần HTTPS. Collector có thể nhận XML, ZIP hoặc trang có một liên kết XML rõ ràng trên cùng tên miền. Nếu cổng yêu cầu đăng nhập, CAPTCHA, JavaScript, chuyển hướng, đổi tên miền hoặc chỉ có IPv6, hãy kiểm tra thư gốc và đề nghị người bán gửi XML. Chỉ mục lưu tên miền và mã băm liên kết, không lưu toàn bộ URL tra cứu.

## Xử lý ngoại lệ đầu vào

| Dấu hiệu | Cách xử lý |
| --- | --- |
| Quét xong, không thấy hóa đơn | Kiểm tra công ty, hộp thư, ngày nhận, ngày lập, tab và bộ lọc. Xem **Toàn kho** và số khác MST. Với Thunderbird, đồng bộ cả nội dung rồi **Tìm lại**. |
| IMAP không có thư mới | Mở toàn kho trước. Lùi ngày nhận nếu cần lấy thư cũ, kiểm tra đúng thư mục và quyền đọc. Đổi thư mục sẽ có mốc quét riêng. |
| Lỗi kết nối hoặc xác thực | Chọn **Thử lại nguồn này** nếu lỗi mạng. Nếu phiên hết hạn, mở **Cấu hình email → Sửa**, kiểm tra máy chủ, quyền, chứng chỉ rồi đăng nhập lại và lưu. |
| Chỉ có PDF, XML lỗi hoặc thiếu MST | Xem nguồn nhận, so thư gốc, yêu cầu người bán cung cấp XML phù hợp. Thư IMAP trên 48 MiB hoặc thiếu thông tin kích thước cần xem riêng. |
| Chờ tải hoặc không tải được | Kiểm tra tùy chọn của hộp thư, quyền cổng mới, hạn liên kết và kết nối. Với cổng dùng trình duyệt, kiểm tra Microsoft Edge. |
| Cùng khóa khác nội dung | Xem cả hai bản trong `Doi-chieu`. Hai XML cùng MST, mẫu, ký hiệu và số nhưng khác nội dung đều được giữ lại và loại khỏi Excel. |
| Thay thế, điều chỉnh, ngoại tệ, thiếu đơn vị tiền hoặc chênh số tiền | So chứng từ liên quan với XML gốc và xử lý riêng. Collector không tự quy đổi, gán VND hay cộng cả hai phiên bản. |
| Tệp mất hoặc SHA-256 thay đổi | Chọn **… → Kiểm tra kho mua vào**. Sao lưu hiện trạng. Quét lại nguồn nếu còn tệp gốc hoặc khôi phục bản sao tin cậy khi đã đóng ứng dụng. |

## Xuất Excel đầu vào

Trên **Hóa đơn đầu vào**, chọn **Xuất Excel** và xác định phạm vi trước khi gửi báo cáo.

| Phạm vi | Khi nào dùng |
| --- | --- |
| **Theo bộ lọc** | Xuất một kỳ, một nhà cung cấp hoặc kết quả đang xem. Lấy mọi trang, chỉ gồm các XML đủ điều kiện trong danh sách. Mỗi lần tạo tệp riêng. |
| **Tổng hợp toàn kho** | Tổng hợp các hóa đơn đủ điều kiện của công ty, kể cả ngoài kỳ đang lọc. Kết quả là `Excel\Hóa đơn.xlsx`. |
| **Tên hộp thư** | Báo cáo riêng cho nguồn nhận. Cùng XML có thể hiện trong nhiều báo cáo riêng. Dùng báo cáo toàn kho để tránh cộng trùng giữa các hộp thư. |

Đối chiếu số hóa đơn và tổng thanh toán ở trang tính **Hóa đơn**. Trang **Hàng hóa** có nhiều dòng cho một hóa đơn. Đừng cộng lặp tổng hóa đơn khi phân tích theo hàng. Nếu Excel đang mở, đóng tệp rồi xuất lại. Nếu đã sửa báo cáo cũ, đổi tên bản sửa để giữ riêng. Khi thay báo cáo tổng hoặc theo hộp thư, bản trước được chuyển vào **Sao lưu Excel**.

## Tải hóa đơn đầu ra qua Viettel

### Kiểm tra tài khoản

Mở **Công ty & kết nối → Cấu hình → Viettel S-Invoice**. Nhập tên đăng nhập và mật khẩu S-Invoice của đơn vị. Khi sửa cùng tên đăng nhập, có thể để trống mật khẩu đã ghi nhớ. Muốn xóa, chọn **Quên mật khẩu → Lưu công ty**. Nhãn **Đã cấu hình** chỉ cho biết đã có hồ sơ.

| Thao tác | Dữ liệu nhận được |
| --- | --- |
| **Kiểm tra kết nối** với một ngày đã biết có hóa đơn | Xác thực và truy vấn trang đầu |
| **Tải thử 20 HĐ** hoặc **Thử mọi trang ngoài kho** | Tệp thử riêng ở `%LOCALAPPDATA%\MTL Invoice Collector\ApiTests\Viettel`. Dữ liệu thử bằng tài khoản thật cũng cần được bảo vệ. |
| **Hóa đơn đầu ra → Tải hóa đơn** | Đọc các trang trong phạm vi đã chọn, ghi lịch sử chính thức của công ty và tạo bản xuất |

### Chạy một kỳ

1. Bấm tên công ty ở thanh trên nếu cần chuyển đơn vị. Vào **Hóa đơn đầu ra → Tải hóa đơn**. Màn hình này dùng Viettel API. Nếu nút chính ghi **Cấu hình API**, chọn hoặc hoàn thiện hồ sơ trước.
2. Chọn mốc nhanh hoặc nhập **Từ ngày lập** và **Đến ngày lập**, tính cả hai ngày. **Năm nay** lấy từ đầu năm đến hôm nay theo giờ Việt Nam. Để lấy năm đã kết thúc, nhập ngày 01/01 và 31/12 của năm đó.
3. Trong **Tùy chọn nâng cao**, giữ **Tất cả loại** và **Tất cả nhóm** để tra rộng. Chỉ chọn một nhóm nếu cần giới hạn báo cáo. Để trống **Kiểm tra lại phiên bản cả kỳ** khi muốn dùng lại tệp phù hợp. Bật khi cần kiểm tra lại các bản đã lưu.
4. Chọn **Theo hóa đơn** để đặt tên theo ngày lập, ký hiệu và số, hoặc **Giữ tên gốc** để ưu tiên tên nhà cung cấp. Kiểm tra đường dẫn **Thư mục bản xuất**. Bấm **Tải hóa đơn** một lần.
5. Theo dõi tháng, trang và số cặp XML/PDF. Collector đọc từ tháng mới đến tháng cũ. Mỗi trang API có tối đa 20 dòng. Số dòng ở chân bảng chỉ thay đổi cách xem. Khi kết thúc, chọn **Xem hóa đơn**.

Muốn xem lại, mở **Lịch sử thu thập → Xem kết quả** ở đúng công ty và kỳ. Danh sách thuộc từng lượt. Các lượt trùng thời gian có thể dùng chung tệp, vì vậy không cộng số hóa đơn của nhiều lượt để lấy tổng năm.

## Đối soát kết quả đầu ra

Kiểm tra theo thứ tự **phạm vi kỳ → tệp của từng dòng → trạng thái nghiệp vụ → số được xuất**. Mỗi bước trả lời một câu hỏi khác nhau.

| Dòng hiển thị | Cách xử lý |
| --- | --- |
| Hoàn tất | Kiểm tra kỳ và bộ lọc đã chọn, rồi xem các dòng liên quan nghiệp vụ trước khi xuất. |
| Chưa xác nhận được danh sách | Chưa biết số hóa đơn. Xem thời gian, kỳ và mã lỗi. Đừng kết luận kỳ trống. |
| Chưa đủ kỳ | Các số đếm chỉ bao gồm phần đã nhận. Ghi lại khoảng chưa xác nhận. Mở **Cần kiểm tra → Tra lại cả kỳ** để lập lượt mới theo bộ lọc gốc. |
| Đã đối soát hóa đơn có số | Các khóa có số đã khớp với nguồn đối soát và tệp. Mở chi tiết đối soát theo tháng để xem khoảng bị từ chối và dòng thiếu số. Gói nhập vẫn có thể chưa đủ. |
| Đủ XML và PDF | Có đủ hai tệp theo kiểm tra của Collector. Cần kiểm tra riêng nội dung PDF và chữ ký số. |
| Cần kiểm tra | Mở dòng để đọc lý do. Thiếu tệp thì tải bù. Sai MST, sai số tiền, lệch mã hoặc xung đột phiên bản thì đối chiếu bản gốc. |

**Ví dụ minh họa.** Có 58 dòng nguồn, trong đó 2 dòng chỉ có ký hiệu kèm số âm. Nếu 56 khóa hợp lệ đều đủ XML và PDF, ứng dụng có thể báo **56/56 đủ cặp**. Hai dòng thiếu số vẫn cần xem trong chi tiết. Không tự gán số và không cộng số dòng báo cáo đối soát vào 58 dòng nguồn.

### Tra cứu và đọc trạng thái

- Mở **Hóa đơn đầu ra**. Gõ số hóa đơn, khách hàng hoặc MST. Dùng **Tìm nâng cao** để chọn ngày lập hoặc ngày phát hành, mẫu, ký hiệu, trạng thái hóa đơn, gửi CQT hoặc báo cáo 04SS. Bấm **Tìm kiếm**. Nếu không thấy dòng, chọn **Đặt lại** và kiểm tra lượt trong lịch sử.
- **Ngày lập** nằm trong XML. **Ngày phát hành** có thể khác ngày lập, nhất là cuối tháng. Khi so với Viettel, chọn cùng cơ sở ngày, đúng đơn vị, loại và nhóm. Bộ lọc chỉ tìm trong lượt đang mở.
- Chọn **Cột hiển thị → Hiện đủ 16 cột** rồi cuộn ngang nếu cần. Bấm tiêu đề để sắp xếp. Mở chi tiết bằng nút thông tin hoặc phím Enter. Biểu tượng XML và PDF mở tệp đã lưu.
- **Đã phát hành**, **Hóa đơn thay thế** và **Bị thay thế** mô tả quan hệ nghiệp vụ. Chọn **Bộ lọc → Thay thế / bị thay** để xem hai phía khi có tham chiếu khớp. Nếu thiếu bản liên quan, tìm thêm kỳ chứa bản gốc hoặc kiểm tra trên Viettel.
- **Tổng theo danh sách** cộng các dòng khớp bộ lọc trên mọi trang và có thể gồm cả hai phía của cặp thay thế. Không dùng trực tiếp làm doanh thu. Dấu **—** cho biết thiếu dữ liệu hoặc chưa thể cộng, chẳng hạn khi có nhiều loại tiền.
- **Có mã** trong XML chỉ cho biết tìm thấy MCCQT. Quan sát riêng **Gửi CQT**, **Kê khai thuế**, **Chuyển đổi** và thời điểm cập nhật. Dấu **—** không có nghĩa là bị từ chối hoặc chưa gửi.

### Bổ sung trạng thái từ S-Invoice

Chọn **Đồng bộ Web** hoặc **… → Đồng bộ trạng thái Viettel** nếu có. Tự đăng nhập trong trình duyệt riêng của Collector. Mở **Hóa đơn đã phát hành**, chọn đúng nhà cung cấp, **Ngày phát hành**, tất cả trạng thái gửi và xóa bộ lọc phụ. Trở lại Collector, bấm đồng bộ lần nữa. Giữ nguyên tab cho đến khi hoàn tất.

Collector đối chiếu thông tin nhận diện trước khi ghi trạng thái vào lịch sử cục bộ. Kiểm tra số dòng khớp và nhãn **Dữ liệu cũ**. Đồng bộ không thêm hóa đơn vào lượt. Muốn dùng MISA, thu từ Web hoặc nhập XML/ZIP riêng, mở **… → Web và tệp** ở góc trên bên phải. Chọn lại công ty API để trở về kho Viettel.

### Thu thập từ Web hoặc tệp

Trong **… → Web và tệp**, chọn đúng nhà cung cấp và kiểm tra MST trên cổng. Với MISA, mở phân hệ **Phát hành hóa đơn** của đơn vị. Với Viettel, chọn **Hóa đơn đã phát hành** và cùng cơ sở ngày cần đối chiếu. Có thể dùng **Chỉ lập danh sách** để kiểm tra phạm vi trước khi bỏ chọn và **Thu thập XML**. Khi nhập XML/ZIP đã có, chọn đúng lượt danh sách để đối chiếu. Nếu thiếu danh sách nguồn, số tệp đã đọc chưa đủ để kết luận đủ kỳ.

## Bàn giao Excel, XML và PDF đầu ra

| Nhu cầu | Thao tác | Điều cần kiểm tra |
| --- | --- | --- |
| Gửi bản đọc của hóa đơn | **Mở thư mục** | Lấy cặp XML và PDF trong `Ban-xuat` theo năm, tháng. Nếu bản sao bị mất, chọn **… → Tạo lại bản xuất**. |
| Lập bảng kê | **Xuất Excel** | Mặc định lấy các dòng đã lọc trên mọi trang. Muốn xuất riêng, đánh dấu dòng và chọn **Chỉ hóa đơn đã chọn** trong hộp xuất. |
| Xem lý do chênh lệch | **… → Xuất CSV** | Chọn báo cáo theo bộ lọc hoặc đối chiếu toàn kỳ. Kiểm tra dữ liệu nhạy cảm trước khi chia sẻ. |
| Bàn giao gói XML | **Gói XML bán ra → Mở gói XML** | Kiểm tra kỳ, số XML đủ điều kiện và trạng thái gói. Giữ ZIP cùng `manifest.json`. Dùng **… → Kiểm tra thư mục ZIP** để đối chiếu. |

Trong hộp Excel, chọn từng loại tiền, xem số hóa đơn đủ điều kiện, tổng trước thuế, thuế, tổng thanh toán và lý do loại. Bấm **Lưu Excel…**. Tệp có hai trang tính **Hóa đơn** và **Hàng hóa**. Một hóa đơn có thể có nhiều dòng hàng.

> **Trước khi bàn giao** — Đối chiếu hóa đơn thay thế, bị thay thế và điều chỉnh. Một cặp tệp đủ vẫn có thể bị giữ lại khi xuất Excel. Gói XML có tiêu chí riêng, có thể chứa bản gốc trong khi bản thay thế chờ xem xét. Kiểm tra từng khóa khi nhập. Trạng thái **Đã vào gói** chưa xác nhận đã nhập vào phần mềm khác.

### Xử lý lỗi và tải bù

| Tình huống | Việc cần làm |
| --- | --- |
| Thiếu XML hoặc PDF | Mở chi tiết → **Tải phần thiếu** cho một dòng, hoặc vào **Cần kiểm tra** để xử lý cả lượt. Nếu thấy **Tra lại cả kỳ**, ưu tiên xác nhận danh sách trước. |
| HTTP 400 sau xác thực | Xem **Sao chép chẩn đoán** trước khi đóng. Kiểm tra kỳ, loại, nhóm. Thử một ngày lập có hóa đơn đã biết. Lỗi này chưa đủ căn cứ kết luận API giới hạn cả năm. |
| Một tháng bị từ chối | Nếu có **Tải các tháng còn lại**, xem kỹ MST, kỳ và tháng bỏ qua trước khi xác nhận. Kết quả vẫn thiếu kỳ. Tra lại kỳ gốc khi nguồn hoạt động trở lại. |
| HTTP 401, 403, OTP hoặc CAPTCHA | Kiểm tra đúng tài khoản và đơn vị, liên hệ Viettel về quyền API và điều kiện truy cập. Không gửi mật khẩu, OTP hoặc token cho người hỗ trợ. |
| HTTP 429 hoặc gián đoạn | Chờ theo thông báo của nhà cung cấp, kiểm tra mạng. Mở lượt cũ và chọn **… → Tiếp tục** nếu có, hoặc tra lại cùng kỳ và bộ lọc. |
| Không thấy lịch sử | Kiểm tra MST, nguồn API hay Web và thư mục cha. Đổi thư mục chỉ mở vị trí khác. Chọn lại đúng thư mục cũ trước khi tải lại. |
| Kho đang dùng hoặc sai MST | Đóng bản Collector khác đang mở kho. Kiểm tra tài khoản Windows, quyền ghi và thư mục của đúng MST. Giữ nguyên tệp khóa và các tệp đánh dấu kho. |

Khi cần hỗ trợ, chỉ gửi phiên bản, thời điểm, tên thao tác, kỳ, trang và mã lỗi cần thiết. Kiểm tra nội dung chẩn đoán và che thông tin doanh nghiệp trên ảnh chụp trước khi chia sẻ.

## Nhập dữ liệu MTL Invoice 1.5

1. Đóng ứng dụng 1.5 sau khi đồng bộ. Sao lưu toàn bộ thư mục XML, bao gồm tệp ẩn `.mtl-inbox-*.json`. Giữ bản gốc riêng để đối chiếu.
2. Chọn công ty đã khai báo đúng MST người mua. Từ sổ đầu vào, chọn **… → Nhập từ MTL Invoice 1.5**. Khi tạo hồ sơ mới, cũng có thể chọn **Nhập từ MTL Invoice 1.5 sau khi lưu công ty** ở tab **Thông tin chung**.
3. Chọn thư mục gốc đã sao lưu. Đọc số XML phù hợp, trùng, xung đột và bị loại. Gắn từng chỉ mục cũ với đúng hộp thư khi có căn cứ. Nếu chưa rõ, giữ **Không rõ hộp thư**.
4. Chọn **Xác nhận sao chép và tạo Excel**. Nếu bị gián đoạn, chọn lại cùng thư mục và kiểm tra trước khi xác nhận lại. Đối chiếu số hóa đơn theo từng MST và lý do loại, sau đó quét lại thư gốc nếu cần bổ sung danh bạ.

Kho 1.5 vẫn độc lập. Nếu quay lại phiên bản cũ, đóng bản hợp nhất, dùng kho gốc và bản sao cấu hình trước khi nâng cấp. Giữ riêng dữ liệu phát sinh mới để đối chiếu. Lần lưu cấu hình hợp nhất có thể sao lưu các tệp liên quan trong `Before-merge`. Hãy chủ động sao lưu toàn bộ dữ liệu trước khi đổi phiên bản.

## Sao lưu và chuyển máy

Chỉ cần phần mềm thì mang bộ cài hoặc gói ZIP sang máy mới. Muốn có cả lịch sử thì chuyển dữ liệu từng công ty theo các bước sau.

1. **Ghi số đối chiếu.** Lưu MST, thư mục cha, hộp thư và ngày bắt đầu. Ghi số XML đủ điều kiện, số cần kiểm tra, tổng tiền trong một kỳ mẫu và số cặp XML/PDF của một lượt bán ra.
2. **Đóng Collector.** Chờ quét và tải kết thúc. Sao lưu nguyên thư mục `Mua-vao-<MST>` kể cả `incoming-v1.json` và `Viettel-<MST>` kể cả `MTL-Collector-Store`, `collector.sqlite`, `Ban-xuat` và tệp ẩn nếu có. Nếu dùng **Web và tệp**, sao lưu cả kho riêng của nguồn đó. Chỉ chép bảng Excel hoặc `Ban-xuat` sẽ thiếu lịch sử.
3. **Bảo vệ cấu hình.** Sao lưu riêng `%LOCALAPPDATA%\MTL Invoice Collector` để có thể khôi phục trên máy cũ. Dữ liệu có thông tin doanh nghiệp. Không sao chép mật khẩu giữa các máy, không gửi chỉ mục hoặc thư gốc cho người hỗ trợ.
4. **Mở kho trên máy mới.** Chép bản sao vào thư mục cha trống trên ổ cục bộ, giữ nguyên tên và cấu trúc. Ví dụ, khi có `D:\HoaDon\Mua-vao-<MST>` và `D:\HoaDon\Viettel-<MST>`, chọn `D:\HoaDon` làm **Thư mục lưu** của hồ sơ đúng MST. Không trộn hai kho đã có dữ liệu.
5. **Kết nối lại.** Đăng nhập lại IMAP và Viettel khi cần, hoặc đồng bộ Thunderbird và gắn đúng INBOX. Đổi đường dẫn hoặc hồ sơ Thunderbird có thể tạo mã nguồn khác. Kiểm tra các quyền ở **Danh bạ → Cổng tra cứu** trước khi bật lịch.
6. **Nghiệm thu.** Mở hai sổ và **Lịch sử thu thập**. Chọn **… → Kiểm tra kho mua vào** ở đầu vào và **… → Kiểm tra kho** ở đầu ra. Mở thử một XML và một PDF. So lại số liệu ở bước 1. Nếu không khớp, dừng tải và kiểm tra đường dẫn, bộ lọc và dữ liệu sao chép. Giữ nguyên bản gốc cho đến khi đối chiếu xong.

## Bàn giao cuối kỳ

- Xác nhận công ty, chi nhánh, nguồn, cơ sở ngày và phạm vi kỳ trên mỗi báo cáo.
- Đối chiếu các nguồn lỗi, thư chờ tải, XML chưa đủ điều kiện và khoảng bán ra chưa xác nhận. Ghi rõ phần còn thiếu khi bàn giao.
- Rà lại hóa đơn thay thế, bị thay thế và điều chỉnh. So số hóa đơn thực xuất và tổng theo từng đồng tiền. Không cộng chồng các lượt tải hoặc các báo cáo riêng theo hộp thư.
- Kiểm tra gói XML với bảng kê. Đối chiếu nội dung và chữ ký số theo quy trình của đơn vị. SHA-256 giúp kiểm tra tệp có thay đổi, không xác nhận chữ ký hay việc kê khai.
- Đóng Collector, sao lưu đầy đủ và chỉ chia sẻ đúng tệp cần thiết với người được phép nhận.
