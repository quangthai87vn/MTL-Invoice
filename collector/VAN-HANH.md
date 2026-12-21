# Vận hành MTL Invoice Collector C5

**Viettel API r5.4.1 · Windows x64 · Hóa đơn bán ra**

Dùng Collector để tải XML và PDF, đối chiếu với danh sách của nhà cung cấp, lưu theo từng công ty và xuất báo cáo. Collector không lập, ký, gửi hay hủy hóa đơn trên Viettel.

> **Thao tác hằng ngày** — Chọn công ty và kiểm tra MST → **Tải hóa đơn** → chọn ngày lập → **Tải hóa đơn** → **Xem hóa đơn** → kiểm tra phạm vi, tệp và trạng thái trước khi xuất.

## Cài trên máy mới

1. Tải **MTL.Invoice.Collector-win-x64.zip** của bản **collector-c5-api-r5.4.1** trên GitHub Releases. Chọn đúng gói Windows, tránh chọn hai gói *Source code*. Nếu cần đối chiếu, chạy `Get-FileHash .\MTL.Invoice.Collector-win-x64.zip -Algorithm SHA256` trong PowerShell tại thư mục tải và so cả chuỗi với tệp `.sha256` cùng bản.
2. Giải nén toàn bộ vào thư mục mới. Mở **MTL-Collector → MTL.Invoice.Collector.exe**. Giữ các DLL và thư mục `.playwright` bên cạnh ứng dụng. Gói đã kèm .NET. Dùng API cần Internet. Trình duyệt chỉ cần cho chức năng Web.
3. Kiểm tra tiêu đề **C5 · API r5.4.1**. Nếu nâng cấp, hãy hoàn tất lượt đang chạy, đóng bản cũ và sao lưu kho trước. Không chạy hai bản trên cùng một kho.
4. Nếu cần lịch sử cũ, đọc mục **Sao lưu và chuyển máy** trước khi tạo hồ sơ. Nếu chỉ cần tải mới, tiếp tục bên dưới.

## Thiết lập từng công ty

1. Vào **Công ty & API → Thêm công ty**. Nhập tên và **MST người bán** đúng chi nhánh, giữ cả số 0 ở đầu. Một MST có một hồ sơ. Nếu MST đã có, mở hồ sơ đó để sửa. Khi đổi MST, hãy tạo công ty mới.
2. Ở **Thư mục lưu**, chọn thư mục cha có sẵn trên ổ cục bộ cho phép ghi, ví dụ `D:\HoaDonBanRa`. Chọn ngoài OneDrive, thư mục chương trình, mã nguồn và kho mua vào. Collector tạo thư mục riêng dạng `Viettel-<MST>`. Nhiều công ty có thể dùng chung thư mục cha.
3. Nhập tên đăng nhập và mật khẩu S-Invoice. Chọn **Ghi nhớ trên tài khoản Windows này** nếu dùng tài khoản Windows riêng. Mật khẩu đã lưu có thể để trống khi sửa cùng tên đăng nhập. Bỏ ghi nhớ, nhập mật khẩu và lưu để dùng một lượt. **Quên mật khẩu** xóa thông tin ghi nhớ của hồ sơ trên máy.
4. Mở **Kỳ và bộ lọc tải thử**, chọn một ngày đã biết có hóa đơn. **Kiểm tra kết nối** kiểm tra xác thực và truy vấn trang đầu. **Tải thử 20 HĐ** kiểm tra thêm việc lấy tệp. Bấm **Mở thư mục thử** để xem kết quả.
5. Bấm **Lưu công ty**, chọn công ty cần dùng rồi kiểm tra lại tên, MST và đường dẫn ở trang tải. Nhãn **Đã cấu hình** chỉ cho biết có thông tin để đăng nhập. Quyền API được kiểm tra khi gửi yêu cầu.

| Mục đích | Nút cần dùng | Kết quả |
| --- | --- | --- |
| Xem tài khoản có truy vấn được | Kiểm tra kết nối | Không tải tệp vào kho |
| Thử ít hóa đơn | Tải thử 20 HĐ | Tối đa 20 hóa đơn, lưu riêng |
| Thử mọi trang | Tùy chọn nâng cao → Thử mọi trang ngoài kho | Kết quả thử ngoài lịch sử chính |
| Lưu chính thức cho công ty | Tải hóa đơn → Tải hóa đơn | Đọc các trang theo bộ lọc, lưu vào kho công ty |

Các tệp thử nằm dưới `%LOCALAPPDATA%\MTL Invoice Collector\ApiTests\Viettel`. Nếu dùng tài khoản thật, các tệp thử cũng chứa dữ liệu kinh doanh. Muốn xuất Excel từ dữ liệu đó, hãy chạy tải chính thức.

## Tải một ngày, tháng hoặc năm

1. Bấm tên công ty ở thanh trên nếu cần chuyển đơn vị. Vào **Tải hóa đơn**. Màn hình này dùng Viettel API. Nếu nút chính ghi **Cấu hình API**, chọn hoặc hoàn thiện hồ sơ trước.
2. Chọn mốc nhanh hoặc nhập **Từ ngày lập** và **Đến ngày lập**, tính cả hai ngày. **Năm nay** lấy từ đầu năm đến hôm nay theo giờ Việt Nam. Để lấy năm đã kết thúc, nhập ngày 01/01 và 31/12 của năm đó.
3. Trong **Tùy chọn nâng cao**, giữ **Tất cả loại** và **Tất cả nhóm** để tra rộng. Chỉ chọn một nhóm nếu cần giới hạn báo cáo. Để trống **Kiểm tra lại phiên bản cả kỳ** khi muốn dùng lại tệp phù hợp. Bật khi cần kiểm tra lại các bản đã lưu.
4. Chọn **Theo hóa đơn** để đặt tên theo ngày lập, ký hiệu và số, hoặc **Giữ tên gốc** để ưu tiên tên nhà cung cấp. Kiểm tra đường dẫn **Thư mục bản xuất**. Bấm **Tải hóa đơn** một lần.
5. Theo dõi tháng, trang và số cặp XML/PDF. Collector đọc từ tháng mới đến tháng cũ. Mỗi trang API có tối đa 20 dòng. Số dòng ở chân bảng chỉ thay đổi cách xem. Khi kết thúc, chọn **Xem hóa đơn**.

Muốn xem lại, mở **Lịch sử tải → Xem kết quả** ở đúng công ty và kỳ. Danh sách thuộc từng lượt. Các lượt trùng thời gian có thể dùng chung tệp, vì vậy không cộng số hóa đơn của nhiều lượt để lấy tổng năm.

## Đọc kết quả và đối soát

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

## Tra cứu và đọc trạng thái

- Mở **Hóa đơn bán ra**. Gõ số hóa đơn, khách hàng hoặc MST. Dùng **Tìm nâng cao** để chọn ngày lập hoặc ngày phát hành, mẫu, ký hiệu, trạng thái hóa đơn, gửi CQT hoặc báo cáo 04SS. Bấm **Tìm kiếm**. Nếu không thấy dòng, chọn **Đặt lại** và kiểm tra lượt trong lịch sử.
- **Ngày lập** nằm trong XML. **Ngày phát hành** có thể khác ngày lập, nhất là cuối tháng. Khi so với Viettel, chọn cùng cơ sở ngày, đúng đơn vị, loại và nhóm. Bộ lọc chỉ tìm trong lượt đang mở.
- Chọn **Cột hiển thị → Hiện đủ 16 cột** rồi cuộn ngang nếu cần. Bấm tiêu đề để sắp xếp. Mở chi tiết bằng nút thông tin hoặc phím Enter. Biểu tượng XML và PDF mở tệp đã lưu.
- **Đã phát hành**, **Hóa đơn thay thế** và **Bị thay thế** mô tả quan hệ nghiệp vụ. Chọn **Bộ lọc → Thay thế / bị thay** để xem hai phía khi có tham chiếu khớp. Nếu thiếu bản liên quan, tìm thêm kỳ chứa bản gốc hoặc kiểm tra trên Viettel.
- **Tổng theo danh sách** cộng các dòng khớp bộ lọc trên mọi trang và có thể gồm cả hai phía của cặp thay thế. Không dùng trực tiếp làm doanh thu. Dấu **—** cho biết thiếu dữ liệu hoặc chưa thể cộng, chẳng hạn khi có nhiều loại tiền.
- **Có mã** trong XML chỉ cho biết tìm thấy MCCQT. Quan sát riêng **Gửi CQT**, **Kê khai thuế**, **Chuyển đổi** và thời điểm cập nhật. Dấu **—** không có nghĩa là bị từ chối hoặc chưa gửi.

### Bổ sung trạng thái từ S-Invoice

Chọn **Đồng bộ Web** hoặc **… → Đồng bộ trạng thái Viettel** nếu có. Tự đăng nhập trong trình duyệt riêng của Collector. Mở **Hóa đơn đã phát hành**, chọn đúng nhà cung cấp, **Ngày phát hành**, tất cả trạng thái gửi và xóa bộ lọc phụ. Trở lại Collector, bấm đồng bộ lần nữa. Giữ nguyên tab cho đến khi hoàn tất.

Collector đối chiếu thông tin nhận diện trước khi ghi trạng thái vào lịch sử cục bộ. Kiểm tra số dòng khớp và nhãn **Dữ liệu cũ**. Đồng bộ không thêm hóa đơn vào lượt. Muốn dùng MISA, thu từ Web hoặc nhập XML/ZIP riêng, mở **… → Web và tệp** ở góc trên bên phải. Chọn lại công ty API để trở về kho Viettel.

## Xuất Excel, XML và PDF

| Nhu cầu | Thao tác | Điều cần kiểm tra |
| --- | --- | --- |
| Gửi bản đọc của hóa đơn | **Mở thư mục** | Lấy cặp XML và PDF trong `Ban-xuat` theo năm, tháng. Nếu bản sao bị mất, chọn **… → Tạo lại bản xuất**. |
| Lập bảng kê | **Xuất Excel** | Mặc định lấy các dòng đã lọc trên mọi trang. Muốn xuất riêng, đánh dấu dòng và chọn **Chỉ hóa đơn đã chọn** trong hộp xuất. |
| Xem lý do chênh lệch | **… → Xuất CSV** | Chọn báo cáo theo bộ lọc hoặc đối chiếu toàn kỳ. Kiểm tra dữ liệu nhạy cảm trước khi chia sẻ. |
| Bàn giao gói XML | **Gói nhập XML → Mở gói XML** | Kiểm tra kỳ, số XML đủ điều kiện và trạng thái gói. Giữ ZIP cùng `manifest.json`. Dùng **… → Kiểm tra thư mục ZIP** để đối chiếu. |

Trong hộp Excel, chọn từng loại tiền, xem số hóa đơn đủ điều kiện, tổng trước thuế, thuế, tổng thanh toán và lý do loại. Bấm **Lưu Excel…**. Tệp có hai trang tính **Hóa đơn** và **Hàng hóa**. Một hóa đơn có thể có nhiều dòng hàng.

> **Trước khi bàn giao** — Đối chiếu hóa đơn thay thế, bị thay thế và điều chỉnh. Một cặp tệp đủ vẫn có thể bị giữ lại khi xuất Excel. Gói XML có tiêu chí riêng, có thể chứa bản gốc trong khi bản thay thế chờ xem xét. Kiểm tra từng khóa khi nhập. Trạng thái **Đã vào gói** chưa xác nhận đã nhập vào phần mềm khác.

## Xử lý lỗi và tải bù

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

## Sao lưu và chuyển máy

**Chỉ cài phần mềm** — Mang gói Windows sang máy mới, tạo lại hồ sơ và nhập mật khẩu. Bản phát hành không kèm dữ liệu, lịch sử hay tài khoản của doanh nghiệp.

**Mang theo lịch sử API** — Thực hiện riêng cho từng MST.

1. Trên máy cũ, ghi lại thư mục cha, MST, kỳ và số cặp của một lượt để so sánh. Kết thúc mọi lượt tải, đóng Collector và giữ nguyên bản gốc.
2. Sao lưu nguyên thư mục `Viettel-<MST>`, gồm `MTL-Collector-Store`, `Ban-xuat` nếu có và cả tệp ẩn. Trong kho có chỉ mục `collector.sqlite`, tệp gốc và dữ liệu đối chiếu. Chỉ sao chép `Ban-xuat` sẽ mất phần lịch sử trên máy mới.
3. Chép bản sao vào thư mục cha mới trên ổ cục bộ, dưới tài khoản Windows sẽ sử dụng Collector. Không trộn với kho đã có. Nếu thư mục đích đã có dữ liệu, chọn thư mục cha trống khác.
4. Mở bản mới, tạo hoặc sửa hồ sơ đúng MST. Nếu dữ liệu nằm tại `D:\HoaDonBanRa\Viettel-<MST>\MTL-Collector-Store`, chọn **D:\HoaDonBanRa** làm thư mục cha. Kiểm tra đường dẫn kho hiện ra rồi nhập lại thông tin S-Invoice. Mật khẩu ghi nhớ gắn với người dùng Windows và hồ sơ.
5. Mở **Lịch sử tải**, so kỳ và số cặp với máy cũ. Bấm **… → Kiểm tra kho** và thử mở một XML cùng PDF. Nếu thiếu lịch sử, dừng tải và kiểm tra lại vị trí sao chép. Giữ bản sao lưu đến khi đối chiếu xong.

### Kiểm tra cuối kỳ

- Đúng công ty, chi nhánh, khoảng ngày và bộ lọc cần báo cáo.
- Đã xử lý hoặc ghi rõ khoảng chưa xác nhận và các dòng thiếu số.
- Đã rà soát các cặp thay thế, điều chỉnh, tệp thiếu và tiền tệ.
- Đã kiểm tra số dòng được xuất, lý do loại và trạng thái gói.
- Đã sao lưu kho sau khi đóng ứng dụng và kiểm soát người có quyền xem dữ liệu.
