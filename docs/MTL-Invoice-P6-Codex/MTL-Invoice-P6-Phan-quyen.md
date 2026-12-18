# MTL Invoice · Quản trị toàn hệ thống

**Đề xuất P6 để giao Codex · 18/12/2026**  
Mốc đọc [codex/p5-acceptance · 250ac4a](https://github.com/quangthai87vn/MTL-Invoice/tree/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62), mới hơn [main · 2000886](https://github.com/quangthai87vn/MTL-Invoice/tree/2000886a54da0d040197113eae3b0d5c61a04c01) một commit tại thời điểm kiểm tra. P6 là tên đề xuất cho đợt tiếp theo. Đây là tài liệu giao việc và mẫu giao diện, chưa phải thay đổi đã đưa lên máy chủ.

## 1. Quyết định nghiệp vụ đã chốt

**Admin có quyền quản trị toàn hệ thống.** Admin B thấy và được quản trị mọi công ty do Admin A hoặc Super Admin tạo, kể cả công ty tạo sau này. Admin được tạo, khóa, mở khóa, thu hồi phiên và hạ quyền Admin khác. Super Admin có toàn quyền và được bảo vệ trước mọi thao tác quản trị tài khoản từ cấp dưới. Cả hai cấp dùng cùng giao diện.

Một công ty có thể do Minh Anh tạo, Quang Huy cấu hình hộp thư, Thu Hà đối soát hóa đơn. Từ tài khoản Super Admin, Thái Bùi mở công ty đó, xem cả lịch sử và tiếp tục xử lý bất kỳ bước nào. Khi Minh Anh nghỉ việc, Quang Huy khóa tài khoản Minh Anh. Công ty vẫn hoạt động, lịch quét tự động vẫn chạy, phân công của Thu Hà được giữ nguyên.

| Thao tác | Super Admin | Admin | Kế toán | Chỉ xem |
|---|---|---|---|---|
| Xem công ty và hóa đơn | Tất cả | Tất cả | Được giao | Được giao |
| Đối soát, tải XML, xuất Excel | Tất cả | Tất cả | Được giao | Không |
| Tạo, cập nhật công ty và phân công nhân viên | Có | Có | Không | Không |
| Kết nối, thay hộp thư, đặt lịch, quét, thử lại | Có | Có | Không | Không |
| Xem nhật ký, kết quả quét, kho cũ, nhập lịch sử và cách ly XML | Có | Có | Không | Không |
| Tạo, khóa, mở khóa, thu hồi phiên, hạ quyền Admin khác | Có | Có | Không | Không |
| Cấp vai trò Super Admin hoặc thay đổi tài khoản Super Admin khác | Có, giữ ít nhất một người hoạt động | Không | Không | Không |

**Các biện pháp bảo vệ đề xuất**

- Admin xem hồ sơ công khai nội bộ và hoạt động của Super Admin. Chặn xóa, khóa, hạ quyền, thu hồi phiên, đổi email đăng nhập, đặt lại mật khẩu hoặc MFA của Super Admin. Chặn cả đường gián tiếp qua lời mời, cập nhật hàng loạt, sửa quyền công ty, thao tác trên tài khoản đã đổi cấp và tự nâng quyền.
- Ưu tiên vô hiệu hóa thay vì xóa vật lý để bảo toàn nhật ký. Giữ ít nhất một Super Admin có MFA hoạt động. Người dùng tự đổi mật khẩu và đăng xuất bình thường. Không cho tự hạ quyền hoặc tự khóa qua màn hình quản trị.
- Khi cấp hoặc hạ quyền, khóa, thu hồi phiên hoặc thay hộp thư, hiển thị tên đối tượng, phạm vi ảnh hưởng và yêu cầu xác thực lại. Ghi lý do và kết quả. Đề xuất cảnh báo Super Admin khi thay đổi quyền quản trị. Cảnh báo không phải bước duyệt.
- Toàn quyền quản trị cho phép xem cấu hình, trạng thái và thay bí mật. Không trả lại mật khẩu IMAP, mật khẩu đăng nhập, khóa MFA, token mời hoặc khóa mã hóa trên giao diện và nhật ký.

## 2. Cải tiến quy trình và giao diện

Dùng cùng một khung ứng dụng và bộ trang cho cả hai cấp. Bản `MTL-Invoice-Quan-tri.html` là mô phỏng ngoại tuyến các thao tác thay đổi. Các màn hình nghiệp vụ khác trên nhánh P5 vẫn phải được giữ, kể cả khi không có trong bản mô phỏng.

| Màn hình | Thay đổi |
|---|---|
| Thanh trên | Tại trang quản trị hiển thị **Toàn hệ thống**. Tại màn hình hóa đơn hiển thị tên công ty đang xử lý. Không ngầm dùng công ty đang chọn để giới hạn quyền Admin. |
| Người dùng | Gộp lối vào Tài khoản hệ thống và Người dùng. Tab Tất cả, Quản trị viên, Nhân viên, Đã khóa. Tìm theo tên và email. Gắn nhãn Super Admin, Admin hoặc Nhân viên. Hiện phạm vi, người tạo, trạng thái và thao tác. Giữ phân trang ở máy chủ. |
| Hồ sơ người dùng | Quản trị viên thấy phạm vi toàn hệ thống. Nhân viên có bảng phân công Kế toán hoặc Chỉ xem theo từng công ty. Dòng Super Admin hiện khóa “Được bảo vệ” khi Admin xem. Mở nhật ký của người đó bằng một lần bấm. |
| Thêm Admin | Nhập tên, email đăng nhập, xem cảnh báo về toàn quyền, xác thực lại và tạo lời mời một lần. Người nhận hoàn tất MFA trước khi có quyền. Không cần tạo công ty đầu tiên để tạo Admin. |
| Thêm công ty | Ba bước gồm hồ sơ và MST → kết nối hộp thư và xác nhận MST → phân công nhân viên. Có thể lưu hồ sơ ở trạng thái chờ. Admin khác có thể tiếp tục. |
| Cấu hình email | Liệt kê mọi công ty, email đang dùng, email đề xuất đổi nếu có, trạng thái, lần quét gần nhất, người kết nối. Có Thử kết nối, Quét ngay, Lịch quét, Tạm dừng, Đổi kết nối và Lịch sử. |
| Nhật ký hệ thống | Lọc người thao tác, công ty, đối tượng, khoảng ngày, kết quả. Từ hồ sơ Admin xem công ty đã tạo, kết nối đã thay, nhân viên đã phân quyền và hành động quản trị. Dùng ID ổn định khi liên kết dữ liệu. |
| Phân quyền | Bảng quyền phản ánh quyền do API cung cấp. Không làm hai trang quản trị riêng. Thêm phần giải thích khi thao tác bị chặn. |

**Phân biệt ba địa chỉ email.** Email đăng nhập nhận lời mời tài khoản. Email nhận hóa đơn là hộp thư nghiệp vụ. Email gửi thông báo thuộc dịch vụ gửi thư nếu được triển khai. Tại P5, hệ thống kết nối IMAP với hộp thư có sẵn. Tự tạo hộp thư thật trên tên miền cần API quản trị của nhà cung cấp email, là phạm vi mở rộng riêng. Không gắn nhãn “Đã tạo email” khi ứng dụng chỉ mới lưu địa chỉ dự kiến.

### Thử bản mẫu

1. Mở HTML với Admin Trần Minh Anh. Bấm **Thái Bùi** để thấy trạng thái bảo vệ. Chọn **Phạm Quang Huy → Quản lý tài khoản** để thử khóa, mở khóa hoặc hạ quyền.
2. Chọn **Công ty → Thêm công ty**. Dùng MST giả 0000000101 và địa chỉ thuộc example.org. Xác nhận MST sau khi thử kết nối. Giao việc cho nhân viên.
3. Bấm **Đổi tài khoản mẫu → Phạm Quang Huy**. Nếu tài khoản này vừa bị khóa, hãy mở khóa hoặc tải lại để thử lại từ đầu. Xem và sửa công ty do Minh Anh tạo. Đổi lịch quét.
4. Đổi sang **Thái Bùi → Nhật ký hệ thống**. Lọc thành viên và công ty vừa tạo để kiểm tra toàn bộ luồng. Đổi sang **Nguyễn Thu Hà** để kiểm tra Kế toán tại MTL và Chỉ xem tại An Phát.

Mẫu không gửi email, không nhận mật khẩu thật, không chạy MFA, không xác thực người dùng và không ghi dữ liệu lên máy chủ. Các thao tác là mô phỏng trong bộ nhớ. Tải lại trang để khôi phục ví dụ.

## 3. Những điểm phải sửa trên nhánh P5

| Mã hiện tại tại 250ac4a | Tác động và hướng xử lý |
|---|---|
| [Database.cs · 11–45](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Access/Database.cs#L11-L45) | `Person.SuperAdmin` là cờ hệ thống. `Admin` nằm trong `CompanyMember`. Thêm cấp hệ thống riêng để Admin không cần bản ghi phân công tại từng công ty. Cập nhật `NeedsMfaAsync`, kể cả Admin chưa có công ty. |
| [Accounts.cs · 36–59](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Access/Accounts.cs#L36-L59) và [130–155](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Access/Accounts.cs#L130-L155) | `/me` đang trả cờ Super Admin và danh sách công ty. Quản trị tài khoản hiện chỉ dành cho Super Admin. Lệnh `promote` hiện cấp thẳng Super Admin. Tạo thao tác riêng để cấp Admin. Không mở nguyên lệnh promote cho Admin. Kiểm tra người thực hiện, tài khoản đích và vai trò mới. |
| [Organizations.cs · 135–193](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Access/Organizations.cs#L135-L193) | `Visible` lọc theo phân công, tạo công ty hiện tự gắn quyền cho người tạo nếu không phải Super Admin. Với hai cấp toàn hệ thống, truy vấn mọi công ty và bỏ việc gắn quyền thừa. Rà soát cả mời, chấp nhận, gỡ quyền, tìm kiếm, nhật ký và danh sách người làm việc. |
| [Security.cs · 58–76](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Access/Security.cs#L58-L76) và [Program.cs · 79–99](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Program.cs#L79-L99) | Policy `Legacy` chỉ chấp nhận Super Admin, đồng thời bảo vệ cả kho chung cũ. Tách chính sách kho cũ, kết nối, quản trị người dùng và quyền với tài khoản Super Admin. Kiểm tra lại sau khi lấy khóa giao dịch, không dựa vào cờ quyền cũ của phiên. |
| [MailboxApi.cs · 44–75](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Intake/MailboxApi.cs#L44-L75) | Cả thử IMAP và nhóm quản trị đang dùng Legacy. Cho phép hai cấp và giữ kiểm tra phiếu thử 5 phút gắn với người, công ty, địa chỉ, MST và hộp thư cũ. Người khác tiếp tục thì thử lại. Xác nhận lại quyền sau khi đổi cấp. |
| [IntakeWorker.cs · 51–60](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Intake/IntakeWorker.cs#L51-L60) | Tiến trình nền hủy quét thủ công nếu người yêu cầu không có cờ Super Admin. Kiểm tra quyền quản trị có hiệu lực khi lấy việc. Hủy việc thủ công chưa chạy nếu đã mất quyền. Tác vụ tự động vẫn theo cấu hình hộp thư. |
| [Tasks.cs · 75–145](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Books/Tasks.cs#L75-L145) và [Exports.cs · 14–35](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/Books/Exports.cs#L14-L35) | Sửa quyền thử lại, phân công, số cách ly, xuất và tải Excel. Quy trình xuất đang tra phiên bản phân công nếu không phải Super Admin. Cấp hệ thống phải xuất được khi không có CompanyMember. Kiểm tra lại quyền trước khi công bố và khi tải. Giữ tệp tạm theo người tạo tác vụ, người khác có thể tạo báo cáo của chính họ. |
| [access.js · 127–142](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/wwwroot/access.js#L127-L142) và [workspace.js · 68–81](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/web/wwwroot/workspace.js#L68-L81) | Menu và bảng quyền đang gắn trực tiếp vào cờ Super Admin hoặc thứ tự vai trò. Đồng bộ `access.js`, `workspace.js`, `intake.js`, `books.js` và CSS theo quyền trả về từ máy chủ. Không đặt giả `me.superAdmin=true`. |

## 4. Thiết kế dữ liệu và chuyển đổi

- Đề xuất `Person.SystemRole` với giá trị `SuperAdmin`, `Admin` hoặc `None`. Chuyển cờ Super Admin cũ sang vai trò mới bằng migration có kiểm tra. Chỉ có một nguồn quyết định quyền sau chuyển đổi. Tách `CompanyMember` cho Kế toán, Chỉ xem và quyền cũ trong thời gian tương thích. Ưu tiên vai trò hệ thống trước phân công cục bộ.
- Thêm `CreatedByUserId`, `CreatedAt`, `UpdatedByUserId`, `UpdatedAt` phù hợp cho công ty và hộp thư. Ghi nhận người tạo tài khoản hoặc người mời. Dữ liệu cũ thiếu bằng chứng thì ghi “Chưa xác định”. Các trường này phục vụ truy vết, không phải điều kiện lọc quyền.
- Khi hạ Admin, hiển thị các phân công định giữ, yêu cầu chọn lại rõ ràng và bỏ các quyền Admin công ty cũ. Cho phép trạng thái nhân viên chưa phân công. Thu hồi phiên, lời mời đặc quyền chưa dùng và quyền tải chưa hoàn tất. Không hồi sinh quyền cũ ngoài ý muốn.
- Dùng kiểm soát phiên bản khi hai Admin cùng sửa. Nếu có thay đổi, trả xung đột, tải lại dữ liệu và yêu cầu xác nhận. Khi hai Admin đồng thời khóa nhau, giao dịch đi sau phải kiểm tra lại người thao tác sau khi lấy khóa.
- Việc chuyển Admin cũ là thay đổi phạm vi dữ liệu. Xuất danh sách xem trước gồm người, công ty cũ và phạm vi mới. Không âm thầm biến mọi tài khoản từng mang chữ Admin thành quản trị viên toàn hệ thống. Cung cấp lệnh chuyển theo danh sách ID được xác nhận. Các tài khoản cũ chưa chuyển giữ nguyên phạm vi cũ trong giai đoạn tương thích. Sau chuyển, không tạo thêm Admin kiểu cũ.
- Sao lưu đồng bộ PostgreSQL, kho XML, Excel, cấu hình và khóa. Thử chuyển đổi hai lần trên bản sao giả lập, so mã băm, số lượng tài khoản, hóa đơn và phân công, kiểm tra quay lui. Không sửa máy chủ thật hoặc chạy migration thật như một phần viết mã.

**Kho chung cũ.** [Báo cáo P5](https://github.com/quangthai87vn/MTL-Invoice/blob/250ac4a5f2ce68b8535f4c37a34c5f92bcccda62/docs/P5.md#L3-L11) ghi nhận kho chung có trường hợp hiện XML sai MST khi lọc theo hộp thư. Bảo toàn quyền quản trị kho cho hai cấp bằng chính sách riêng được kiểm thử. Hiển thị rõ “Kho cũ · Theo hộp thư”, tách khỏi sổ công ty, không tự nhập chứng từ sai MST hoặc chạy đồng thời hai lịch trên cùng hộp thư. Không mở kho cũ cho nhân viên.

## 5. Kiểm thử bắt buộc

| Ca thử | Kết quả mong đợi |
|---|---|
| Super Admin mời Admin A khi chưa có công ty | A kích hoạt MFA, thấy đủ chức năng, tạo công ty đầu tiên |
| A tạo công ty, B không có dòng CompanyMember | B vẫn thấy, sửa, kết nối, quét, tải XML và xuất Excel. Super Admin thấy người thao tác và kết quả |
| A thử IMAP, B tiếp tục thiết lập | B kiểm tra lại kết nối bằng phiên của mình. Không tái sử dụng phiếu xác nhận của A |
| A tạo, khóa, mở khóa, hạ B | Thành công với B là Admin. Phiên B cũ không còn đặc quyền. Phải cấp lại quyền công ty rõ ràng khi hạ B |
| A sửa tài khoản Super Admin hoặc cấp Super Admin | Bị từ chối trên API, dù giao diện cũ đang mở. Không thay đổi tài khoản hoặc phiên của Super Admin. Ghi nhật ký từ chối |
| B bị nâng lên Super Admin khi A đang mở màn hình khóa B | Kiểm tra lại đối tượng trong giao dịch, từ chối yêu cầu cũ |
| A bị hạ trước lúc worker chạy, hoặc giữa lúc xuất Excel | Tác vụ đặc quyền chưa chạy bị hủy, không phát hành file cho phiên mất quyền. Lịch tự động của công ty vẫn hoạt động |
| Nhân viên thuộc công ty X mở công ty Y hoặc khu quản trị | Không có dữ liệu Y trong nội dung, gợi ý, tổng tiền, API, nhật ký và tệp tải |
| Hai cấp quản trị dùng cùng dữ liệu | So sánh ảnh trang công ty, email, người dùng, nhật ký, hóa đơn trên desktop và điện thoại. Khác biệt đúng ở quyền đối với Super Admin |
| Hồi quy Excel và dữ liệu | Đối chiếu mẫu gốc, hai sheet, ngày, số 0 đầu, công thức, tệp theo hộp thư và toàn bộ kết quả lọc qua mọi trang |

Mở rộng `integration/p1-check.cjs`, `p2-check.cjs`, `p3-check.cjs`, `p4-browser.cjs` và `p5-drill.cjs`. Tách dữ liệu thử cho Admin hệ thống mới và quyền công ty cũ. P4 hiện có các ca giả định Admin chỉ thấy một công ty, không có menu hộp thư. Không xóa các kiểm thử từ chối quyền của nhân viên.

## 6. Prompt giao Codex

```text
Hãy triển khai P6 theo tài liệu này trong quangthai87vn/MTL-Invoice. Kiểm tra nhánh hiện tại chứa đầy đủ P5 từ commit 250ac4a hoặc bản mới hơn tương đương. Nếu main còn là bản P0, tạo nhánh làm việc từ codex/p5-acceptance. Không ghi đè thay đổi sẵn có. Đọc tài liệu P5 và xem MTL-Invoice-Quan-tri.html để đối chiếu các màn hình thay đổi.

Quyết định mới thay thế hạn chế trước đây “chỉ Super Admin cấu hình email”. Super Admin và Admin dùng chung giao diện, quản trị toàn bộ các công ty, email, lịch đồng bộ, kho và người dùng. Admin được tạo, khóa, mở khóa và hạ quyền Admin khác. Bảo vệ toàn bộ thao tác nhắm vào Super Admin và việc cấp vai trò Super Admin. Kế toán và Chỉ xem giữ phạm vi từng công ty.

Tự triển khai từ mô hình dữ liệu, chính sách quyền, API, tác vụ nền, Excel, UI đến test. Không chỉ sửa menu. Dùng lại tính năng P5, không chép tài khoản mẫu, chức năng đổi tài khoản demo hoặc bộ xuất Excel giả. Bảo toàn dữ liệu, không tự nâng quyền tài khoản cũ trên máy chủ thật. Chỉ kiểm thử với dữ liệu giả và môi trường cô lập. Không tự triển khai production.

Chạy các ca mục 5. Báo cáo file đã sửa, kiểm thử thực chạy, ảnh đối chiếu, rủi ro còn lại, cách chuyển đổi Admin cũ, sao lưu và khôi phục. Không báo đạt nếu chưa có bằng chứng.
```

Tham khảo [OWASP Authorization](https://cheatsheetseries.owasp.org/cheatsheets/Authorization_Cheat_Sheet.html), [Authentication](https://cheatsheetseries.owasp.org/cheatsheets/Authentication_Cheat_Sheet.html) và [Logging](https://cheatsheetseries.owasp.org/cheatsheets/Logging_Cheat_Sheet.html).

