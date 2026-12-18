# MTL Invoice Web P5 trên Docker

> Với nhánh P6 xem [Docker P6 và Ubuntu](P6-DEPLOYMENT.md).

Để cài từ GitHub, chuyển kho cũ, cập nhật bằng Git hoặc vận hành thường ngày, xem [hướng dẫn máy chủ Ubuntu](UBUNTU.md). Mục 3 bên dưới dùng gói nguồn.

**Chỉ áp dụng cho bản thử P5, trong dự án riêng. Chưa triển khai production.** Không chạy `start`, `update` hoặc `restore` trên bộ cài mật khẩu chung trước P1. Giữ nguyên bản sao lưu cùng mã nguồn cũ. Xem [nghiệm thu và thí điểm P5](P5.md), [giao diện P4](P4.md), [hướng dẫn P3](P3.md), [nhập lịch sử P2](P2.md) và [quyền tài khoản P1](P1.md).

Bản Web đọc trực tiếp **INBOX qua IMAP và TLS cổng 993**. P5 dùng sổ theo công ty để đối soát, tải XML và xuất Excel trên tất cả các trang. Kho chung cũ vẫn hỗ trợ Excel. Bạn có thể đóng trình duyệt và Thunderbird. Khi máy ngủ, tắt hoặc Docker dừng, tiến trình cũng dừng. Máy chủ Ubuntu chạy liên tục phù hợp cho việc đồng bộ cả ngày.

Bản Web và bản Windows dùng chung cách đọc XML và xuất Excel. Mỗi bản có kho dữ liệu riêng. Gói triển khai chỉ có mã nguồn, tệp mẫu trống và cấu hình để dựng image. Khi chuyển máy, khôi phục bản sao lưu đồng bộ ở mục 6. Thư chỉ còn trên máy chạy Thunderbird cần được giữ lại cùng kho XML cũ.

## 1. Dùng thử trên máy Windows

Dùng Docker Desktop Linux containers. Để thử nghiệm tự động trên repo với dữ liệu giả, chạy `.\integration\test.ps1 -P4` và chạy riêng `.\integration\test.ps1 -P5` theo [điều kiện P5](P5.md). Để mở giao diện thủ công trên một bản sao sạch của gói P5, chạy PowerShell tại thư mục mới, chưa có `.env` hoặc `.local`. Chọn tên dự án và cổng chưa dùng. Dùng cùng tên dự án cho mọi thao tác tiếp theo.

```powershell
@('COMPOSE_PROJECT_NAME=mtl-invoice-p5-lab','MTL_TAG=p5-lab','MTL_PORT=5195') | Out-File -Encoding ascii -LiteralPath .env -NoClobber
.\deploy\start.ps1
docker compose exec web dotnet MTLInvoice.Web.dll --bootstrap
```

Nhập email và mật khẩu riêng qua cửa sổ tương tác. Mở [Web thử nghiệm](http://127.0.0.1:5195), đăng nhập và thiết lập TOTP theo [hướng dẫn P1](P1.md). Không có mật khẩu mặc định. Dừng bằng `docker compose stop`. Khởi động lại bằng `docker compose up -d --wait`. Không xóa volume.

### Kiểm tra giao diện P4

Chọn **Tổng quan**, bấm một trạng thái hoặc nhà cung cấp và so sánh với **Hóa đơn đầu vào**. Xem [các bước thử P4](P4.md) để kiểm tra quyền, thư, lịch sử hộp thư và nhật ký. P5 dùng lại lược đồ P3. Nhãn dự phòng `mtl-invoice-p3` vẫn đúng với phiên bản dữ liệu.

### Đồng bộ P2 theo công ty

Tạo công ty và email dự kiến. Vào **Cấu hình email**, thử kết nối, nhập lại MST và đặt lịch cho đúng công ty. Chọn **Nhập lịch sử** để đối chiếu bản sao chỉ đọc theo [hướng dẫn P2](P2.md). Không mở tra cứu, nhập mật khẩu thật hay nối kho đang vận hành trong bản thử.

### Hóa đơn và Excel P3

Mở **Hóa đơn đầu vào**. Chọn công ty, xem số liệu, mở từng hóa đơn để đối soát hoặc tải XML. **Xuất Excel** lấy đủ các trang khớp điều kiện. Dùng **Thư cần xử lý** cho việc chưa đủ dữ liệu. Tải tệp trong 10 phút trước khi hết hạn. Gỡ quyền xuất hoặc thu hồi phiên cũng làm hết hạn liên kết cũ, kể cả sau khi cấp lại quyền. Xem [cách thử P3](P3.md).

### Kho chung cũ dành cho Super Admin

Các bước sau và mục 2 áp dụng riêng cho kho chung. Không bật lịch đồng thời ở cả hai nơi cho cùng hộp thư.

1. Đăng nhập bằng Super Admin. Vào **Kho hóa đơn chung → Cấu hình**. Chỉ dùng tài khoản thử được phép truy cập. Để nhập nhiều tài khoản liên tiếp, tạm bỏ chọn **Tự quét khi chạy nền** rồi bấm **Lưu lịch quét**. Khi một lượt quét đang chạy, ứng dụng sẽ yêu cầu đợi đến lúc hoàn tất mới đổi cấu hình.
2. Tại **Thêm hộp thư IMAP**, nhập địa chỉ nhận, tên máy chủ IMAP do đơn vị quản lý email cung cấp và mật khẩu ứng dụng của tài khoản đó. Tên máy chủ nên trùng tên trong chứng chỉ TLS, ví dụ `imap.example.org`. Không nhập `https://` hay đường dẫn. Để trống tên đăng nhập nếu dùng cả địa chỉ email. Chọn **Lưu hộp thư** và lặp lại cho từng địa chỉ.
3. Chọn ngày bắt đầu, mặc định **01/01/2026**. Đây là mốc quét thư. Muốn tra theo ngày hóa đơn trong XML, dùng **Bộ lọc** trên màn hình chính.
4. Ở **Tra cứu qua liên kết**, mặc định chỉ xử lý tệp XML hoặc ZIP đính kèm. Để tải các thư có nút **Tra cứu** như trên MISA, chọn **Chỉ thêm MISA meInvoice**. Chế độ **Cả 6 nhà cung cấp** còn hỗ trợ Bkav, Mắt Bão, EasyInvoice, eHoaDonDienTu và VNPT. Chỉ bật các nguồn bạn cho phép vì trang tra cứu sẽ nhận tham số trong liên kết như mã tra cứu và địa chỉ nhận.
5. Bật lại **Tự quét khi chạy nền**, chọn khoảng cách giữa hai lượt từ 1 đến 1.440 phút, mặc định 5 phút. Bấm **Lưu lịch quét**. Hệ thống bắt đầu quét, sau đó tính thời gian chờ từ khi mỗi lượt kết thúc. Ở chế độ thủ công, bấm **Quét ngay**. Kiểm tra lỗi theo từng hộp thư.
6. Khi đổi mật khẩu email, chọn **Sửa** và nhập lại mật khẩu. **Tạm dừng** ngưng đọc thêm thư của tài khoản đó. Tệp đã lưu vẫn được giữ lại.

Ứng dụng dùng [IMAP chỉ đọc của MailKit](https://mimekit.net/docs/html/T_MailKit_FolderAccess.htm), yêu cầu chứng chỉ TLS hợp lệ và dùng tên đăng nhập cùng mật khẩu. Không hỗ trợ OAuth2, POP3 hay quét thư mục con. Nếu tổ chức bắt buộc OAuth2 hoặc chặn IMAP, cần bổ sung phương thức đăng nhập phù hợp trước khi sử dụng. Không hạ mức bảo mật của máy chủ thư.

Lần đầu có thể mất thời gian vì ứng dụng đọc nội dung thư thuộc phạm vi quét. Các lượt sau đối chiếu UID, tải thư mới hoặc có XML đính kèm bị thiếu. Thay đổi mốc ngày, tài khoản hoặc UIDVALIDITY có thể làm hệ thống đọc lại thư. Nếu IMAP tạm lỗi, giao diện báo rõ khi đang dùng dữ liệu đã lưu.

## 2. Lấy XML và Excel từ kho chung

- Chọn **Email nguồn** để xem theo hộp thư nhận. Bấm **Excel riêng** để tải tệp `Hóa đơn - tên-hộp-thư.xlsx`. Mỗi tệp gồm **Hóa đơn** và **Hàng hóa**, sắp xếp ngày lập tăng dần. Hộp thư quét thành công nhưng chưa có hóa đơn vẫn có tệp riêng với tiêu đề.
- **Tất cả hộp thư → Excel tổng hợp** tải bảng chung. Nếu cùng một XML được gửi tới nhiều hộp thư, từng tệp riêng có hóa đơn đó và bảng chung chỉ ghi một lần theo nội dung XML.
- Danh sách trên Web ưu tiên kết quả mới nhất của lượt quét. Nhấn tên người bán để xem các dòng hàng, hoặc **XML** để tải nguyên bản. Xem **Cần kiểm tra** nếu thiếu XML, liên kết hết hạn, yêu cầu CAPTCHA hoặc trang tra cứu thay đổi.
- **Bộ lọc** hỗ trợ ngày lập, nhà cung cấp XML, người bán, người mua, mã số thuế, số hóa đơn, ký hiệu, mặt hàng, thuế suất và khoảng tiền. **Xuất Excel theo lọc** tạo bản tải riêng từ toàn bộ kết quả phù hợp. Các bảng Excel tự động vẫn phản ánh kho tích lũy, kể cả XML từ các lượt cũ.
- Giới hạn xử lý là 48 MiB mỗi thư, 32 MiB mỗi gói và 16 MiB mỗi XML. Tệp hợp lệ nhưng thiếu trường dữ liệu cho mẫu Excel có thể được lưu XML mà chưa vào bảng. Việc nhận diện cấu trúc hóa đơn không xác thực chữ ký số hoặc tình trạng pháp lý.

## 3. Cài mới trên Ubuntu x86-64

Cần Docker Engine kèm Docker Compose có hỗ trợ `--wait`, OpenSSL, tar, sha256sum và tài khoản được cấp quyền Docker. Máy cần kết nối ra ngoài tới MCR, NuGet khi dựng image, DNS, IMAP TLS 993 và HTTPS 443 khi bật tra cứu. Gói hiện tại dựng cho Linux x86-64. Để tránh ghi đồng thời lên cùng kho, chỉ chạy một phiên bản dịch vụ cho mỗi bộ volume.

Trên Windows tạo gói nguồn bằng `.\deploy\package.ps1`. Kiểm tra SHA-256 sau khi chuyển gói tới máy thử. Các lệnh dưới áp dụng trong thư mục chứa gói, trên máy Ubuntu thử riêng. Yêu cầu Compose hỗ trợ `--wait`. Dùng tên và cổng trống, một nhóm volume riêng.

```sh
set -e
sha256sum -c MTL-Invoice-Web-Docker.tar.gz.sha256
mkdir -m 700 mtl-invoice-p5-lab
cd mtl-invoice-p5-lab
tar -xzf ../MTL-Invoice-Web-Docker.tar.gz
printf '%s\n' COMPOSE_PROJECT_NAME=mtl-invoice-p5-lab MTL_TAG=p5-lab MTL_PORT=5195 > .env
sh deploy/start.sh
docker compose ps
curl -fsS http://127.0.0.1:5195/healthz
docker compose exec -T web dotnet MTLInvoice.Web.dll --check-browser
docker compose exec web dotnet MTLInvoice.Web.dll --bootstrap
```

Chờ Web và DB cùng healthy. Lệnh khởi tạo chỉ tạo tài khoản nếu chưa có bất kỳ người dùng nào. Khi bật Web, ứng dụng tự áp dụng migration EF vào PostgreSQL. Có thể chạy `docker compose run --rm web dotnet MTLInvoice.Web.dll --migrate` trong môi trường thử đã sao lưu và dừng Web để áp dụng trước.

Riêng với **kho chung cũ**, để gợi ý địa chỉ cho Super Admin, có thể thêm hai dòng sau vào `.env` trong thư mục cài đặt. Thay các giá trị ví dụ, chạy `docker compose up -d --wait` rồi vào **Kho hóa đơn chung → Cấu hình**. Để nhận hóa đơn theo công ty, dùng **Cấu hình email** và xác nhận MST từng nguồn. Chỉ tài khoản đã nhập mật khẩu và bấm **Lưu hộp thư** mới được quét. Tên máy chủ và địa chỉ trong `.env` có thể xem được qua cấu hình Docker.

```dotenv
MTL_IMAP_HOST=imap.example.org
MTL_IMAP_ACCOUNTS=admin@example.org,info@example.org,team@example.org
```

<a id="truy-cap"></a>

### Mở Web từ xa

Bản thử chỉ lắng nghe loopback. Nếu thử qua SSH, dùng `ssh -N -L 5195:127.0.0.1:5195 user@server` và mở `http://127.0.0.1:5195` ở máy khách. Dùng hồ sơ trình duyệt riêng cho từng bản cài vì cookie dùng chung giữa các cổng cùng tên máy. Cổng mặc định khi không đặt `MTL_PORT` là 5188.

HTTP chỉ dùng cục bộ. Khi thử HTTPS, đặt reverse proxy tại máy thử, chuyển tiếp tới loopback. Giới hạn truy cập, ghi đè `X-Forwarded-Proto` bằng giao thức thực, cấu hình `MTL_TRUSTED_PROXY` bằng đúng IP nguồn ứng dụng thấy từ proxy và `MTL_SECURE_COOKIE=true` trong `.env`, sau đó tạo lại container Web. Xác minh cookie Secure trong trình duyệt. Không chuyển tiếp trực tiếp cổng Web, IMAP hoặc PostgreSQL ra Internet. Chưa kiểm tra hạ tầng TLS thực tế.

## 4. Dữ liệu và bảo mật

| Vị trí | Nội dung cần giữ |
|---|---|
| Volume `data` tại `/data` | XML gốc P2 trong `/data/intake`, XML và Excel kho chung, chỉ mục kho, cấu hình IMAP, bộ nhớ đệm và lần quét gần nhất |
| Volume `keys` tại `/keys` | Khóa ASP.NET Core Data Protection cho cấu hình và phiên |
| Volume `pgdata` | PostgreSQL 16, Identity, TOTP, công ty, phân công, phiên, lời mời, nhật ký, lịch IMAP, sổ P3, lịch sử đối soát, biên nhận xuất tệp, nguồn nhận, cách ly và ánh xạ |
| `.local/db_owner` và `.local/db_password` | Mật khẩu PostgreSQL, ứng dụng chỉ được cấp bí mật của vai trò `invoice_app` |
| `.env`, cấu hình proxy, gói nguồn, phiên bản image | Lưu riêng cùng hồ sơ phiên bản |

DB nằm trên mạng Docker nội bộ, không công bố cổng. Script tạo bí mật ngẫu nhiên khi cài mới. Linux đặt thư mục `.local` quyền 700 và tệp chỉ đọc để tài khoản trong container đọc được. Windows cần giới hạn quyền thư mục bằng ACL. Mã hóa ổ đĩa và nơi lưu bản sao, giới hạn quyền Docker. Ai có cả kho cùng khóa có thể giải mã cấu hình IMAP. Bản sao DB có thông tin xác thực nhạy cảm. Không đưa dữ liệu, khóa, dump hoặc `.env` lên Git.

<a id="cap-nhat"></a>

## 5. Cập nhật bản thử từ P1, P2, P3 hoặc P4

Tắt tự quét và chờ lượt đang chạy kết thúc. Giữ bản sao source, `.env`, Compose và image đang chạy. Chạy `sh deploy/backup.sh` của phiên bản đang chạy trước khi thay mã. Giải nén gói mới đã kiểm tra SHA-256 tại thư mục bản thử, giữ nguyên bí mật và tên dự án. Kiểm tra thay đổi Compose và migration. Chạy `sh deploy/update.sh` khi vẫn dùng cùng PostgreSQL 16, cùng volume và dịch vụ DB. Script gắn nhãn image cũ, dựng Web, dừng Web để sao lưu lại rồi chạy Web mới. Lỗi khởi động sẽ dừng Web. Không tự chạy mã phiên bản trước trên schema mới.

Đối chiếu số công ty, quyền truy cập, nhật ký, hash XML, lịch sử và hai sheet Excel trước khi bật lại lịch. Muốn quay lui, giữ riêng mọi phát sinh sau mốc sao lưu. Khôi phục đúng bộ mã và bản sao cùng thời điểm trong dự án trống theo mục 6. Đối chiếu xong mới đổi điểm truy cập.

## 6. Sao lưu và khôi phục

Chạy `sh deploy/backup.sh` trên máy thử sau khi dừng tự quét. Script tạm dừng Web, xuất `invoice.dump` bằng pg_dump, lưu `volumes.tar.gz` với dữ liệu và khóa, hai bí mật DB, tệp định dạng và `SHA256SUMS` dưới `backups` theo UTC rồi khởi động lại Web. Không chạy CLI ghi DB trong lúc sao lưu. Giữ bộ này ở nơi riêng có mã hóa.

Khôi phục từ nguồn tin cậy vào thư mục mới có gói nguồn tương ứng, chưa có `.local`, tên dự án và cổng mới trong `.env`. Cô lập mạng thử để tránh quét thật khi khôi phục. Chạy `sh deploy/restore.sh /duong-dan/thu-muc-ban-sao`. Script kiểm tra tổng kiểm, yêu cầu dự án chưa có volume, khôi phục dữ liệu, khóa và DB trước khi bật Web. Các phiên, lời mời đang chờ và mã đặt lại mật khẩu cũ bị thu hồi. Phân công, mật khẩu cá nhân và khóa TOTP được giữ theo bản sao. Rà soát quyền có thể đã thay đổi sau mốc sao lưu. Không chạy bootstrap lần nữa. Khi có sổ theo công ty, script hủy lượt chưa xong và tạm dừng các hộp thư hiện hành. Từ P5, Web cũng tắt lịch tự quét của kho chung trước khi chạy lại và ghi trạng thái này vào cấu hình mã hóa. Báo cáo tạm của P3 hết hiệu lực sau khôi phục. Tạo lại từ sổ và XML đã kiểm tra. Kiểm tra riêng lịch quét kho chung trước khi cho phép kết nối mạng. Thư mục `/history` nằm ngoài bản sao tự động, cần lưu và gắn lại riêng ở chế độ chỉ đọc.

## 7. Kiểm tra sự cố

```sh
docker compose ps
docker compose logs --tail 80 web
docker compose restart web
docker compose exec -T web dotnet MTLInvoice.Web.dll --check-browser
```

- `healthy` cho biết Web và PostgreSQL phản hồi. Trạng thái kết nối IMAP từng tài khoản hiển thị trong **Cấu hình**.
- Nếu TLS báo lỗi, kiểm tra tên máy chủ, chuỗi chứng chỉ, đồng hồ máy và cổng ra 993. Nếu đăng nhập thất bại, kiểm tra thông tin IMAP hoặc mật khẩu ứng dụng tại nhà cung cấp email.
- Nếu chỉ có tệp đính kèm, kiểm tra lựa chọn tra cứu và trạng thái Chromium. Trong kho chung, khi một cổng tra cứu tạm lỗi, lượt tự động sẽ chờ đến một giờ trước khi thử lại. **Quét ngay** cho phép thử sớm hơn. CAPTCHA và liên kết hết hạn cần kiểm tra trong thư gốc.
- Khi không ghi được Excel, kiểm tra dung lượng, quyền các volume và cảnh báo trên Web. Khi mất khóa, khôi phục đồng thời DB, dữ liệu và khóa từ cùng một bản sao.
- Container chạy bằng `pwuser`, bật sandbox Chromium, bỏ các Linux capability mặc định. Hồ sơ seccomp dựa trên [Playwright 1.66.0](https://github.com/microsoft/playwright/blob/v1.66.0/utils/docker/seccomp_profile.json), bổ sung syscall `chroot` cho sandbox. Xem [hướng dẫn Docker của Playwright](https://playwright.dev/dotnet/docs/docker) và giấy phép `deploy/PLAYWRIGHT-LICENSE.txt`. Nếu máy chủ chặn user namespace, kiểm tra chính sách máy chủ trước khi bật tra cứu qua liên kết.
