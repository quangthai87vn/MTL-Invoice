# MTL Invoice 1.5 trên Windows · Nhận hóa đơn mua vào từ email

[Trang chính](../README.md) · [Đối chiếu Excel](EXCEL.md) · [Biên dịch chương trình](PHAT-TRIEN.md)

Hướng dẫn này dành cho **MTLInvoice.exe** trên máy có Thunderbird. Ứng dụng đọc thư đã đồng bộ xuống máy và lập báo cáo theo từng hộp thư nhận. Các địa chỉ, số tiền và thư trong ảnh đều là dữ liệu minh họa.

Nếu bạn muốn máy chủ tự quét IMAP ngay cả khi máy kế toán đã tắt, xem [MTL Invoice Web trên Docker](WEB.md). Nếu cần lấy hóa đơn bán ra từ tài khoản phát hành Viettel hoặc MISA, xem [MTL Invoice Collector C5](../collector/C5.md).

[Chuẩn bị](#truoc-khi-quet) · [Quét thư](#quet-thu) · [Xem theo hộp thư](#theo-hop-thu) · [Xuất báo cáo](#bao-cao) · [Sao lưu](#sao-luu) · [Xử lý sự cố](#su-co)

<a id="truoc-khi-quet"></a>

## 1. Chuẩn bị trước lần quét đầu

### Kiểm tra môi trường

| Thành phần | Điều cần kiểm tra |
|---|---|
| Máy tính | Windows x64. Tài khoản đang chạy MTL Invoice đọc được hồ sơ Thunderbird và ghi được vào thư mục lưu. |
| Thunderbird | Tài khoản IMAP hoặc POP3 lưu Hộp thư đến dưới dạng một tệp mbox. Đồng bộ cả nội dung và tệp đính kèm. |
| Bản đóng gói | Giải nén trọn thư mục. Giữ `MTLInvoice.exe` cùng thư mục ẩn `.playwright`. Bản phát hành tự chứa đã kèm môi trường chạy .NET. |
| Trang tra cứu | Cài Microsoft Edge và cho phép truy cập mạng nếu cần tải qua liên kết. Tệp đính kèm có thể xử lý ngoại tuyến. |
| Xem báo cáo | Có thể tạo XLSX khi chưa cài Excel. Nút mở tệp sử dụng chương trình đọc XLSX mặc định của Windows. |

Trong Thunderbird, mở thử một thư có hóa đơn và kiểm tra tệp đính kèm đã tải về máy. Với IMAP, nếu chỉ có tiêu đề, hãy kiểm tra phần đồng bộ và lưu trữ của tài khoản. Mở lại Thunderbird để hoàn tất đồng bộ trước khi quét.

MTL Invoice tìm hồ sơ trong `%APPDATA%\Thunderbird` và đọc thông tin máy chủ của từng tài khoản. Ứng dụng chỉ quét tệp `INBOX` cục bộ, bỏ qua thư đã đánh dấu xóa. Thư đã chuyển sang thư mục con, Lưu trữ, Thư rác, Thùng rác hoặc kho Maildir nằm ngoài phạm vi này.

### Chọn cách khởi động

Cấu hình mặc định quét **ngay khi mở**, chọn tất cả hộp thư, dùng mốc **01/01/2026**, bật tải liên kết và tự quét lại. Nếu phù hợp, mở `MTLInvoice.exe` rồi chuyển tới mục 2.

Để **xem lại cài đặt trước khi quét lần đầu**, đóng MTL Invoice và tạo tệp `%LOCALAPPDATA%\MTLInvoice\settings.json` nếu chưa có. Có thể dán đường dẫn thư mục vào thanh địa chỉ Explorer. Tạo thư mục `MTLInvoice` nếu cần. Lưu tệp dạng UTF-8, kiểm tra đuôi tệp là `.json`. Nếu đã có cấu hình, hãy sao lưu trước khi sửa.

```json
{
  "Output": "D:\\KeToan\\Hoa don XML",
  "From": "2026-01-01T00:00:00",
  "MisaEnabled": false,
  "Auto": false,
  "Accounts": ["ketoan@example.org"]
}
```

Thay `Output` bằng đường dẫn tuyệt đối có quyền ghi và thay địa chỉ ví dụ bằng hộp thư thực tế. Dùng `"Accounts": null` khi cần tự nhận mọi tài khoản. Trong JSON, dùng hai dấu `\\` cho mỗi dấu phân cách thư mục. Tên cấu hình cũ `MisaEnabled` điều khiển **toàn bộ sáu nguồn liên kết**. Giá trị `false` vẫn cho phép đọc tệp đính kèm và đối chiếu các XML đã tải trước đây.

Khi mở ứng dụng với cấu hình trên, kiểm tra địa chỉ, ngày và thư mục trước khi bấm **Quét ngay**. Từ lần sau, có thể thay đổi trực tiếp bằng giao diện.

<a id="quet-thu"></a>

## 2. Chọn hộp thư và chạy một lượt

1. Trong thanh bên trái, bấm ô dưới **HỘP THƯ THUNDERBIRD**.
2. Bật **Tự động quét tất cả hộp thư** để nhận cả tài khoản thêm sau này. Nếu chỉ cần một số hộp thư, tắt chế độ này và bật từng địa chỉ cần đọc. Chọn ít nhất một hộp thư khả dụng.
3. Kiểm tra **Quét thư từ ngày**, **Tải qua liên kết** và **Đổi thư mục** trước khi lưu lựa chọn. Nút **Lưu và quét** bắt đầu quét ngay. Có thể bấm **Hủy** để quay về kiểm tra các tùy chọn trước.
4. Theo dõi dòng trạng thái cuối cửa sổ. Ứng dụng lần lượt đọc từng hộp thư, đối chiếu XML, tải các liên kết còn thiếu nếu được bật, rồi cập nhật Excel.
5. Khi nút **Dừng** trở lại **Quét ngay**, xem cảnh báo, số XML mới và thời điểm quét tiếp theo. Nếu đã bấm **Dừng** giữa chừng, hãy chạy lại một lượt đầy đủ để hoàn tất chỉ mục và Excel. XML đã ghi thành công vẫn được giữ.

![Hộp thoại chọn các địa chỉ nhận cần quét](images/hop-thu.png)

**Quét thư từ ngày** dùng ngày gửi theo giờ máy. Nếu thiếu ngày gửi, ứng dụng thử dùng thời điểm máy chủ ghi trong tiêu đề `Received`. Thư không xác định được ngày sẽ được tính vào số thư không đọc được. Đổi ngày làm trống kết quả đang hiện, bấm **Quét ngay** để tính lại.

**Tự quét mỗi 5 phút** hoạt động khi ứng dụng đang mở, kể cả lúc thu nhỏ. Bộ đếm bắt đầu lại sau khi kết thúc lượt trước. **Dừng** chỉ hủy lượt đang chạy. Muốn tạm ngừng lâu hơn, tắt tự quét. Ứng dụng không tự đăng ký khởi động cùng Windows.

### Cách chương trình lấy XML

1. Ưu tiên XML đính kèm trực tiếp hoặc nằm trong ZIP. Ứng dụng có thể nhận nhiều XML trong một thư và không giải nén toàn bộ ZIP ra ổ đĩa.
2. Nếu đã lấy được XML hợp lệ từ tệp đính kèm, ứng dụng bỏ qua các liên kết trong thư đó. Tệp bổ sung bị lỗi vẫn có thể tạo một mục **Cần kiểm tra**.
3. Với thư có dấu hiệu liên quan đến hóa đơn nhưng thiếu XML dùng được, chương trình tìm mẫu liên kết được hỗ trợ. Nếu chỉ mục còn khớp với tệp trên đĩa, chương trình dùng lại XML đã có.
4. Khi cần tải, chương trình mở đường dẫn HTTPS được nhận diện trong một phiên trình duyệt riêng. Dịch vụ tương ứng có thể nhận tham số tra cứu trong đường dẫn. Ứng dụng không yêu cầu mật khẩu Thunderbird. Tắt **Tải qua liên kết** nếu chỉ muốn xử lý cục bộ.

| Trang được hỗ trợ | Cách lấy chứng từ |
|---|---|
| MISA meInvoice | Mở liên kết tra cứu, chọn **Tải hóa đơn**, sau đó chọn định dạng XML |
| Bkav eHoadon | Tìm mục tải về trong khung hiển thị hóa đơn, chọn XML |
| Mắt Bão | Tìm nút tải XML trên trang xem hóa đơn |
| EasyInvoice của SoftDreams | Chọn nút tải XML trên trang xem từ email |
| eHoaDonDienTu | Chọn đường dẫn tải XML trên trang tra cứu |
| VNPT | Nhận tệp tải về hoặc nội dung XML trả về trực tiếp |

Chỉ những mẫu đường dẫn mà phiên bản này nhận diện mới được xử lý. Giao diện trang có thể thay đổi. Nếu trang yêu cầu đăng nhập, CAPTCHA hoặc xác minh khác, mở thư gốc và kiểm tra thủ công. Sau lỗi tra cứu, chương trình đang mở đợi khoảng một giờ trước khi tự thử lại liên kết đó. **Quét ngay** cho phép thử sớm hơn.

<a id="theo-hop-thu"></a>

## 3. Xem và mở Excel của từng địa chỉ

| Vị trí | Điều khiển | Phạm vi tác động |
|---|---|---|
| Thanh bên trái | **Hộp thư Thunderbird** | Chọn địa chỉ sẽ được đọc và cập nhật ở các lượt quét |
| Phía trên bốn chỉ số | **Email nguồn** | Đổi hộp thư nhận đang xem, các chỉ số, danh sách và tệp mở bằng nút Excel |
| Bên cạnh ô tìm kiếm | **Bộ lọc** | Thu hẹp kết quả của lượt quét đang xem |
| Dưới danh sách | **Xuất Excel theo lọc** | Tạo một bản sao chỉ gồm hóa đơn phù hợp và đủ dữ liệu |

**Email nguồn** là hộp thư **nhận** trong Thunderbird. Ví dụ, hóa đơn do nhà cung cấp gửi tới `ketoan@example.org` sẽ nằm trong tệp của `ketoan@example.org`. Cột **Nguồn / Hộp thư** còn cho biết XML đến từ tệp đính kèm hay dịch vụ tra cứu.

- Chọn một địa chỉ và bấm **Mở Excel riêng**. Tên tệp và tiêu đề trên cả hai sheet ghi địa chỉ nhận. Hộp thư chưa có XML vẫn có tệp riêng với số liệu bằng 0 sau một lượt quét thành công.
- Chọn **Tất cả hộp thư** và bấm **Mở Excel tổng hợp** để xem toàn bộ kho, kể cả XML đã lưu từ trước. Nếu kho chưa có hóa đơn, bảng tổng hợp có thể chưa được tạo.
- Đưa chuột lên một dòng để xem thông tin bổ sung. Nhấp đúp hoặc chọn **Xem vị trí tệp** để tìm XML gốc. **Mở thư mục** mở thư mục lưu chung.

### Đọc số liệu đúng phạm vi

| Chỉ số | Ý nghĩa |
|---|---|
| Thư đã quét | Số thư trong phạm vi ngày và hộp thư đang xem, bao gồm cả thư thông thường |
| XML đã lưu | Số XML khác nhau tìm thấy trong lượt quét, gồm cả tệp đã có trên máy |
| Qua liên kết | Số XML có nguồn từ trang tra cứu, kể cả bản đã đối chiếu trong kho |
| Cần kiểm tra | Số trường hợp cần xem lại. Một mục có thể là thư thông báo hay một tệp lỗi, chưa chắc là một hóa đơn còn thiếu |
| XML mới | Số tệp mới ghi xuống đĩa trong lượt quét của tất cả hộp thư được xử lý |
| Số hóa đơn và dòng hàng cạnh nút Excel | Dữ liệu trong bảng tự động của nguồn đang chọn, có thể gồm hóa đơn cũ ngoài khoảng ngày quét |

Một lượt quét báo **0 XML mới** vẫn có thể hiển thị nhiều hóa đơn. Đó là kết quả thường gặp khi các XML đã có trên đĩa. Bốn chỉ số thay đổi theo **Email nguồn**. Số kết quả và tổng thanh toán dưới danh sách còn phụ thuộc từ khóa, thẻ trạng thái và bộ lọc.

<a id="bao-cao"></a>

## 4. Lập báo cáo theo kỳ

Ví dụ cần lấy hóa đơn của một hộp thư trong tháng 3/2026, có mặt hàng chịu thuế suất 8%.

1. Đảm bảo **Quét thư từ ngày** đủ sớm để bao gồm các email liên quan. Bấm **Quét ngay** nếu vừa đổi ngày.
2. Chọn địa chỉ tại **Email nguồn** và thẻ **Đã lưu**.
3. Bấm **Bộ lọc**, đặt **Ngày lập từ** là `01/03/2026` và **Đến hết ngày** là `31/03/2026`. Cả hai mốc đều được tính theo ngày lập trong XML.
4. Chọn thuế suất `8%`. Nếu điền cả tên hoặc mã hàng, hai điều kiện phải khớp trên cùng một dòng hàng. Có thể nhập tên hoặc mã số thuế của người bán hay người mua, số hóa đơn, ký hiệu và khoảng tổng thanh toán. Số tiền có thể ghi `1500000` hoặc `1.500.000`.
5. Bấm **Áp dụng**. Kiểm tra số kết quả và tổng tiền trước khi chọn **Xuất Excel theo lọc**. Dùng tên mới, ví dụ `Bao-cao-thang-03-2026.xlsx`.
6. Mở bản sao và đối chiếu hai sheet. Mỗi hóa đơn khớp được xuất **đủ tất cả dòng hàng**, kể cả dòng chịu mức thuế khác. Báo cáo này lọc theo hóa đơn, vì vậy không dùng tổng của cả tệp làm tổng riêng cho thuế suất 8%.

![Bộ lọc minh họa các điều kiện ngày lập, nguồn XML, người bán và tổng thanh toán](images/bo-loc.png)

Tìm kiếm nhanh hỗ trợ từ khóa không dấu. Chọn **Chỉ hiện hóa đơn thiếu mã số thuế người mua** để rà soát ô trống. **Xóa bộ lọc** trong hộp thoại xóa điều kiện chi tiết. Dấu **×** cạnh ô tìm kiếm xóa cả từ khóa và lựa chọn Email nguồn. Thẻ **Tất cả** hiển thị lại cả hai trạng thái.

### Đối chiếu cuối ngày

- Chọn từng hộp thư, xem **Cần kiểm tra** rồi **Xem chi tiết**. Tìm lại tiêu đề trong Thunderbird và kiểm tra tệp đính kèm hoặc trang tra cứu đáng tin cậy.
- Nếu cần bổ sung XML tải thủ công, đặt bản gốc vào thư mục gốc của kho hoặc thư mục `YYYY\MM` và quét lại. Tệp này có thể vào bảng tổng hợp. Để có trong file riêng, ứng dụng cần nhận diện được liên hệ giữa XML và hộp thư.
- So sánh số hóa đơn, ký hiệu, mã số thuế người bán, ngày lập và tổng tiền với XML. Xem [quy tắc tính và đối chiếu](EXCEL.md) trước khi cộng số liệu từ nhiều hộp thư.

<a id="sao-luu"></a>

## 5. Sao lưu, chuyển thư mục và phục hồi

Với bản đóng gói, thư mục mặc định `Hoa don XML` nằm cạnh thư mục chứa chương trình. Cấu trúc dưới đây dùng dữ liệu minh họa.

```text
KeToan/
├── MTL Invoice/
│   ├── MTLInvoice.exe
│   └── .playwright/
└── Hoa don XML/
    ├── 2026/03/…xml
    ├── Hóa đơn.xlsx
    ├── Hóa đơn - ketoan@example.org.xlsx
    ├── .mtl-index.json
    ├── .mtl-inbox-ketoan@example.org.json
    ├── .mtl-excel-ketoan@example.org.json
    ├── .mtl-excel.json
    └── Sao lưu Excel/
```

| Thành phần | Mục đích |
|---|---|
| XML gốc | Nguồn dựng lại Excel. Tên tệp gồm ngày, MST người bán, ký hiệu, số hóa đơn và một phần mã băm. |
| `.mtl-index.json` | Đối chiếu liên kết đã xử lý với tệp XML và mã băm nội dung |
| `.mtl-inbox-…json` | Lịch sử mã băm XML thuộc từng hộp thư nhận, cần thiết khi thư cũ đã di chuyển |
| `.mtl-excel…json` | Nhận biết bảng do ứng dụng quản lý, phát hiện thay đổi và tránh ghi lại khi dữ liệu giữ nguyên |
| `Sao lưu Excel` | Bản trước khi ứng dụng cần thay bảng đã bị sửa hoặc khi số dòng giảm |
| `%LOCALAPPDATA%\MTLInvoice\settings.json` | Thư mục lưu, ngày bắt đầu, lựa chọn tài khoản và chế độ quét của người dùng Windows |

**Chuyển sang ổ đĩa khác**

1. Chờ lượt quét kết thúc. Tắt tự quét, đóng MTL Invoice và các bảng Excel.
2. Sao chép toàn bộ thư mục dữ liệu, kể cả các tệp `.mtl-*.json`. Giữ bản gốc cho đến khi kiểm tra xong.
3. Mở lại ứng dụng, bấm **Đổi thư mục** và trỏ tới thư mục vừa sao chép. Nút này chỉ đổi đường dẫn lưu.
4. Bấm **Quét ngay**. Đối chiếu từng bảng riêng và bảng tổng hợp với bản cũ, rồi bật lại tự quét nếu cần.

**Phục hồi** bằng cách sao chép một bản sao lưu đầy đủ sang thư mục riêng và làm theo bước 3–4. Nếu chỉ còn Excel, các tệp XML gốc và thông tin chữ ký không thể tái tạo từ các cột trong bảng. Nếu còn XML nhưng mất chỉ mục hộp thư, cần quét lại các thư còn lưu trong Thunderbird để khôi phục mối liên hệ.

<a id="su-co"></a>

## 6. Xử lý sự cố

| Triệu chứng | Cách xử lý |
|---|---|
| Chưa kết nối, thiếu một địa chỉ | Mở Thunderbird, đồng bộ hộp thư, kiểm tra định dạng mbox và tài khoản đã được chọn trong thanh bên trái. Quét lại khi Thunderbird hoàn tất thu gọn hộp thư. |
| Có email nhưng không thấy hóa đơn | Kiểm tra thư còn trong INBOX, ngày quét, nội dung đã đồng bộ và thẻ trạng thái. Xóa bộ lọc, chọn đúng Email nguồn. |
| Không có XML hoặc liên kết được hỗ trợ | Mở thư gốc, kiểm tra có phải thông báo hóa đơn hay không. Nếu chỉ có PDF, yêu cầu XML hoặc lấy từ trang tra cứu hợp lệ. |
| Không mở được Edge hoặc tải XML thất bại | Kiểm tra Edge, thư mục `.playwright`, kết nối mạng và tùy chọn tải liên kết. Xem lại hạn của mã tra cứu. |
| Có XML nhưng ít dòng hơn trong Excel | Kiểm tra cảnh báo thiếu ngày lập, cấu trúc XML, nội dung trùng và tệp Excel bị khóa. Đối chiếu với đúng kho đang chọn. |
| Không cập nhật được một bảng | Đóng đúng tệp Excel đang mở và quét lại. Kiểm tra quyền ghi và dung lượng ổ đĩa. Các bảng khác có thể đã cập nhật thành công. |
| Ứng dụng báo đã có tệp không do ứng dụng quản lý | Giữ bản cũ dưới tên khác hoặc phục hồi chỉ mục cùng bản sao lưu, rồi quét lại. Đừng xóa file kế toán để thử. |
| Không đọc được chỉ mục hộp thư | Sao lưu kho hiện tại và khôi phục tệp chỉ mục tương ứng từ bản sao tốt. Tránh sửa thủ công các mã băm. |
| Nút xuất theo lọc bị mờ | Chờ quét xong và kiểm tra có ít nhất một hóa đơn đọc được dữ liệu Excel trong kết quả hiện tại. |
| Sau khi tắt ứng dụng không còn tự quét | Mở lại chương trình, bật **Tự quét mỗi 5 phút** và thu nhỏ cửa sổ. |

Khi báo lỗi công khai, chỉ gửi phiên bản, thao tác tái hiện và thông báo đã che thông tin riêng. Tránh đính kèm thư gốc, tài liệu kế toán, chỉ mục hoặc đường dẫn có mã truy cập.
