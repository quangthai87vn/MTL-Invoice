# Kiểm thử tính năng Kiểm tra API Viettel S-Invoice

Phạm vi là ứng dụng Windows bán ra tại `collector/`, phát triển trên C5 MST r1, commit nền `ec66176`. Các kiểm thử tự động khi build dùng hồ sơ, mật khẩu, token, XML, PDF và hóa đơn giả lập. Bộ giả lập trả phản hồi tại HttpMessageHandler. Phiên Web kiểm thử chạy trên trang cục bộ chặn yêu cầu ngoài. Gói phát hành không chứa cấu hình người dùng, hóa đơn hoặc chẩn đoán thật.

## API r5.4.1 · Danh sách và tải chính thức

- Kiểm tra trang tải chỉ dùng Viettel API, cả khi hồ sơ Web hoặc tệp đang mở. Nếu chưa chọn công ty API thì mở cấu hình. Phần xem trước chỉ lấy thông tin công ty API. Lối vào công cụ cũ ở menu ba chấm.
- Kiểm tra danh sách 16 cột, đúng thứ tự trang, tìm và lọc theo nghiệp vụ, tách người mua và công ty, tổng theo bộ lọc, đồng bộ Web với trang thử. Kiểm tra trường hợp khác mẫu, khác ngày và thiếu trạng thái.
- Kiểm tra giao diện 100%, 125%, 150% và chạy gói đã giải nén. Sổ tay dùng chung nguồn [VAN-HANH.md](VAN-HANH.md), được tạo thành HTML khi đóng gói với PowerShell 7. Không kèm dữ liệu mẫu trong ZIP ứng dụng.

## API r5.3.2 · Đối soát hóa đơn có số

- Khi hai phương thức báo đúng mẫu NOT_FOUND_DATA kèm “Không tìm thấy bản ghi”, Collector kiểm tra độc lập bằng báo cáo toàn kỳ. So khớp tập khóa duy nhất, nhóm, mẫu, ngày, tiền tệ và tổng tiền, sau đó kiểm tra lại XML và PDF đã lưu. Kết quả chỉ áp dụng cho hóa đơn có số. Giữ nguyên cờ hoàn tất toàn bộ dữ liệu nguồn, các khoảng cần tra lại và điều kiện đóng gói.
- Bài kiểm thử phân biệt lỗi 400 chung, báo cáo thay đổi tổng, trùng khóa, phát sinh khóa, sai người bán và mất quyền. Chỉ trường hợp có đủ bằng chứng mới nhận trạng thái đã đối soát.
- Bài kiểm thử WPF xác nhận tổng theo tất cả các trang, tổng khi lọc, trạng thái cho kỳ đối soát được và kỳ còn thiếu. Hóa đơn thay thế đủ tệp chỉ tách khỏi số lỗi tải khi tham chiếu đúng bản gốc, không có lỗi tiền hoặc tệp. ZIP vẫn tuân thủ điều kiện nhập cũ.

## API r5.3.1 · Kiểm tra lượt tải nhiều tháng

- getInvoices thực tế có thể trả totalRows. Chấp nhận cả totalRow và totalRows nếu các tổng được cung cấp đều hợp lệ và nhất quán. getInvoicesAll vẫn yêu cầu totalRows.
- Với **Tất cả nhóm**, bỏ tham số adjustmentType ở cả hai yêu cầu. Giá trị 0 chỉ là mã nội bộ. Giữ nguyên kiểm tra MST người bán và các bộ lọc cụ thể. Mỗi trang có tối đa 20 dòng. Không lấy số âm làm số hóa đơn.
- Bài thử mô phỏng 12 tháng có 58 dòng, 2 dòng thiếu số hợp lệ, 56 cặp với 2 hóa đơn thay thế. Tám tháng bị từ chối tiếp tục mang trạng thái chưa xác nhận. Kiểm tra lượt sau dùng lại 112 tệp.
- Đối soát bổ sung theo mục 7.13 của Webservice v2.55 dùng getListInvoiceDataControl với supplierTaxCode, fromDate và toDate dạng dd/MM/yyyy. Giới hạn một lần cho kỳ 2–12 tháng, tất cả nhóm và loại, đã lấy đủ cặp đã chọn nhưng còn khoảng chưa xác nhận. Danh sách đối soát không cấp khóa tải, không xóa cảnh báo hoặc thay đổi điều kiện nhập. Kiểm thử cả khóa phát sinh, sai MST và từ chối quyền. Không sử dụng thông tin xác thực thật trong bộ kiểm thử.

## API r5.3 · Bản Windows thử trên nền bd02f4c

**Bằng chứng và phạm vi.** Với r5.2, 58 dòng chỉ được giữ tạm khi tháng thứ 5 trong lượt từ tháng 12 về tháng 1 gặp hai lần 400. Nếu không được phép chia hoặc xử lý từng phần, ngoại lệ xảy ra trước khi xác nhận danh sách và tạo lịch sử. Nhãn lỗi cũ chưa tách được kiểu data và quyết định dừng. Không có nội dung phản hồi thật để kết luận nguyên nhân phía máy chủ. Ảnh 13 dòng thuộc lượt riêng, chưa xác định tháng và trường bị lỗi.

Theo v2.55 mục 7.7 và 7.37, startDate và endDate là ngày lập dạng yyyy-MM-dd. issueStartDate và issueEndDate là ngày phát hành. Hai mục này không nêu giới hạn một năm. Giới hạn ba tháng của các mục 7.3–7.5 thuộc truy xuất tệp. getInvoices đọc totalRow, giữ cơ chế kết thúc trang ngắn khi thiếu tổng. getInvoicesAll yêu cầu totalRows và giữ nguyên người bán, loại, nhóm tường minh, getAll=false. Đây là hai phương thức tra danh sách. Không gọi getAllInvoices.

| Tình huống mô phỏng | Kết quả cần đối chiếu trong tests-viettel-api.log |
|---|---|
| 01/01–21/12/2026 | 58 dòng trước tháng 8. Hai lỗi chung cho phép chia 17–31 và 01–16. Khi hai nửa đều lỗi, tra tiếp tháng 7 và ghi 59 cặp, tổng toàn kỳ chưa biết. Tra lại cả kỳ tạo lượt mới, thêm 22 cặp, đủ 81. |
| yearOpaque | Phản hồi chuỗi giả lập chỉ là một khả năng. Dừng trước lịch sử và tệp. Sau xác nhận mới truy vấn 11 tháng, bỏ đúng tháng 8. Manifest ghi Gói chưa đủ, ListVerified=false. Hủy hoặc bù một khóa không xóa khoảng thiếu. |
| Phạm vi và kiểm soát lỗi | Tháng đơn, cắt đầu tháng, năm nhuận, nửa tháng, nhiều tháng liên tiếp, tổng không nhất quán, trang sau lỗi, 401/403/429, Retry-After, CAPTCHA, OTP, sai người bán và cảnh báo lồng. Có kiểm tra nhật ký theo từng lệnh và chặn nội dung riêng tư. |
| XML và khóa | XML mới và đã lưu có ngày lập trong tháng bỏ qua đều bị chặn. Không nhận lại tệp theo khóa từ lượt khác để lấp khoảng thiếu. Giữ nguyên số 0 đầu và mã mẫu gốc. Ký hiệu AA/20E chưa ánh xạ an toàn được ghi nhận để đối chiếu. |
| 13 dòng nguồn | Mô phỏng bỏ templateCode ở dòng 13. Lần sau 12/12 cặp, 24 tệp có sẵn, 0 bản xuất mới. Các lý do khác tách riêng MST thiếu, trạng thái, mẫu, ký hiệu, số, trùng và xung đột. |
| WPF | Lượt thử với kho tạm kiểm tra nút xác nhận, quay lại, đổi công ty, mật khẩu dùng một lần và 100/125/150%. Ảnh ở Kiem-thu-API, giao diện dùng dữ liệu giả lập. |

Từ gốc repo chạy `git diff --check` rồi `pwsh -NoProfile -File .\collector\build.ps1`. Đối chiếu nhật ký API, Web, MISA, Excel, ảnh và mã băm trong thư mục dist của lượt build. Chỉ người dùng có quyền mới kiểm tra tài khoản thật theo [hướng dẫn](HUONG-DAN.md).

## API r5.2 · Xử lý tháng không xác nhận được

Ảnh r5.1 cho thấy kỳ năm được chia theo tháng, truy vấn thứ 5 dừng ở trang 1 tháng 8 sau 58 dòng. Cả getInvoices và getInvoicesAll trả HTTP 400. Mục 7.7 và 7.37 của tài liệu v2.55 không nêu giới hạn một năm cho hai thao tác này. Ảnh chưa đủ để phân biệt kỳ trống với lỗi máy chủ hoặc giới hạn của dịch vụ.

- Nút tải chính chỉ tách khoảng ngay trang đầu khi có mã vượt độ dài được nhận diện hoặc hai phương thức trả 400 thuộc danh sách cho phép. Giữ nguyên tham số, chia tối đa một lần trong tháng, duyệt các trang từng nửa. Không tự động gọi thêm nếu có Retry-After. Nếu cả hai nửa không xác nhận được, hạn chế số lần gọi cho các tháng lỗi liên tiếp. Không coi HTTP 400 là kỳ trống.
- Lượt có dữ liệu và khoảng chưa xác nhận ghi trạng thái **Chưa đủ kỳ**, đánh dấu danh sách chưa đầy đủ trong lịch sử và manifest ZIP. Tra lại cả kỳ tạo lượt mới và tận dụng bộ nhớ đệm theo phiên bản cùng kiểm tra tệp. Không tự ghép hóa đơn từ lịch sử vào danh sách mới.
- Thử HTTP mô phỏng từ 01/01 đến 21/12/2026. Kịch bản nhận 58 dòng trước tháng 8, tháng 8 bị từ chối và tháng 7 có 1 hóa đơn. Kết quả giữ 59 cặp XML/PDF, gói chưa đủ. Khi nguồn phục hồi, thêm đúng 22 cặp, tổng 81, lịch sử cũ giữ nguyên. Đây là số liệu giả lập.
- Đã thử hai nửa có dữ liệu với nhiều trang, đúng biên 16–17/08, chỉ một nửa thành công, lỗi liên tiếp tháng 1–8, cả kỳ không xác nhận được, lệnh hủy, sai MST, lỗi trang 2, quyền, Retry-After và 429. Kiểm tra WPF hiển thị đúng kỳ lỗi và chọn lại đúng bộ lọc mà không tự gọi API.

## API r5.1 · HTTP 400 khi tra ngày lập

Mục 7.7 của tài liệu Viettel S-Invoice v2.55 cho phép ngày bắt đầu và kết thúc trùng nhau. Hai trường ngày ở dạng yyyy-MM-dd. Phản hồi thành công có errorCode rỗng, totalRow và invoices. Việc máy chủ trả HTTP 400 kèm trường data không xác nhận được số hóa đơn. Các mẫu lỗi code, message, data trong tài liệu có cả lỗi nghiệp vụ lẫn trường hợp không tìm thấy. Không thể suy ra nguyên nhân chỉ từ tên trường.

Quy trình r5.1 giữ truy vấn getInvoices của r4 và r5. Chỉ ở trang đầu, khi gặp HTTP 400 với dấu hiệu không tìm thấy hoặc phản hồi chung thuộc danh sách cho phép, Collector đối chiếu qua getInvoicesAll theo mục 7.37. Lượt đối chiếu giữ đúng ngày lập và MST, đặt getAll bằng false, giữ bộ lọc loại và truyền rõ adjustmentType. Mục 7.37 mặc định trả mọi nhóm khi bỏ trường này, khác với nhóm gốc mặc định ở mục 7.7.

- Chỉ chấp nhận kết quả đối chiếu có tổng totalRows và danh sách nhất quán. Các trang sau của cùng tháng dùng cùng phương thức. Nếu vẫn lỗi, không ghi kỳ trống hay bắt đầu tải tệp.
- Không chuyển phương thức với lỗi quyền, phiên, OTP, giới hạn tần suất, ngày sai hoặc trang sau bị từ chối. Không tự chuyển sang Web. Dữ liệu lịch sử chỉ gợi ý ngày để chọn lại. Người dùng phải bấm tải sau khi kiểm tra kỳ.
- Đã kiểm thử trên HTTP mô phỏng với tổng bằng 0, 21 hóa đơn qua 2 trang, sai MST ở trang cuối, sai nhóm, tổng mâu thuẫn, thiếu tổng, phản hồi có cảnh báo, HTTP 403, HTTP 400 lặp và lỗi ở trang thứ hai. Đã kiểm tra bộ lọc loại 1, điều chỉnh 11 và nhóm mặc định 1. Kỳ bị từ chối không tạo lượt tải. Khi xác nhận tổng bằng 0, lượt trống ghi rõ phương thức đã dùng.
- Gợi ý ngày lấy theo MST và bộ lọc của kho API đang chọn. Khi chỉ định một ngày, ưu tiên ngày lập trước đó có XML trong cùng tháng. Không tự đổi kỳ, không đưa dữ liệu cũ vào kết quả mới. Không dùng tài khoản thật trong bộ kiểm thử.

## API r4 · Kho theo công ty và toàn bộ các trang

- 237 hóa đơn qua 12 trang, 474 tệp đặt đúng kho mới. Đã mở lại kho, kiểm tra 2 phần ZIP, xuất Excel từ kho API và kiểm tra số hóa đơn, tổng thanh toán trong kế hoạch xuất cùng MST bán trong tệp Excel.
- 56 hóa đơn từ ba trang 20 + 20 + 16. Nhận 112 tệp, đối chiếu 56 XML trong ZIP. Tải lại dùng tệp đã có, sửa một PDF hỏng chỉ cần tải lại một PDF.
- Khi thiếu tổng, kiểm tra 40 hóa đơn và trang trống cuối. Nếu trang lặp, tổng thay đổi, thiếu trang hoặc sai MST ở trang sau, dừng trước khi tải. Với kỳ 353 ngày, truy vấn cả 12 tháng.
- Tách 2 MST cùng thư mục cha, kiểm tra kho khác khi đổi đường dẫn, từ chối dùng kho API làm kho Web. Kiểm tra hủy giữa XML và PDF, hai PDF bị từ chối, khôi phục và xóa mật khẩu giả với DPAPI.
- WPF mô phỏng 56 dòng, 54 PDF, lọc ra 2 dòng thiếu PDF, 16 dòng ở trang cuối. Đổi hồ sơ xóa ô mật khẩu. Quay về Web giữ kho trước đó.
- Mã mới trong Core/ApiArchive.cs, Desktop/ApiCatalog.cs, Desktop/ApiCompanies.cs, Desktop/ApiCompanyDialog.xaml và mã xử lý kèm theo. Bảng đối chiếu và chi tiết đọc PDF từ lịch sử riêng.

## Lịch sử API r3 theo đặc tả Viettel v2.55

Ảnh r2 cho thấy bước xác thực hoàn tất, sau đó getInvoices trả HTTP 400 với kỳ 01/01–19/12/2026. Không có phản hồi máy chủ gốc để kết luận nguyên nhân duy nhất. Các điểm đối chiếu dưới đây dùng tài liệu Webservice Viettel v2.55 ngày 10/11/2026 do người dùng cung cấp.

| Đối chiếu | r2 | r3 |
|---|---|---|
| Mục 5.5 và 7.1 | Cookie riêng và Content-Type JSON, thiếu Accept, chờ 20 hoặc 45 giây | Giữ xác thực token qua cookie riêng, thêm Accept JSON trên cả ba loại yêu cầu. Chờ 75 giây mỗi lần, giới hạn 3 phút cho bước tra danh sách. |
| Mục 7.7 | Gửi cả kỳ trong một lượt, lọc thêm theo ngày phát hành | Gửi theo ngày lập từng tháng, tháng cuối trước, lấy trang 1 và giảm rowPerPage theo số dòng còn lại. Đối chiếu ngày lập XML. |
| Mục 7.7 | Chưa chọn được loại và trạng thái điều chỉnh | Cho chọn loại 1–6 hoặc không lọc loại. Mặc định hóa đơn gốc. Thay thế, điều chỉnh, xóa bỏ và chiết khấu có lựa chọn riêng. |
| Mục 7.3 | Yêu cầu ZIP và PDF riêng | Giữ nguyên số đầy đủ từ API, kể cả khi số trong XML có thêm số 0 đầu. Bỏ qua nếu state được trả rõ và khác 1. |
| Phản hồi lỗi | Thiếu trường data trong bộ nhận diện | Nhận dạng code, message, data, error_description và một số mã theo tài liệu. Chỉ hiển thị gợi ý định sẵn. |

Giới hạn ba tháng được mô tả ở mục 7.3 khi truyền ngày tùy chọn cho yêu cầu tệp. Không dùng giới hạn đó làm kết luận về getInvoices. Ứng dụng chủ động chia kỳ cho thử nghiệm. Khi dừng vì đủ 20 dòng, các tháng trước đó chưa được tra. Kết quả không dùng để xác nhận doanh thu hoặc đối soát đủ kỳ.

### Bằng chứng mô phỏng r3

- Với 353 ngày, xác nhận yêu cầu đầu 01–19/12/2026 lấy tối đa 20 dòng. Sau 7 dòng, yêu cầu 01–30/11/2026 lấy tối đa 13. Không hỏi tháng 10 khi đã đủ. Tải 20 ZIP và 20 PDF, đủ 20 cặp. Kịch bản khác trả 12 tháng trống và không có yêu cầu tệp.
- Qua ca tháng 2 có 29 ngày, ranh giới năm, ngày lập thuộc kỳ và phát hành sang tháng sau, ngày lập XML ngoài kỳ, số hóa đơn ngắn, khóa trùng và xung đột qua hai tháng. Lỗi hoặc sai MST ở tháng thứ hai dừng trước khi tải, không hiện người mua.
- Qua ca lỗi HTTP 400 có thông tin trong data, JSON có BOM, HTTP 200 chứa code 400, lỗi JSON, phiên hết hạn, body trống hoặc quá lớn. Kiểm thử xác nhận không tự thử lại và không lộ mật khẩu hoặc token mô phỏng.
- Dùng cùng phiên trình duyệt giả lập, lập danh sách 20 dòng trước khi thử API và tải đủ 20 XML bằng Web sau khi thử API. Qua kiểm tra hồ sơ, lịch sử và kho SQLite không đổi trong các lượt API.

## Lịch sử bản chẩn đoán API r2

Đã tái hiện bằng mô phỏng trường hợp nhận token rồi gặp HTTP 400 khi lấy danh sách cho kỳ 353 ngày. Mã cũ dừng trước khi đọc JSON lỗi. Bản r2 phân loại trường ngày, quyền, IP và tham số từ các thông báo nhận diện được. Đọc tối đa 64 KiB nội dung lỗi 400/422 cùng một byte kiểm tra vượt ngưỡng. Không chép nội dung lỗi vào thông báo hoặc tệp.

Bộ thử xác minh dừng sau lần gọi thứ hai, không tải tệp, không thử lại và không lộ thông tin giả lập. Đã thử JSON không xác định, trống, HTML, quá lớn, lỗi nghiệp vụ HTTP 200 và một ngày có đủ cặp XML/PDF. Thử WPF kiểm tra nút chọn ngày, kỳ Web giữ nguyên và phân biệt chưa nhận danh sách với danh sách trống. Đây là kiểm thử mô phỏng. Không có bằng chứng về giới hạn số ngày hoặc quyền của tài khoản thật từ các thử nghiệm này.

## Kết quả các phiên bản trước r4

| Nhóm | Bằng chứng từ bộ thử |
|---|---|
| Giao thức | Đúng URL, phương thức, trường JSON, ngày, MST chi nhánh có số 0 đầu, mã mẫu và số đầy đủ. Không gửi cookie khi đăng nhập. Gửi cookie phiên riêng ở các lệnh nghiệp vụ. |
| Kích thước mẫu | 0, 7, 20 và 26 dòng cho ra 0, 7, 20 và 20 hóa đơn. Một tháng đủ 20 gọi 1 lần đăng nhập, 1 lần lấy trang 1, 20 ZIP và 20 PDF. Kiểm tra byte và tên gốc tương ứng. |
| Dữ liệu | Trùng khóa, số tiền xung đột, thiếu trường, ngày ngoài kỳ, ngày XML khác ngày phát hành và sai MST sau dòng 20 đều được thử. Ca 20 XML và 18 PDF hiển thị 18/20 đủ cặp, 2 thiếu PDF. |
| Lỗi HTTP và phiên | HTTP 200 kèm lỗi, 401, 403, 429 có thời gian chờ, 500, OTP, token sai hoặc thiếu, chuyển hướng, hết phiên, mất mạng, timeout và giới hạn có hoặc không có Content-Length. |
| Tệp | Từ chối ZIP có đường dẫn nguy hiểm hoặc lồng, XML có DTD, sai khóa, sai MST, hai phiên bản cùng khóa, Base64 hỏng và PDF giả. Thử mảng byte, hết đĩa và hủy giữa hai tệp. Giữ XML đã hoàn tất, không để tệp .part. |
| Cách ly | So sánh hồ sơ, tệp dữ liệu SQLite đang mở và lịch sử trước và sau các lượt thử. Không có mật khẩu hoặc token giả trong báo cáo và tệp đã ghi. Cùng tab Web lập danh sách 20 hóa đơn trước lượt API, tải lại đủ 20 XML vào kho Web sau đó, cả các khóa trùng mẫu API. |
| Web Viettel | Qua bộ MST r1 gồm 800×600, chiều rộng 390 px, danh sách trễ, tên rút gọn, nhầm người mua, sai chi nhánh, nhiều bảng, hết giờ và hủy. Lượt 56/56 XML qua 6 trang, giữ 55 tệp của kho thử khác và mở lại không tải thêm. Đã thử bảng 54 dòng, đọc bốn trạng thái, tải lẻ, tải lô, giới hạn, chuyển đơn vị và hết phiên. |
| MISA | 237 XML sau khi thử lại ba tệp còn thiếu. Kiểm tra hai ZIP và lượt tăng thêm. |
| Excel | Qua các ca 1, 494, 495 và 510 hóa đơn, công thức, tìm kiếm hàng hóa, làm tròn, thuế suất, chiết khấu và kiểm tra kết quả 54/50/4. Không thay đổi mã xuất Excel. |
| Windows | Build Windows x64 thành công. Qua thử WPF với 20 dòng, 2 PDF lỗi, chuyển nhà cung cấp, hai tùy chọn Web/Tệp, bộ lọc, phân trang và chi tiết. Chạy bản giải nén với SQLite, Playwright ngoại tuyến và xác minh ba gói XML mẫu. |

## Tệp nguồn và hướng dẫn

| Tệp trong collector | Thay đổi |
|---|---|
| `Core/ViettelApiClient.cs` | Phiên HTTP chỉ đọc, xác thực, lỗi, giới hạn và giải mã. |
| `Core/ViettelApiSample.cs` | Đọc dữ liệu, chuẩn hóa khóa, đọc tất cả các trang và loại xung đột. |
| `Core/ViettelApiFiles.cs` | Xác minh tệp, ghi riêng từng lượt và kiểm tra lại băm trước khi mở. |
| `Core/ViettelApiProbe.cs` | Điều phối, tiến trình, kết quả, hủy và giữ tệp đã hoàn tất. |
| `Desktop/MainWindow.xaml`, `Desktop/Providers.cs` | Nút kiểm tra chỉ hiện với Viettel, giữ nguyên hai phương thức cũ. |
| `Desktop/ViettelApiDialog.xaml`, `Desktop/ViettelApiDialog.xaml.cs` | Hộp thoại, mật khẩu, ngày, bảng trạng thái, nút xem kết quả. |
| `Desktop/MainWindow.xaml.cs` | Thử cửa sổ, hai phương thức và kết quả 20 dòng trong chế độ kiểm thử. |
| `Checks/Program.cs`, `Checks/ViettelApi.cs`, `build.ps1` | Lệnh kiểm thử, dữ liệu mô phỏng, chạy hồi quy và đóng gói. |
| `C5.md`, `README.md`, `NGHIEM-THU-API-VIETTEL.md` | Cách dùng, hợp đồng API, cách chạy và báo cáo. |

## Kiểm tra trên máy kế toán

Làm theo [hướng dẫn C5](C5.md#công-ty-và-thu-thập-api-viettel-r4). Dùng ngày lập của một hóa đơn gốc có thể xem trên Web. Với mẫu 1/001 và hóa đơn GTGT, chọn loại 1 và nhóm gốc 1. Khi có kết quả, mở rộng kỳ nếu cần. Đối chiếu số lượng theo cùng nhóm và ngày lập, MST bán, mẫu, ký hiệu, số, ngày và tiền trên Web, XML và PDF. Chỉ kết luận khả năng tải với loại hóa đơn và tài khoản đã thử. Kỳ rỗng chưa kiểm tra được quyền tải.

C5 chỉ nhận khóa chuẩn hóa được theo quy tắc hiện hữu. Mẫu cũ dạng chữ hoặc ký hiệu có dấu gạch chéo không thuộc định dạng Row hiện tại sẽ bị bỏ qua. Không tự suy diễn mã hoặc số. PDF chỉ được kiểm tra cấu trúc cơ bản và gắn với yêu cầu tải, chưa xác minh chữ ký số hoặc nội dung văn bản. Tệp hợp lệ còn trong thư mục thử sau khi đóng. Giữ kín thư mục này.
