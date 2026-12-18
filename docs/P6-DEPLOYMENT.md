# P6 · Cài đặt và cập nhật Docker trên Ubuntu

Đây là hướng dẫn cho đợt triển khai được phê duyệt sau nghiệm thu. Bản P6 hiện được kiểm tra trên máy phát triển. Việc chuyển tên miền, cấu hình proxy, kết nối email thật và chạy trên máy chủ nằm ngoài đợt này.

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

Xác minh số liệu theo [tài liệu migration](P6-MIGRATION.md) trước khi chuyển quyền cũ. Kiểm tra đăng nhập mới, MFA, quyền nhân viên, tải XML, xuất báo cáo, nhật ký và lịch quét. Chỉ cho một bộ dịch vụ xử lý mỗi hộp thư.

Khi dùng proxy HTTPS, đặt `MTL_SECURE_COOKIE=true` và `MTL_TRUSTED_PROXY` là đúng IP nguồn Web nhìn thấy. Proxy phải ghi đè `X-Forwarded-Proto`. Mặc định cổng chỉ lắng nghe loopback. Proxy ở máy khác cần đường mạng riêng đã kiểm soát tới Web. Giữ giới hạn nguồn và cổng hiện hành, không công khai PostgreSQL. Kiểm tra qua HTTPS bằng đăng nhập thật trong đợt vận hành. Healthcheck riêng lẻ chưa xác nhận đường đi qua proxy.

## Chuyển lời mời

Trong **Người dùng → Thêm người dùng**, xác nhận vai trò và MFA. Sao chép ID từ hộp thoại hoặc **Lời mời**. Trên Ubuntu thay ID bên dưới. Trên máy thử Windows dùng lệnh PowerShell tương ứng sau khi khai báo `$cfg` ở trên.

```bash
printf '%s\n' 'ID_LOI_MOI' | docker compose exec -T web dotnet MTLInvoice.Web.dll --take-invite
```

```powershell
'ID_LOI_MOI' | docker @cfg exec -T web dotnet MTLInvoice.Web.dll --take-invite
```

Chỉ người vận hành máy chủ tin cậy được nhận mã trong terminal riêng. Kiểm tra đúng người nhận rồi chuyển bằng kênh riêng. Không lưu mã vào nhật ký hoặc phiếu hỗ trợ. Mã chỉ lấy được một lần, lời mời hết hạn sau 48 giờ. Khi thất lạc, hủy và cấp lại. Thao tác này không cần tài khoản gửi thư.

## Xử lý sự cố

- HTTP 401 sau khi đổi quyền yêu cầu đăng nhập lại. HTTP 403 cần kiểm tra quyền, mã xác thực và thời gian trên thiết bị.
- HTTP 409 yêu cầu kiểm tra phiên bản biểu mẫu, email, MST hoặc trạng thái đang quét. HTTP 429 cần chờ hết cửa sổ giới hạn.
- Tải Excel trả 410 khi kết quả hết hạn hoặc đã bị thu hồi. Tải lại sổ và tạo báo cáo mới nếu còn quyền.
- Nếu chỉ kiểm tra được `/healthz`, xem cấu hình giao thức và IP proxy trước khi thay đổi tài khoản.
