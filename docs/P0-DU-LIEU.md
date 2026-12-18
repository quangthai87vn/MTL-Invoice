# P0 · Bảo toàn và đối chiếu dữ liệu

[Báo cáo P0](P0.md) · [Quy tắc Excel](EXCEL.md) · [Hướng dẫn Docker](DOCKER.md) · [Kế hoạch P1](P1-KE-HOACH.md)

**Phạm vi bằng chứng** gồm kho giả lập do bộ kiểm thử tạo. Các bước chuyển kho dưới đây là kế hoạch cho những đợt sau. Chưa chạy nhập dữ liệu, chưa sửa hay kiểm kê dữ liệu thật.

## 1. Từ dữ liệu hiện có sang mô hình đích

| Dữ liệu nguồn | Dùng để đối chiếu | Đích và xử lý ngoại lệ |
|---|---|---|
| `/data/settings.bin` | Giải mã bằng Vault, giữ nguyên tên ứng dụng `MTLInvoice.Web` và mục đích `mtl.v1.settings`. Đối chiếu danh sách nguồn, trạng thái bật, mốc ngày, lịch và cổng. | P1 chỉ quản trị viên hệ thống được đọc cấu hình cũ. P2 lập MailboxId theo từng giai đoạn hiệu lực sau xác nhận. Không mặc định gán công ty từ email đăng nhập. |
| `/data/imap-{hash}.bin` | Khóa cũ băm từ Address, Host, Port và User. Journal có UIDVALIDITY, From, UID, thư rút gọn, tệp, liên kết và lý do. Không xuất nội dung hoặc URL vào nhật ký. | MailMessages, Receipts và mốc riêng theo MailboxId, thư mục, UIDVALIDITY, UID. Có thể thiếu thư đã di chuyển. Không tự dựng ngày nhận từ ngày lập. |
| `/data/last-scan.bin` | Snapshot gần nhất. `CachedRow.Restore` kiểm tra lại tệp và nạp chi tiết từ XML nhưng dùng lại Summary đã lưu. | Chỉ hỗ trợ đối chiếu. Không suy lịch sử hoặc tổng hợp chính thức từ snapshot. |
| `/data/invoices/*.xml` và `YYYY/MM/*.xml` | Liệt kê tệp thực tế, kích thước, SHA-256 toàn bộ byte, loại XML, ngày lập và lỗi đọc. Đối chiếu hash đầy đủ thay vì 12 ký tự đầu trong tên tệp. | Documents duy nhất theo (CompanyId, SHA256), lưu XML nguyên gốc. Đọc lại Invoices và InvoiceItems bằng bộ đọc có phiên bản. Không ghi đè tệp cũ. |
| `.mtl-inbox-{AccountKey}.json` | Tập hash nhận của từng hộp thư. AccountKey thường là email viết thường đã trim. Tên không phù hợp hoặc dài dùng `inbox-` cộng 24 ký tự đầu của SHA-256. | Nối qua bảng ánh xạ đã duyệt. Một hash có thể ở nhiều hộp thư, chỉ mục không cho biết số lần nhận. Mất ánh xạ, chỉ mục lỗi hay hash thiếu tệp phải được ghi ngoại lệ. |
| `.mtl-index.json` | Từ hash URL tới Saved[] với đường dẫn và hash XML. Có thể dùng chung giữa các hộp thư cũ. | Chỉ là dấu vết bổ sung. Không suy chủ sở hữu từ cache hoặc tải lại URL khi nhập. |
| `.mtl-excel.json`, `.mtl-excel-{AccountKey}.json` | So sánh DataHash, FileHash, Rows, số dòng thực, tổng và tệp tương ứng. | Gắn cờ Excel chỉnh tay hoặc không còn chỉ mục. Giữ bản cũ và `Sao lưu Excel/`. Không tự sửa tệp để làm khớp. |
| `Hóa đơn.xlsx`, `Hóa đơn - ….xlsx`, bản xuất theo lọc | Bảng tổng lấy từ kho, bảng riêng dựa trên membership, bản lọc lấy từ snapshot. Bản người dùng tải xuống có thể ở ngoài volume. | Dùng làm bằng chứng đối chiếu. Tệp tổng có thể bao gồm cả XML vô chủ. Không dùng file tổng trả thay yêu cầu của một công ty. Không tái tạo XML từ Excel. |
| `/keys`, `.local/web_password`, `.env` và override Compose | Phục hồi khóa, cấu hình khởi động, phiên bản image, quyền tệp. Máy chủ có thể có cấu hình mạng khác kho Git. | Cất bản sao mã hóa ngoài repo. Vô hiệu cơ chế đăng nhập chung và cookie cũ sau chuyển đổi, giữ khả năng giải mã Vault. |
| Windows 1.5 | Kho do người dùng chọn, chỉ mục, workbook, bản sao thủ công và `%LOCALAPPDATA%\MTLInvoice\settings.json`. Thunderbird có thể còn thư không tồn tại trên IMAP. | Xem như nguồn riêng khi có yêu cầu nhập. Sao lưu riêng, ưu tiên đối chiếu hash và nguồn. Không cho WPF ghi đồng thời vào kho Web. |

### Xử lý trước khi cộng tiền

1. SA duyệt danh sách `nguồn cũ / AccountKey / hộp thư / khoảng hiệu lực / CompanyId / MST chuẩn / người duyệt / ngày duyệt`. Giữ số 0 và hậu tố chi nhánh. Đổi địa chỉ tạo bản ghi mới. Nếu không xác định được chủ sở hữu cũ thì đưa vào vùng hạn chế.
2. Lập bảng kê chỉ đọc trên bản sao. Mỗi tệp có đường dẫn tương đối, hash, số byte và kết quả đọc. Đối chiếu hai chiều giữa tệp và chỉ mục. Phát hiện cả tệp không có nguồn, chỉ mục không có tệp, sai hash, tên khác cùng byte và dữ liệu ngoài cấu trúc thư mục chuẩn. Không lấy ngày thư thay ngày lập thiếu.
3. Ghép theo nguồn đã duyệt rồi so MST mua. Nếu cùng tệp của A tới B, giữ lần nhận của A, cách ly lần nhận sai của B. Không tự chuyển B sang A. Khi có nhiều nguồn hợp lệ trong cùng công ty, giữ từng chứng cứ và tính hóa đơn một lần. Không tự bổ sung bằng chứng nhận nếu chỉ còn membership.
4. Với các SHA khác nhau, so bộ khóa MST bán, mẫu số, ký hiệu và số hóa đơn trong cùng công ty. Phân loại nghi trùng, điều chỉnh, thay thế. Giữ cả hai tệp, không tự cộng hai bản hoặc tự chọn bản mới nhất. Đưa thiếu trường bắt buộc, chỉ PDF, liên kết hoặc tệp hỏng vào hàng xử lý. Tách riêng cách ly sai MST. XML đủ thông tin đang chờ đối soát vẫn có thể xuất.
5. Đối chiếu theo hộp thư, công ty, tháng **ngày lập** và tiền tệ. Số tệp vật lý, số hash duy nhất, số lần nhận, số hóa đơn, số dòng hàng và số thư chờ là các chỉ tiêu riêng. Theo dõi số tiền thiếu trường tách khỏi 0. Không cộng chéo tiền tệ. Ghi ngoại lệ tổng XML khác H + I, chênh lệch do chiết khấu và làm tròn.

## 2. Mốc đã kiểm chứng

Bộ dữ liệu [p0-data.cjs](../integration/p0-data.cjs) dùng MST mô phỏng. A có 51 XML khác nhau, gồm 46 tương ứng mẫu và 5 tệp có cùng ngày, số, ký hiệu nhưng khác MST bán. B có một hóa đơn chi nhánh. Hộp thứ ba rỗng. Thư có hai tệp, bản chuyển tiếp và 32 thư chờ làm cho số thư khác số hóa đơn. Phiên bản Web cũ chưa có đối tượng công ty.

**Bảng trước khi mô phỏng gửi sai MST**. Các trị số dưới đây tính bằng VND, đã so với dữ liệu từng dòng của file được xuất.

| Hộp thư / nhóm dự kiến | Kỳ lập | XML riêng biệt đủ xuất | Dòng hàng | Trước thuế | Thuế | Thanh toán |
|---|---|---:|---:|---:|---:|---:|
| alpha / A | 09/2026 | 5 | 5 | 35.330.000 | 3.401.200 | 38.731.200 |
| alpha / A | 10/2026 | 14 | 14 | 68.160.000 | 5.834.800 | 73.994.800 |
| alpha / A | 11/2026 | 20 | 37 | 169.500.000 | 14.977.800 | 184.477.800 |
| alpha / A | 12/2026 | 12 | 24 | 100.910.000 | 8.951.800 | 109.861.800 |
| **Tổng A** | 09–12/2026 | **51** | **80** | **373.900.000** | **33.165.600** | **407.065.600** |
| beta / B | 10/2026 | 1 | 1 | 750.000 | 75.000 | 825.000 |
| empty / nguồn trống | Toàn kỳ | 0 | 0 | 0 | 0 | 0 |

**Các tập con của A**. Không cộng thêm vào bảng trên.

| Ca | Hóa đơn | Hàng | Trước thuế | Thuế | Thanh toán |
|---|---:|---:|---:|---:|---:|
| HTML trang 2 và Web theo ký hiệu `1C26T` | 46 | 75 | 338.570.000 | 29.764.400 | 368.334.400 |
| HTML “Cần bổ sung” và Web theo ký hiệu `1C26TBL` | 5 | 8 | 87.490.000 | 7.660.800 | 95.150.800 |
| Khớp một mã hàng của hóa đơn `0069910`, giữ cả hai dòng | 1 | 2 | 2.910.000 | 232.800 | 3.142.800 |

- Web chưa có trạng thái đối soát. Ký hiệu chỉ giúp chọn đúng tập thử trong bộ dữ liệu này. Trong HTML, bộ đếm theo trạng thái là 14 chờ, 27 đã đối soát, 5 cần bổ sung. Thư chờ không tính vào Excel. Xuất riêng thẻ thư chờ qua API trả 400.
- [p0-excel.py](../integration/p0-excel.py) mở trực tiếp 9 gói XLSX của Web. Các tệp `all`, `inbox`, `browser`, `concurrent`, `history` đều chứa 51 hóa đơn và 80 dòng. Các tệp còn lại là `demo`, `subset`, `product` và `branch`. Sau đổi UIDVALIDITY, A còn 50 hóa đơn trong snapshot, lịch sử vẫn 51. B nhận nhầm một XML của A và kết quả tìm theo B có chứa XML này. Dòng quan sát `OBS` chỉ báo hiện trạng, phép thử không yêu cầu duy trì sai lệch.
- So tên hai sheet, A6–J6 và A4–J4 với [mẫu gốc](../app/InvoiceTemplate.xlsx), dữ liệu từ dòng 7 và 5, ngày tăng dần và các khóa phụ, giá trị từng ô, số 0 đầu, chuỗi bắt đầu bằng `=`, công thức và giá trị tính sẵn C4/F4/H4/J4, tổng G/I cuối sheet hàng hóa. SHA-256 của mẫu tại P0 là `86458B0108AF552A509496A60762DE07419007EB0C26E9855B0715891C98A27C`.
- So thêm hai tệp HTML với Web theo thứ tự từng dòng, số, ký hiệu, ngày, MST, tiền, số thứ tự hàng, số lượng, đơn giá, thành tiền và thuế suất. Tên hàng, mã hàng, tên doanh nghiệp và cách đặt tiêu đề của bản mô phỏng có khác. Chỉ dùng bộ xuất thật để nghiệm thu cấu trúc.
- [PreservationCases.cs](../tests/PreservationCases.cs) dùng một kho USD riêng để thử số âm và lệch tổng. Chưa có cơ chế tách ngoại tệ tự động trong ứng dụng. Khi chỉ mục hỏng, workbook cũ được giữ. Khi thiếu XML, lịch sử hash còn, workbook cũ có thể chuyển vào thư mục sao lưu. Khôi phục tệp gốc giúp lập lại bảng từ chỉ mục.

## 3. Sao lưu, khôi phục và chuyển đổi dự kiến

**P0 đã thử** trên hai dự án Compose có tên duy nhất, không công bố cổng. Khi lịch tắt và lượt quét đã kết thúc, dừng Web thử. [p0-volumes.sh](../integration/p0-volumes.sh) lập danh sách hash, nén `/data` và `/keys`, xác nhận gói và khôi phục vào volume trống. Cả 69 tệp khớp. Đối chiếu riêng mật khẩu Web giả. Trước khi cho quét, đăng nhập, mở được cấu hình 3 hộp, snapshot, tổng và XML gốc. Mô phỏng lỗi B sau phục hồi vẫn đọc được journal. Việc này kiểm chứng định dạng và giải mã trên môi trường thử, chưa kiểm chứng trực tiếp toàn bộ hai script Ubuntu.

**Trước P1 và P2** thực hiện diễn tập với dữ liệu giả. Khi được phép chuyển máy thật sau này, lặp lại với bản sao đã được bảo vệ.

1. Chốt mốc UTC, commit, image ID, phiên bản mẫu, tên project, tên volume, cấu hình Compose và override. Cất riêng `.env`, gói triển khai và cấu hình proxy. Tắt tự động, chờ `busy=false`, ngừng tác vụ ghi. Dùng [backup.sh](../deploy/backup.sh) khi Web đang chạy, chọn `--keep-stopped` nếu cần duy trì mốc đóng ghi. Script mặc định khởi động lại. Giữ `volumes.tar.gz`, `web_password`, `SHA256SUMS` đồng bộ, quyền đọc hạn chế và bản sao mã hóa ở vị trí tách biệt.
2. Từ P1, bổ sung sao lưu PostgreSQL bằng `pg_dump` dạng custom cùng mốc ngừng ghi, phiên bản schema, thông tin cần thiết để tái lập vai trò và quyền. Đưa cả bản DB, XML, khóa, cấu hình và manifest vào cùng bộ kiểm tra. Thử `pg_restore` vào DB trống. Chưa dùng script cập nhật cũ cho migration DB.
3. Chọn máy hoặc dự án cô lập, volume trống, tên và cổng riêng. Chặn kết nối tới IMAP, SMTP và nhà cung cấp thật **trước khi khởi động**. Xác minh nguồn gói tin cậy và SHA-256. Dùng [restore.sh](../deploy/restore.sh) cho bản cũ ở thư mục cài mới, vì script sẽ tự bật Web. Đối chiếu lại mọi hash, quyền đọc khóa, Vault, lịch tắt và workbook. Không thử chồng lên kho đang hoạt động.
4. P2 chỉ đọc bản sao để chạy thử. Tạo báo cáo theo khóa ở mục 1. Mỗi dòng có cột cũ, mới, chênh lệch, lý do, danh sách hash liên quan, người duyệt và thời điểm. Lưu riêng số tệp không có nguồn, sai MST, thiếu XML, trùng nội dung, nghi trùng nghiệp vụ, ngoại tệ và chưa đọc đủ. Chỉ số chưa có dữ liệu ghi “chưa đối chiếu”.
5. Nhập bản thử có điểm tiếp tục khi ngắt, chạy lại cùng nguồn hai lần và so số tài liệu, số lần nhận, hóa đơn, dòng hàng, hash và tổng tiền. Không tăng khi lặp lại. Đổi hộp thư không làm đổi chủ quá khứ. Thử một công ty trước khi mở rộng. Dừng nếu có truy cập ngoài phạm vi, lỗi khóa, sai hash hoặc chênh lệch chưa giải trình.

## 4. Quay lui khi đã phát sinh dữ liệu mới

1. Đóng quyền truy cập người dùng, dừng ghi, lịch, hàng đợi và tác vụ xuất. Sao lưu riêng phần phát sinh sau mốc đóng ghi, gồm XML, DB, lịch sử quyền, nhật ký và quyết định đối soát.
2. Phục hồi **toàn bộ cùng một mốc** vào môi trường riêng chỉ quản trị viên truy cập. Đối chiếu bản mã, schema, volume, khóa, secret, cấu hình và hash trước khi dùng. Nhãn image của `update.sh` chỉ đổi mã chạy. Schema thay đổi cần khôi phục cả dữ liệu tương ứng.
3. Thu hồi phiên có nguy cơ còn hiệu lực. Nếu trở lại phiên bản một mật khẩu, giới hạn truy cập cho quản trị viên và đổi mật khẩu sau khi kiểm tra khôi phục. Không cấp lại quyền dùng chung cho nhân viên.
4. Ghép phần phát sinh bằng chứng cứ nguồn và hash, kiểm tra lại quyền, số lượng, tiền theo kỳ và Excel hai sheet. Chỉ mở lại lịch và truy cập sau khi đã giải trình sai khác, giữ cả hai bản sao để kiểm toán.
