# MTL Invoice Web trên Docker

Bản Web đọc trực tiếp **INBOX qua IMAP và TLS cổng 993**. Một tiến trình chạy nền trên máy có Docker sẽ lưu XML và tạo Excel. Bạn có thể đóng trình duyệt và Thunderbird. Khi máy ngủ, tắt hoặc Docker dừng, tiến trình cũng dừng. Máy chủ Ubuntu chạy liên tục phù hợp cho việc đồng bộ cả ngày.

Bản Web và bản Windows dùng chung cách đọc XML và xuất Excel. Mỗi bản có kho dữ liệu riêng. Gói triển khai chỉ có mã nguồn, tệp mẫu trống và cấu hình để dựng image. Khi chuyển máy, chọn cài mới rồi quét lại thư còn trên IMAP, hoặc khôi phục bản sao lưu Docker ở mục 6. Thư chỉ còn trên máy chạy Thunderbird cần được giữ lại cùng kho XML cũ.

## 1. Dùng thử trên máy Windows

Mở [MTL Invoice Web](http://127.0.0.1:5188) khi Docker Desktop đang chạy ở chế độ Linux containers. Trong thư mục dự án, mở mật khẩu lần đầu bằng PowerShell.

```powershell
notepad.exe .local\web_password
```

Nếu cài mới trên máy Windows khác, chạy `.\deploy\start.ps1` trước. Script tạo mật khẩu ngẫu nhiên nếu chưa có, dựng image rồi khởi động dịch vụ. Lưu mật khẩu vào trình quản lý mật khẩu. Không gửi tệp này qua chat hoặc đưa lên Git.

**Kết nối nhiều hộp thư**

1. Đăng nhập bằng mật khẩu Web. Vào **Cấu hình**. Để nhập nhiều tài khoản liên tiếp, tạm bỏ chọn **Tự quét khi chạy nền** rồi bấm **Lưu lịch quét**. Khi một lượt quét đang chạy, ứng dụng sẽ yêu cầu đợi đến lúc hoàn tất mới đổi cấu hình.
2. Tại **Thêm hộp thư IMAP**, nhập địa chỉ nhận, tên máy chủ IMAP do đơn vị quản lý email cung cấp và mật khẩu ứng dụng của tài khoản đó. Tên máy chủ nên trùng tên trong chứng chỉ TLS, ví dụ `imap.example.org`. Không nhập `https://` hay đường dẫn. Để trống tên đăng nhập nếu dùng cả địa chỉ email. Chọn **Lưu hộp thư** và lặp lại cho từng địa chỉ.
3. Chọn ngày bắt đầu, mặc định **01/01/2026**. Đây là mốc quét thư. Muốn tra theo ngày hóa đơn trong XML, dùng **Bộ lọc** trên màn hình chính.
4. Ở **Tra cứu qua liên kết**, mặc định chỉ xử lý tệp XML hoặc ZIP đính kèm. Để tải các thư có nút **Tra cứu** như trên MISA, chọn **Chỉ thêm MISA meInvoice**. Chế độ **Cả 6 nhà cung cấp** còn hỗ trợ Bkav, Mắt Bão, EasyInvoice, eHoaDonDienTu và VNPT. Chỉ bật các nguồn bạn cho phép vì trang tra cứu sẽ nhận tham số trong liên kết như mã tra cứu và địa chỉ nhận.
5. Bật lại **Tự quét khi chạy nền**, chọn khoảng cách giữa hai lượt từ 1 đến 1.440 phút, mặc định 5 phút. Bấm **Lưu lịch quét**. Hệ thống bắt đầu quét, sau đó tính thời gian chờ từ khi mỗi lượt kết thúc. Ở chế độ thủ công, bấm **Quét ngay**. Kiểm tra lỗi theo từng hộp thư.
6. Khi đổi mật khẩu email, chọn **Sửa** và nhập lại mật khẩu. **Tạm dừng** ngưng đọc thêm thư của tài khoản đó. Tệp đã lưu vẫn được giữ lại.

Ứng dụng dùng [IMAP chỉ đọc của MailKit](https://mimekit.net/docs/html/T_MailKit_FolderAccess.htm), yêu cầu chứng chỉ TLS hợp lệ và dùng tên đăng nhập cùng mật khẩu. Không hỗ trợ OAuth2, POP3 hay quét thư mục con. Nếu tổ chức bắt buộc OAuth2 hoặc chặn IMAP, cần bổ sung phương thức đăng nhập phù hợp trước khi sử dụng. Không hạ mức bảo mật của máy chủ thư.

Lần đầu có thể mất thời gian vì ứng dụng đọc nội dung thư thuộc phạm vi quét. Các lượt sau đối chiếu UID, tải thư mới hoặc có XML đính kèm bị thiếu. Thay đổi mốc ngày, tài khoản hoặc UIDVALIDITY có thể làm hệ thống đọc lại thư. Nếu IMAP tạm lỗi, giao diện báo rõ khi đang dùng dữ liệu đã lưu.

## 2. Lấy XML và Excel

- Chọn **Email nguồn** để xem theo hộp thư nhận. Bấm **Excel riêng** để tải tệp `Hóa đơn - tên-hộp-thư.xlsx`. Mỗi tệp gồm **Hóa đơn** và **Hàng hóa**, sắp xếp ngày lập tăng dần. Hộp thư quét thành công nhưng chưa có hóa đơn vẫn có tệp riêng với tiêu đề.
- **Tất cả hộp thư → Excel tổng hợp** tải bảng chung. Nếu cùng một XML được gửi tới nhiều hộp thư, từng tệp riêng có hóa đơn đó và bảng chung chỉ ghi một lần theo nội dung XML.
- Danh sách trên Web ưu tiên kết quả mới nhất của lượt quét. Nhấn tên người bán để xem các dòng hàng, hoặc **XML** để tải nguyên bản. Xem **Cần kiểm tra** nếu thiếu XML, liên kết hết hạn, yêu cầu CAPTCHA hoặc trang tra cứu thay đổi.
- **Bộ lọc** hỗ trợ ngày lập, nhà cung cấp XML, người bán, người mua, mã số thuế, số hóa đơn, ký hiệu, mặt hàng, thuế suất và khoảng tiền. **Xuất Excel theo lọc** tạo bản tải riêng từ toàn bộ kết quả phù hợp. Các bảng Excel tự động vẫn phản ánh kho tích lũy, kể cả XML từ các lượt cũ.
- Giới hạn xử lý là 48 MiB mỗi thư, 32 MiB mỗi gói và 16 MiB mỗi XML. Tệp hợp lệ nhưng thiếu trường dữ liệu cho mẫu Excel có thể được lưu XML mà chưa vào bảng. Việc nhận diện cấu trúc hóa đơn không xác thực chữ ký số hoặc tình trạng pháp lý.

## 3. Cài mới trên Ubuntu x86-64

Cần Docker Engine kèm Docker Compose có hỗ trợ `--wait`, OpenSSL, tar, sha256sum và tài khoản được cấp quyền Docker. Máy cần kết nối ra ngoài tới MCR, NuGet khi dựng image, DNS, IMAP TLS 993 và HTTPS 443 khi bật tra cứu. Gói hiện tại dựng cho Linux x86-64. Để tránh ghi đồng thời lên cùng kho, chỉ chạy một phiên bản dịch vụ cho mỗi bộ volume.

Chọn **một** trong hai cách lấy mã nguồn dưới đây. Cách A thuận tiện khi muốn cập nhật trực tiếp từ GitHub. Cách B phù hợp khi máy chủ không dùng Git. Thay `user@server` bằng tài khoản và địa chỉ SSH của máy chủ.

### A. Cài từ GitHub

Đăng nhập máy chủ bằng `ssh user@server`. Chạy các lệnh sau trong phiên SSH. Nếu cần bổ sung Git, curl hoặc OpenSSL, quản trị viên có thể dùng `sudo apt update && sudo apt install -y git curl openssl`.

```sh
set -e
docker compose version
git clone --branch main https://github.com/quangthai87vn/MTL-Invoice.git "$HOME/mtl-invoice"
cd "$HOME/mtl-invoice"
chmod 700 .
git log -1 --oneline
sh deploy/start.sh
```

Nếu đã cài bằng Git, dùng [quy trình cập nhật](#cap-nhat) ở mục 5. Sau khi cài mới, chuyển tới [kiểm tra dịch vụ](#kiem-tra-web).

### B. Cài bằng tệp nén

Từ thư mục dự án trên Windows, tạo gói bằng `.\deploy\package.ps1`. Gửi gói cùng tệp đối chiếu SHA-256.

```powershell
scp .\MTL-Invoice-Web-Docker.tar.gz .\MTL-Invoice-Web-Docker.tar.gz.sha256 user@server:
ssh user@server
```

Trong phiên SSH, kiểm tra gói và cài vào thư mục riêng.

```sh
set -e
cd "$HOME"
docker compose version
sha256sum -c MTL-Invoice-Web-Docker.tar.gz.sha256
mkdir -p -m 700 mtl-invoice
cd mtl-invoice
tar -xzf ../MTL-Invoice-Web-Docker.tar.gz
sh deploy/start.sh
```

<a id="kiem-tra-web"></a>

### Kiểm tra dịch vụ và thiết lập tài khoản

Trong thư mục cài đặt trên Ubuntu, chạy các lệnh sau cho cả hai cách cài.

```sh
docker compose ps
curl -fsS http://127.0.0.1:5188/healthz
docker compose exec -T web dotnet MTLInvoice.Web.dll --check-browser
```

Khi Web báo `healthy`, xem mật khẩu trên phiên SSH riêng bằng `cat .local/web_password`. Máy chủ tạo mật khẩu riêng lần đầu. Lệnh kiểm tra Chromium kết thúc với mã 0 khi mở trình duyệt thành công, không yêu cầu đưa mã tra cứu thật vào dòng lệnh.

Để điền sẵn địa chỉ mà không đưa mật khẩu vào biến môi trường, có thể thêm hai dòng sau vào `.env` trong thư mục cài đặt. Thay các giá trị ví dụ, chạy `docker compose up -d --wait` rồi vào **Cấu hình → Kết nối**. Chỉ tài khoản đã nhập mật khẩu và bấm **Lưu hộp thư** mới được quét. Tên máy chủ và địa chỉ trong `.env` có thể xem được qua cấu hình Docker.

```dotenv
MTL_IMAP_HOST=imap.example.org
MTL_IMAP_ACCOUNTS=admin@example.org,info@example.org,team@example.org
```

<a id="truy-cap"></a>

### Mở Web từ xa

Mặc định chỉ máy đang chạy Docker truy cập được cổng 5188. Từ Windows, mở thêm một cửa sổ PowerShell và giữ phiên SSH này trong lúc làm việc.

```powershell
ssh -N -L 5189:127.0.0.1:5188 user@server
```

Mở [bản máy chủ qua đường hầm SSH](http://127.0.0.1:5189). Cổng 5189 ở máy cá nhân giúp phân biệt với bản thử cục bộ 5188. **Cookie trình duyệt dùng chung giữa các cổng cùng tên miền**, nên dùng hồ sơ trình duyệt riêng hoặc cửa sổ riêng tư cho một trong hai bản nếu đăng nhập đồng thời. Đóng SSH chỉ ngắt truy cập từ xa. Ứng dụng vẫn chạy nền với chính sách khởi động lại `unless-stopped`.

Nếu cần dùng chung qua tên miền, đặt reverse proxy HTTPS trên máy chủ, chuyển yêu cầu tới `127.0.0.1:5188` và giới hạn truy cập bằng mạng nội bộ hoặc VPN. Thêm dòng `MTL_SECURE_COOKIE=true` trong `.env` rồi chạy `docker compose up -d --wait`. Khi đó chỉ đăng nhập qua HTTPS. Đổi cổng lắng nghe cục bộ bằng `MTL_PORT=5190` trong cùng tệp và sửa lệnh tunnel cho khớp. Không mở cổng HTTP trực tiếp ra Internet. Hiện có **một quyền quản trị chung**, xem được toàn bộ hộp thư và hóa đơn.

## 4. Dữ liệu và bảo mật

| Vị trí | Nội dung cần giữ |
| --- | --- |
| Volume `mtl-invoice_data` tại `/data` | XML theo năm và tháng, Excel, chỉ mục trong `invoices/`, cấu hình IMAP, bộ nhớ đệm và kết quả quét gần nhất |
| Volume `mtl-invoice_keys` tại `/keys` | Khóa ASP.NET Core Data Protection để giải mã cấu hình và bộ nhớ đệm |
| `.local/web_password` | Mật khẩu quản trị riêng của máy, cấp vào container bằng [Docker Compose secrets](https://docs.docker.com/compose/how-tos/use-secrets/) |
| `.env` nếu có | Cổng, chế độ cookie, tùy chọn phiên bản image, cần lưu riêng khi đổi máy |

Cấu hình chứa mật khẩu IMAP và dữ liệu đệm được mã hóa bằng khóa trong volume thứ hai. XML, Excel, khóa và mật khẩu Web trên đĩa cần được bảo vệ bằng quyền hệ điều hành, mã hóa ổ đĩa và bản sao lưu. Ai có quyền đọc cả hai volume có thể giải mã cấu hình. Chỉ cấp quyền Docker cho quản trị viên tin cậy. Trên Linux, thư mục `.local` đặt quyền 700 và tệp bí mật chỉ cho đọc để tài khoản không phải root trong container dùng được.

Để đổi mật khẩu Web trên Ubuntu, thực hiện trong thư mục cài đặt. Các phiên cũ mất hiệu lực sau khi tạo lại container.

```sh
(umask 077 && openssl rand -base64 30 > .local/web_password.new) &&
chmod 444 .local/web_password.new &&
mv .local/web_password.new .local/web_password &&
docker compose up -d --no-build --force-recreate --wait web
```

<a id="cap-nhat"></a>

## 5. Cập nhật và quay lại bản trước

Đăng nhập SSH vào đúng tài khoản đã cài. Giữ nguyên thư mục, tên dự án Compose, `.local` và `.env`. Chọn lúc hệ thống đã quét xong để giảm gián đoạn. Dùng đúng cách A hoặc B đã chọn khi cài lần đầu.

### A. Cập nhật từ GitHub

Kiểm tra `git status --short --branch` trong thư mục cài đặt. Nếu có sửa đổi mã nguồn riêng trên máy chủ, lưu và đối chiếu các thay đổi trước khi cập nhật. Các tệp cấu hình riêng, mật khẩu và bản sao lưu đã được loại khỏi Git.

```sh
set -e
cd "$HOME/mtl-invoice"
git log -1 --oneline
git pull --ff-only origin main
git log -1 --oneline
sh deploy/update.sh
```

Ghi lại hai mã commit trước và sau cập nhật. Nếu `git pull` báo xung đột hoặc nhánh phân kỳ, dừng tại đó để đối chiếu lịch sử. Khi lệnh tải mã nguồn thất bại, Web đang chạy vẫn giữ nguyên. Chuyển tới [kiểm tra sau cập nhật](#sau-cap-nhat) khi script hoàn tất.

### B. Cập nhật từ tệp nén

Tạo gói mới từ mã nguồn đã kiểm tra, dùng lại lệnh `scp` ở mục 3.

```sh
set -e
cd "$HOME"
sha256sum -c MTL-Invoice-Web-Docker.tar.gz.sha256
cd mtl-invoice
tar -xzf ../MTL-Invoice-Web-Docker.tar.gz
sh deploy/update.sh
```

<a id="sau-cap-nhat"></a>

### Kiểm tra sau cập nhật và quay lui

```sh
docker compose ps
curl -fsS http://127.0.0.1:5188/healthz
```

Script gắn nhãn `rollback-...` vào image đang chạy, dựng image mới khi Web cũ vẫn hoạt động, dừng Web trong lúc sao lưu và khởi động lại. Nếu bước khởi động mới không đạt kiểm tra sức khỏe, script thử chạy lại image cũ. Khi thành công, lưu lệnh quay lui mà script in ra. Kiểm tra đăng nhập, lượt quét gần nhất, số hóa đơn và hai sheet của một tệp Excel trước khi xóa bất kỳ bản sao nào.

```sh
docker image ls mtl-invoice-web
# Thay phần sau dấu bằng bằng nhãn rollback thực tế.
MTL_TAG=rollback-YYYYMMDD-HHMMSS docker compose up -d --no-build --wait web
```

Lệnh trên quay lại mã chạy, giữ dữ liệu tại thời điểm hiện tại. Nếu bản cập nhật thay đổi cấu trúc dữ liệu, hãy giữ cả gói nguồn cũ và dùng quy trình khôi phục ở mục 6 trên một máy hoặc dự án mới. Tránh chạy `docker compose down -v` hoặc dọn các volume này. Bản triển khai từ tệp nén không cần Git trên máy chủ.

## 6. Sao lưu và khôi phục

Trong thư mục cài đặt, khi dịch vụ đang chạy, thực hiện `sh deploy/backup.sh`. Script dừng Web, lưu hai volume cùng mật khẩu quản trị trong thư mục `backups/NGÀY-GIỜ` theo UTC, kiểm tra tệp nén rồi khởi động lại dịch vụ. Mang cả thư mục sao lưu gồm `volumes.tar.gz`, `web_password` và `SHA256SUMS` tới nơi lưu trữ có mã hóa và giới hạn quyền đọc. Giữ riêng `.env` và gói triển khai tương ứng. Không đưa thư mục sao lưu vào Git.

**Khôi phục trên máy mới** bằng cách giải nén đúng gói mã nguồn vào thư mục mới, chưa chạy `start.sh`. Đặt bản sao lưu đã tin cậy trên máy đó rồi chạy lệnh sau từ thư mục mã nguồn. Thay đường dẫn bằng tên thư mục sao lưu thực tế.

```sh
sh deploy/restore.sh /duong-dan/ban-sao-luu
docker compose ps
```

Script xác minh SHA-256, yêu cầu thư mục chưa có mật khẩu và hai volume rỗng, sau đó phục hồi dữ liệu, khóa và mật khẩu cũ. Khi thử khôi phục trên cùng máy, đặt **tên dự án và cổng riêng** trong `.env` của thư mục mới trước khi chạy, ví dụ hai dòng `COMPOSE_PROJECT_NAME=mtl-restore` và `MTL_PORT=5190`. Bản sao có thể tự quét ngay khi khởi động nếu lịch cũ đang bật. Để thử ngoại tuyến, tắt tự quét trước khi sao lưu và cô lập mạng của môi trường thử.

## 7. Kiểm tra sự cố

```sh
docker compose ps
docker compose logs --tail 80 web
docker compose restart web
docker compose exec -T web dotnet MTLInvoice.Web.dll --check-browser
```

- `healthy` cho biết máy chủ Web phản hồi. Trạng thái kết nối IMAP từng tài khoản hiển thị trong **Cấu hình**.
- Nếu TLS báo lỗi, kiểm tra tên máy chủ, chuỗi chứng chỉ, đồng hồ máy và cổng ra 993. Nếu đăng nhập thất bại, kiểm tra thông tin IMAP hoặc mật khẩu ứng dụng tại nhà cung cấp email.
- Nếu chỉ có tệp đính kèm, kiểm tra lựa chọn tra cứu và trạng thái Chromium. Khi một cổng tra cứu tạm lỗi, lượt tự động sẽ chờ đến một giờ trước khi thử lại. **Quét ngay** cho phép thử sớm hơn. CAPTCHA và liên kết hết hạn cần kiểm tra trong thư gốc.
- Khi không ghi được Excel, kiểm tra dung lượng, quyền các volume và cảnh báo trên Web. Khi mất khóa, khôi phục đồng thời hai volume từ cùng một bản sao.
- Container chạy bằng `pwuser`, bật sandbox Chromium, bỏ các Linux capability mặc định. Hồ sơ seccomp dựa trên [Playwright 1.66.0](https://github.com/microsoft/playwright/blob/v1.66.0/utils/docker/seccomp_profile.json), bổ sung syscall `chroot` cho sandbox. Xem [hướng dẫn Docker của Playwright](https://playwright.dev/dotnet/docs/docker) và giấy phép `deploy/PLAYWRIGHT-LICENSE.txt`. Nếu máy chủ chặn user namespace, kiểm tra chính sách máy chủ trước khi bật tra cứu qua liên kết.
