# P6 · Cài đặt và cập nhật Docker trên Ubuntu

Nhánh `main` dùng P6. Chỉ nâng tại chỗ từ bộ cài P5 đã dùng PostgreSQL và tài khoản cá nhân. Nếu đang dùng bản có mật khẩu Web chung, hãy dựng riêng bộ cài mới và đối chiếu dữ liệu theo [hướng dẫn chuyển kho cũ](UBUNTU.md#kho-cu).

## Docker Desktop thử tại máy phát triển

Bộ đăng nhập cục bộ dùng dự án `mtl-invoice-p6-lab`, địa chỉ `http://127.0.0.1:5196/`. P5 ở cổng 5195. Dữ liệu, khóa và cookie tách riêng. Chỉ trình duyệt máy này truy cập trực tiếp được cổng 5196. Mở hộp thoại xem mật khẩu bằng tài khoản Windows đã tạo bộ thử. Lần đầu nhập khóa bằng tay vào ứng dụng xác thực TOTP, sau đó nhập mã sáu chữ số. Không gửi ảnh màn hình khóa, mã mời hoặc mật khẩu.

Các lệnh sau dùng PowerShell tại thư mục dự án trên máy đã chuẩn bị. Dùng đúng hai tệp cấu hình, kể cả khi dừng hoặc chạy lại. Không đưa `.work` hoặc `.local` vào Git, gói cài hay thư mục chia sẻ.

```powershell
$lab='mtl-invoice-p6-lab'
$cfg=@('compose','-p',$lab,'--env-file',".work/$lab/lab.env",'-f','compose.yaml','-f',".work/$lab/lab.yaml")
docker @cfg ps
docker @cfg up -d --build --wait
# Tạm dừng khi cần bằng docker @cfg stop
```

## Chuẩn bị gói nguồn

Trên Windows, tại gốc dự án, dùng PowerShell 7. Tệp nén chỉ gồm các tệp trong danh sách cho phép. Gửi gói và tệp băm qua kênh quản trị được duyệt. Xác nhận băm với người phát hành.

```powershell
New-Item -ItemType Directory -Force .work/release-p6
.\deploy\package.ps1 -OutputDirectory .work/release-p6
```

Máy Ubuntu cần Docker Engine kèm Compose v2 có `--wait`, Bash, OpenSSL, tar và sha256sum. Xác nhận đúng máy và dự án trước khi thao tác.

```bash
docker context show
docker compose version
cd /duong-dan/goi-phat-hanh
sha256sum -c MTL-Invoice-Web-Docker.tar.gz.sha256
pkg="$PWD/MTL-Invoice-Web-Docker.tar.gz"
```

## Cài mới, tách biệt với bản đang chạy

Thay đường dẫn ví dụ bằng thư mục mới. Đổi cổng nếu đã dùng. Các bước dưới đây chỉ mở loopback. Khi thử trên Ubuntu từ máy khác, dùng đường hầm quản trị được phép hoặc reverse proxy HTTPS đã cấu hình.

```bash
umask 077
mkdir "$HOME/mtl-invoice-p6"
cd "$HOME/mtl-invoice-p6"
tar -xzf "$pkg"
printf '%s\n' COMPOSE_PROJECT_NAME=mtl-invoice-p6 MTL_TAG=p6 MTL_PORT=5196 MTL_SECURE_COOKIE=false > .env
docker compose config --services
sh deploy/start.sh
docker compose exec web dotnet MTLInvoice.Web.dll --bootstrap
curl -fsS http://127.0.0.1:5196/healthz
```

`--bootstrap` chỉ hoạt động khi chưa có người dùng. Nhập email và mật khẩu riêng trong terminal. Đăng nhập, hoàn tất MFA và kiểm tra menu trước khi thêm dữ liệu. Không lấy tài khoản hoặc khóa cục bộ làm tài khoản máy chủ.

## Nâng cấp tại chỗ từ P5

1. Lưu mã và cấu hình P5, chốt thời gian dừng ghi, kiểm tra hai lịch, khóa và dung lượng. Giữ đúng `COMPOSE_PROJECT_NAME`, thư mục, biến môi trường và volume cũ. [Chụp bản sao trước cập nhật](P6-ROLLBACK.md). Không chạy `start.sh` trên dữ liệu cũ.
2. Khi đã có gói xác thực, vào đúng thư mục P5. Xem lại ghi đè cục bộ trước khi giải nén. Giữ `.env`, `.local` và tệp override. Bước này ví dụ cho bản cài bằng gói nguồn. Với Git, chuyển sang commit phát hành đã duyệt trong checkout sạch rồi chạy cùng script cập nhật.
3. `update.sh` giữ thẻ image trước cập nhật, build, dừng Web, tạo bản sao đồng bộ và khởi động Web mới với migration. Khi lỗi hãy giữ bản sao, kiểm tra log rồi xem [quay lui](P6-ROLLBACK.md).

```bash
cd /duong-dan/bo-cai-p5
docker compose ps
tar -xzf "$pkg"
docker compose config --services
sh deploy/update.sh
docker compose ps
docker compose logs --tail 60 web
```

### Nhận bản phát hành bằng Git

Với checkout Git sạch đã chạy P5, thay bước giải nén bằng các lệnh dưới đây. Chạy trong thư mục hiện tại sau khi sao lưu. Lệnh fetch chỉ rõ ref để dùng được cả với bản clone riêng nhánh P5. Kiểm tra SHA của `origin/main` trước khi chuyển. Nếu lịch sử phân nhánh hoặc có tệp đã sửa, dừng để đối chiếu.

```bash
git status --short
git fetch --no-tags origin refs/heads/main:refs/remotes/origin/main
git log -1 --oneline origin/main
git merge-base --is-ancestor HEAD origin/main
```

Khi mã đã được duyệt và lệnh cuối thành công, chạy `git switch -c main --no-track origin/main` nếu chưa có nhánh `main` tại máy. Nếu đã có, chạy `git switch main && git merge --ff-only origin/main`. Kiểm tra `git rev-parse HEAD` khớp mã đã duyệt. Giữ nguyên tên dự án, cấu hình proxy và các volume. Nếu đang đặt `MTL_TAG` theo phiên bản, dùng thẻ mới riêng cho P6. Chạy `docker compose config --services`, `sh deploy/update.sh` và kiểm tra `docker compose ps`.

### Kiểm tra sau nâng cấp

Xác minh số liệu theo [tài liệu migration](P6-MIGRATION.md) trước khi chuyển quyền cũ. Kiểm tra đăng nhập mới, MFA, quyền nhân viên, tải XML, xuất báo cáo, nhật ký và lịch quét. Chỉ cho một bộ dịch vụ xử lý mỗi hộp thư.

Ngoài kiểm tra `/healthz`, hãy mở trang đăng nhập qua tên miền và xác minh từng tệp JS, CSS trả về 200. Docker tạo tham số `?v=` từ 16 ký tự đầu của SHA-256 từng tệp. Proxy cần giữ chuỗi truy vấn trong khóa bộ nhớ đệm. Tránh lưu đệm HTML và các phản hồi API, đặc biệt khi cấp liên kết mời. Nếu giao diện vẫn là bản cũ, kiểm tra URL của tệp trong HTML và băm nội dung qua proxy.

Khi dùng proxy HTTPS, đặt `MTL_SECURE_COOKIE=true` và `MTL_TRUSTED_PROXY` là đúng IP nguồn Web nhìn thấy. Proxy phải ghi đè `X-Forwarded-Proto`. Mặc định cổng chỉ lắng nghe loopback. Proxy ở máy khác cần đường mạng riêng đã kiểm soát tới Web. Giữ giới hạn nguồn và cổng hiện hành, không công khai PostgreSQL. Kiểm tra qua HTTPS bằng đăng nhập thật trong đợt vận hành. Healthcheck riêng lẻ chưa xác nhận đường đi qua proxy.

## Chuyển lời mời

1. Vào **Người dùng → Thêm người dùng**, nhập tên, email và quyền. Xác nhận bằng mã sáu số của quản trị viên, rồi chọn **Tạo lời mời**. Tài khoản sẽ xuất hiện trong danh sách sau khi người nhận hoàn tất đăng ký.
2. Trong hộp thoại **Đã tạo lời mời**, chọn **Sao chép liên kết**. Gửi riêng cho đúng người nhận. Nếu trình duyệt chặn sao chép, nhấn **Ctrl+C** khi liên kết đang được chọn. Ứng dụng không gửi thư tự động.
3. Người nhận mở liên kết hoặc chọn **Nhận lời mời** và dán liên kết. Người mới nhập đúng email được mời, họ tên nếu biểu mẫu yêu cầu và mật khẩu mới, rồi chọn **Tạo tài khoản**. Đăng nhập bằng mật khẩu vừa đặt. Admin mới cần thiết lập xác thực hai bước. Người đã có tài khoản đăng nhập để xác nhận phân công, sau đó đăng nhập lại.
4. Với lời mời cũ chỉ có ID, vào **Người dùng → Lời mời → Tạo liên kết**. Nếu đã cấp nhưng chưa sao chép hoặc bị lộ, chọn **Tạo lại liên kết**. Xác nhận lại bằng mã sáu số. Liên kết cũ mất hiệu lực ngay, hạn gốc 48 giờ giữ nguyên. Hết hạn thì mời mới. ID dạng UUID chỉ để quản lý lời mời.

Liên kết dùng một lần và dùng địa chỉ trang mà quản trị viên đang mở. Địa chỉ `127.0.0.1:5196` chỉ hoạt động trên chính máy thử. Khi thử trên cùng máy với quản trị viên, mở cửa sổ ẩn danh để giữ phiên quản trị. Với người nhận ở máy khác, cần tạo liên kết từ địa chỉ HTTPS mà họ truy cập được trên cùng hệ thống.

### Tương thích với quy trình dòng lệnh

API tạo lời mời khi bỏ qua `issueLink` hoặc đặt `false` vẫn trả ID và hạn như trước. Nếu lời mời chưa cấp mã, người vận hành có thể dùng ID từ phản hồi API để lấy mã một lần. Trên Ubuntu hoặc Windows chạy một trong hai lệnh dưới đây. Trên máy thử Windows dùng `$cfg` đã khai báo ở trên.

```bash
printf '%s\n' 'ID_LOI_MOI' | docker compose exec -T web dotnet MTLInvoice.Web.dll --take-invite
```

```powershell
'ID_LOI_MOI' | docker @cfg exec -T web dotnet MTLInvoice.Web.dll --take-invite
```

Chỉ dùng terminal riêng và chuyển mã qua kênh riêng. Không lưu mã trong nhật ký hoặc phiếu hỗ trợ. Khi đã cấp qua giao diện, lệnh này không trả lại mã.

## Xử lý sự cố

- HTTP 401 sau khi đổi quyền yêu cầu đăng nhập lại. HTTP 403 cần kiểm tra quyền, mã xác thực và thời gian trên thiết bị.
- HTTP 409 yêu cầu kiểm tra phiên bản biểu mẫu, email, MST hoặc trạng thái đang quét. HTTP 429 cần chờ hết cửa sổ giới hạn.
- Tải Excel trả 410 khi kết quả hết hạn hoặc đã bị thu hồi. Tải lại sổ và tạo báo cáo mới nếu còn quyền.
- Nếu chỉ kiểm tra được `/healthz`, xem cấu hình giao thức và IP proxy trước khi thay đổi tài khoản.
