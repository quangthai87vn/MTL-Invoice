# MTL Invoice P5 trên Ubuntu có Docker

> Với bản P6 xem [Cài đặt và cập nhật](P6-DEPLOYMENT.md) và [Chuyển quyền quản trị](P6-MIGRATION.md).

Tài liệu dành cho người quản trị máy chủ Ubuntu x86-64. Bản P5 đã được thử trên Docker Desktop với dữ liệu giả. Các lệnh dưới đây dành cho máy thử riêng trước khi quyết định vận hành thực tế. Việc đưa mã lên GitHub không chạy các lệnh này trên máy chủ.

| Hiện trạng | Bắt đầu ở đâu |
|---|---|
| Máy mới hoặc cần dựng song song để thử | [1. Kiểm tra máy](#kiem-tra) rồi [2. Cài mới](#cai-moi) |
| Thư mục cũ có `.local/web_password`, chỉ dùng một mật khẩu Web hoặc không có dịch vụ `db` | [3. Chuyển từ kho cũ](#kho-cu). Giữ nguyên bộ cài và volume cũ. **Không chạy git pull, start.sh hoặc update.sh bản mới tại đó.** |
| Bản P1 trở lên đã có `db`, `.local/db_owner` và `.local/db_password` | [6. Sao lưu](#sao-luu) rồi [7. Cập nhật](#cap-nhat) |
| Cần thử khôi phục, cập nhật lỗi hoặc có chênh lệch dữ liệu | [8. Phục hồi và quay lui](#phuc-hoi) |

<a id="kiem-tra"></a>
## 1. Kiểm tra máy

Đăng nhập bằng tài khoản được phép dùng Docker. Chạy từng khối lệnh trong Bash. Nếu lệnh báo lỗi, dừng và kiểm tra trước khi sang bước tiếp theo.

~~~bash
uname -m
docker version
docker compose version
docker compose up --help | grep -- --wait
command -v git curl openssl tar sha256sum cmp
timedatectl status
df -h .
docker system df
docker compose ls -a
ss -lnt | grep -E ':(5195|5295) ' || true
~~~

- Cần Docker Engine hoạt động, Docker Compose có `--wait` và các tiện ích ở trên. PostgreSQL 16, .NET và Chromium nằm trong container. Máy chủ không cần cài Thunderbird hay Excel.
- Kiểm tra Docker context trỏ đúng máy thử. Dành đủ dung lượng cho image, cơ sở dữ liệu, XML, tệp tạm và ít nhất một lần thử phục hồi. Đồng bộ thời gian trên máy chủ và điện thoại dùng TOTP.
- Dựng lần đầu cần truy cập kho image Microsoft, PostgreSQL và NuGet. Khi được phép đọc thư, Web cần DNS và IMAP TLS 993 đi ra. Chỉ cần HTTPS đi ra tới cổng hóa đơn khi đã cho phép tra cứu.
- Ví dụ dùng Web `127.0.0.1:5195` và dự án `mtl-invoice-pilot`. Nếu đã có người dùng cổng, tên dự án hoặc nhãn image đó, chọn bộ mới. Kiểm tra cả `docker volume ls` để tránh trùng với dự án đã dừng. Không dùng chung các volume giữa hai bản cài.

<a id="cai-moi"></a>
## 2. Cài mới từ GitHub

Dùng nhánh `codex/p5-acceptance`. Nếu cài từ gói nguồn, làm theo [Docker, mục 3](DOCKER.md) rồi tiếp tục ở phần đăng nhập. Không trộn hai cách cài trong cùng thư mục.

~~~bash
set -eu
cd "$HOME"
umask 022
git clone --branch codex/p5-acceptance --single-branch \
  https://github.com/quangthai87vn/MTL-Invoice.git mtl-invoice-pilot
cd mtl-invoice-pilot
git log -1 --format='%H %s'
test ! -e .env
test ! -e .local
(umask 077 && set -C && cat > .env <<'ENV'
COMPOSE_PROJECT_NAME=mtl-invoice-pilot
MTL_TAG=pilot
MTL_PORT=5195
MTL_SECURE_COOKIE=false
ENV
)
docker compose config --services
docker compose config --images
sh deploy/start.sh
docker compose ps
curl -fsS http://127.0.0.1:5195/healthz
docker compose exec -T web dotnet MTLInvoice.Web.dll --check-browser
~~~

Kiểm tra tên dịch vụ `web`, `db` và nhãn `mtl-invoice-web:pilot`. Cả hai dịch vụ phải báo `healthy`, `/healthz` trả `"ok"`. Cổng 5432 chỉ nằm trong mạng Docker nội bộ. Nếu có biến môi trường shell ghi đè `.env` hoặc cấu hình Compose ngoài dự kiến, dừng trước khi khởi tạo.

`start.sh` tạo ngẫu nhiên hai mật khẩu PostgreSQL trong `.local`. Giữ thư mục này cùng bộ cài. Web áp dụng migration khi khởi động. Từ thư mục cài mới, tạo Super Admin **một lần** qua cửa sổ tương tác.

~~~bash
docker compose exec web dotnet MTLInvoice.Web.dll --bootstrap
~~~

Nhập email cá nhân và mật khẩu riêng tại lời nhắc. Dùng ít nhất 12 ký tự, có chữ hoa, chữ thường, số và ký tự đặc biệt. Đăng nhập, ghi khóa TOTP vào ứng dụng xác thực, nhập mã sáu số và kiểm tra lần đăng nhập thứ hai. Không lưu mật khẩu hoặc khóa này trong Git, lịch sử lệnh hay ảnh chụp.

### Truy cập từ máy quản trị và từ mạng nội bộ

Trong lúc cài đặt, có thể mở đường hầm từ máy quản trị bằng lệnh dưới đây. Thay tên người dùng và máy chủ, giữ cửa sổ đó mở và truy cập `http://127.0.0.1:15195`. Dùng hồ sơ trình duyệt riêng khi đồng thời thử các bản trên cùng tên máy.

~~~bash
ssh -N -L 15195:127.0.0.1:5195 user@server
~~~

Khi cho nhân viên truy cập, dùng tên miền HTTPS qua reverse proxy. Người dùng chỉ cần trình duyệt. Cấu hình mặc định chỉ cho phép truy cập loopback.

- **Proxy cùng máy chủ, chạy trực tiếp trên máy** có thể chuyển tiếp tới `http://127.0.0.1:5195`. Nếu proxy nằm trong container, địa chỉ loopback của container thuộc chính container đó.
- **Proxy trên máy ảo khác** không truy cập được loopback máy Ubuntu. Chuẩn bị một đường kết nối riêng được bảo vệ giữa hai máy. Nếu thiết kế dùng IP LAN, chỉ công bố Web trên đúng IP nội bộ, giới hạn nguồn ở tầng mạng tới máy proxy và kiểm chứng từ máy khác. Không chỉ đổi IP đích trong Nginx. Chưa kiểm chứng hạ tầng này với P5. Không mở cổng ứng dụng trực tiếp ra Internet.
- Tại proxy, dùng chứng chỉ hợp lệ, giữ `Host` và ghi đè `X-Forwarded-Proto` theo giao thức thực. Trong `.env` đặt `MTL_TRUSTED_PROXY` bằng IP nguồn thực sự mà Web nhận được sau NAT, `MTL_SECURE_COOKIE=true`. Chạy `docker compose up -d --no-deps --force-recreate --wait web`. Kiểm tra HTTPS, đăng nhập, cookie Secure và tải tệp từ tên miền. Với cấu hình này, HTTP trực tiếp bị từ chối trừ `/healthz`. Không suy ra đăng nhập đã hoạt động chỉ từ healthcheck.

<a id="kho-cu"></a>
## 3. Chuyển từ bản mật khẩu chung trước P1

Bản cũ có kho XML và chỉ mục theo email. P5 cần cơ sở dữ liệu công ty cùng tài khoản cá nhân. Bắt đầu với một công ty. Không dùng chung khóa, volume hay mật khẩu Web cũ với bộ cài mới.

1. Trên hệ thống cũ, trong đợt chuyển đổi đã được duyệt, tắt lịch, chờ quét xong và ngừng ghi. Dùng `sh deploy/backup.sh` **của chính phiên bản cũ**. Cất riêng cấu hình và mã nguồn cũ, ghi lại thư mục backup. Giữ bộ cũ để có thể quay lại. Không đưa bản sao chứa khóa, mật khẩu hoặc DB vào repo.
2. Dựng bộ mới theo mục 2. Trên máy thử được phép dùng dữ liệu này, chỉ lấy thư mục `data/invoices` từ bản sao tin cậy đã kiểm tra. Giữ cả tệp chỉ mục ẩn, XML và Excel. Ví dụ bên dưới giả định bộ sao lưu kiểu `2000886`. Thay đường dẫn tuyệt đối bằng bản sao đã duyệt.

~~~bash
set -eu
cd "$HOME/mtl-invoice-pilot"
src=/duong-dan-tuyet-doi/ban-sao-kho-cu
(cd "$src" && sha256sum -c SHA256SUMS)
test -f "$src/web_password"
test ! -e "$HOME/mtl-history-copy"
mkdir -m 700 "$HOME/mtl-history-copy"
tar --no-same-owner -xzf "$src/volumes.tar.gz" -C "$HOME/mtl-history-copy" data/invoices
test -d "$HOME/mtl-history-copy/data/invoices"
~~~

3. Cho tài khoản `pwuser` trong Web quyền đọc tệp và đi qua thư mục được gắn. Kiểm tra UID/GID bằng `docker compose exec -T web id`. Nếu khác chủ sở hữu, cấp quyền đọc tối thiểu trên bản sao theo chính sách của máy. Không đổi quyền kho gốc. Thêm cấu hình sau vào `compose.override.yaml` tại thư mục bộ mới. Nếu có cấu hình khác, gộp mục `volumes` vào `web` hiện hữu.

~~~yaml
services:
  web:
    volumes:
      - type: bind
        source: ${HOME}/mtl-history-copy/data/invoices
        target: /history
        read_only: true
        bind:
          create_host_path: false
~~~

~~~bash
docker compose config --quiet
docker compose up -d --no-deps --force-recreate --wait web
docker compose exec -T web sh -ec 'test -r /history && test -x /history && test ! -w /history && find /history -type f -name "*.xml" | wc -l'
~~~

4. Tạo công ty với MST chính xác, giữ cả số 0 đầu và hậu tố chi nhánh. Vào **Nhập lịch sử**, chọn nguồn, công ty và **Xem trước**. So với bản kê gốc, ghi nhận tệp thiếu, sai mã băm và nguồn chưa rõ. Chỉ xác nhận ánh xạ sau khi kiểm tra MST. Ánh xạ đã duyệt không đổi chủ qua giao diện.
5. Xem trước lại, nhập hết các lô rồi nhập lại. Lượt lặp phải còn 0 bản mới. So mã băm XML, số hóa đơn, số dòng, tiền trước thuế, thuế và tổng theo tháng lập và loại tiền. Đối chiếu Excel trên cả hai sheet. Xem **Cách ly XML** và **Thư cần xử lý** trước khi giao cho kế toán. Không cộng gộp các báo cáo nguồn nếu một XML có nhiều nguồn.
6. Kho chung cho phép Super Admin tìm theo hộp thư, kể cả khi thư gửi nhầm MST. Chỉ giao **sổ theo công ty** cho kế toán. Kết nối IMAP riêng theo mục 4. Không tự chuyển mật khẩu, quyền, nhật ký, UID hoặc lịch quét từ kho trước P1. Xem [chi tiết nhập kho](P2.md).

## 4. Đưa một công ty vào sử dụng

1. **Super Admin** kiểm tra hồ sơ, MST và email dự kiến. Vào **Cấu hình email**, chọn đúng công ty, nhập máy chủ IMAP, tài khoản và mật khẩu ứng dụng. Thử kết nối TLS cổng 993 tới INBOX, xác nhận MST rồi lưu trong vòng 5 phút. Không nhập mật khẩu qua dòng lệnh. Nếu chỉ dùng OAuth2, cần bổ sung hỗ trợ trước khi kết nối.
2. Để chế độ thủ công, chọn ngày bắt đầu đọc thư và chỉ nhận XML hoặc ZIP đính kèm. Không mở tra cứu qua liên kết khi chưa được phép gửi thông số tới nhà cung cấp. Bấm **Quét ngay**. Trong **Lịch sử quét**, kiểm tra lỗi và quét lặp để xác nhận không tăng số hóa đơn ngoài dự kiến. Không chạy cùng hộp thư ở cả hai kho hoặc hai máy.
3. **Admin công ty** vào **Người dùng** để mời nhân viên. Liên kết mời dùng một lần, chuyển riêng cho đúng người. Không có SMTP gửi tự động. Kế toán được đối soát, tải XML và xuất Excel. Chỉ xem không được tải. Kiểm tra bằng một tài khoản giới hạn trước khi mở rộng quyền. Xem [tài khoản và TOTP](P1.md).
4. Tại **Hóa đơn đầu vào**, thử xuất theo bộ lọc từ trang 2. Kiểm tra đủ mọi trang, ngày lập tăng dần và hai sheet **Hóa đơn**, **Hàng hóa**. Có thể xuất theo hộp thư hoặc công ty. Nhiều tiền tệ được tách thành từng sổ trong ZIP. Liên kết tải có thời hạn 10 phút. Cần xuất lại sau khi bị thu hồi quyền hoặc phiên.
5. Khi đã đối chiếu đúng một kỳ và thử khôi phục thành công, người quản trị mới bật lịch của hộp đã duyệt. Theo dõi lượt tự động đầu tiên. Khi đổi địa chỉ, giữ lịch sử nguồn cũ, kiểm tra và xác nhận nguồn mới. Xem [giao diện](P4.md) và [tiêu chí thí điểm](P5.md).

## 5. Vận hành thường ngày

Chạy trong thư mục bộ cài, cùng tài khoản và cấu hình Compose. Sau mỗi thay đổi, kiểm tra `ps`, `healthz`, đăng nhập và dữ liệu của công ty thử. Thay 5195 bằng cổng thực tế.

~~~bash
cd "$HOME/mtl-invoice-pilot"
docker compose ps
curl -fsS http://127.0.0.1:5195/healthz
docker compose logs --since 30m --tail 120 web db
df -h .
~~~

| Tình huống | Thao tác |
|---|---|
| Hằng ngày | Kiểm tra lần quét gần nhất từng hộp, hàng chờ, cách ly, dung lượng, bản sao và nhật ký thay đổi quyền. Healthcheck chỉ xác nhận Web và kết nối DB. |
| Dừng có kế hoạch | Tắt lịch, chờ lượt cuối hoàn tất, khóa thao tác ghi rồi chạy `docker compose stop`. Dùng `docker compose up -d --wait` để mở lại và kiểm tra lịch. |
| Khởi động lại riêng Web | `docker compose restart web`. Khi đổi `.env` hoặc Compose, dùng `docker compose up -d --wait` để áp dụng cấu hình. |
| Nhân sự nghỉ việc | Gỡ phân công đúng công ty. Super Admin có thể thu hồi phiên hoặc khóa tài khoản ở **Tài khoản hệ thống**. Kiểm tra cả liên kết tải cũ. Tệp đã tải về thiết bị cần được xử lý riêng. |
| Quên mật khẩu | Sau khi xác minh chủ tài khoản, chạy `docker compose exec web dotnet MTLInvoice.Web.dll --reset-code`, nhập email và chuyển mã riêng. Mã có hiệu lực tối đa 30 phút, không đặt lại TOTP. |
| IMAP báo lỗi | Kiểm tra tên máy chủ, đồng hồ, DNS, chứng chỉ, đăng nhập và cổng ra 993. Thử kết nối lại từng hộp. Không bỏ xác minh TLS. |
| Báo cáo bị từ chối | Tải lại bộ lọc nếu sổ vừa thay đổi. Kiểm tra quyền, XML gốc, dung lượng và mã băm trước khi xuất lại. Nếu có chênh lệch, dừng giao báo cáo và lưu bằng chứng. |

<a id="sao-luu"></a>
## 6. Sao lưu từ P1 trở lên

Tắt lịch mới và cũ, đợi không còn lượt chạy, ngừng ghi và chặn người dùng trong cửa sổ bảo trì. Web và DB cần đang chạy khi bắt đầu. Ví dụ sau áp dụng cho bản cài Git. Với gói nén, giữ tệp nguồn và SHA-256 thay cho lệnh ghi commit.

~~~bash
set -eu
cd "$HOME/mtl-invoice-pilot"
test ! -e .local/web_password
test -s .local/db_owner && test -s .local/db_password
docker compose ps
git rev-parse HEAD
docker compose images
sh deploy/backup.sh
~~~

Script dừng Web, tạo thư mục UTC dưới `backups/` và mở lại Web sau khi sao lưu. Có thể dùng `sh deploy/backup.sh --keep-stopped` nếu cần giữ Web dừng sau khi sao lưu thành công. Nếu lỗi, kiểm tra trạng thái thực tế bằng `docker compose ps`. Đừng dùng bản sao chưa hoàn tất. Thay đường dẫn bên dưới bằng thư mục in ở dòng `Backup OK`.

~~~bash
snapshot="$HOME/mtl-invoice-pilot/backups/YYYYMMDD-HHMMSS"
(cd "$snapshot" && sha256sum -c SHA256SUMS && cat format)
~~~

Giữ nguyên `invoice.dump`, `volumes.tar.gz`, `db_owner`, `db_password`, `format` và `SHA256SUMS`. P3 đến P5 dùng nhãn `mtl-invoice-p3`. Lưu riêng commit hoặc gói nguồn, phiên bản image, `.env`, override, cấu hình proxy và bản sao `/history`. Cất bản sao có khóa và mật khẩu trong nơi lưu trữ mã hóa ngoài máy chủ, giới hạn người được lấy. Thử phục hồi trước khi cập nhật. Không dùng `docker compose down -v`, không dọn volume khi xử lý sự cố.

<a id="cap-nhat"></a>
## 7. Cập nhật bản cài Git từ P1 trở lên

Đối với bộ cài từ tệp nén, làm theo [quy trình cập nhật gói](DOCKER.md#cap-nhat). Với Git, thực hiện mục 6 trước. Nếu đã giữ Web dừng sau khi sao lưu, cần mở lại Web trong phạm vi bảo trì và vẫn tắt lịch trước khi gọi `update.sh`.

~~~bash
set -eu
cd "$HOME/mtl-invoice-pilot"
test ! -e .local/web_password
test -s .local/db_owner
test -s .local/db_password
test -n "$(docker compose ps -q db)"
test -n "$(docker compose ps -q web)"
test "$(git branch --show-current)" = codex/p5-acceptance
test -z "$(git status --porcelain)"
git remote get-url origin
git fetch origin
old=$(git rev-parse HEAD)
next=$(git rev-parse origin/codex/p5-acceptance)
git merge-base --is-ancestor "$old" "$next"
printf 'Bản cũ %s\nBản đề nghị %s\n' "$old" "$next"
git log --oneline "$old..$next"
git diff --stat "$old" "$next"
git diff "$old" "$next" -- compose.yaml deploy/ web/Migrations/
~~~

Ghi lại hai mã commit đầy đủ. Nếu giống nhau, không cần cập nhật. Nếu có sửa đổi tại chỗ, nhánh phân kỳ, thay đổi tên dự án, volume hoặc phiên bản PostgreSQL, dừng và đánh giá riêng. Chỉ tiếp tục trong cùng phiên Bash sau khi duyệt thay đổi, sao lưu và phục hồi thử thành công.

~~~bash
set -eu
test "$(git rev-parse HEAD)" = "$old"
test "$old" != "$next"
git merge --ff-only "$next"
docker compose config --quiet
sh deploy/update.sh
docker compose ps
curl -fsS http://127.0.0.1:5195/healthz
docker compose exec -T web dotnet MTLInvoice.Web.dll --check-browser
git rev-parse HEAD
~~~

Script giữ nhãn image cũ, dựng Web mới, dừng Web để tạo thêm một bản sao đồng bộ rồi mở Web mới với cùng DB. Giữ cả hai bản sao cùng commit cũ. Nếu khởi động thất bại, kiểm tra log và theo mục 8. Khi thành công, đối chiếu lại trước khi cho phép ghi và bật lịch. Không tự động lấy mã mới theo lịch.

<a id="phuc-hoi"></a>
## 8. Phục hồi và quay lui

Dùng thư mục mới, tên dự án, nhãn image, cổng và volume trống trên máy thử cô lập. Ngăn kết nối đi tới hệ thống email và cổng hóa đơn thật trước khi mở bản phục hồi. Với bản Git, dùng commit ghi tại thời điểm sao lưu. Ví dụ sau dùng đường dẫn bản sao ngoài bộ cài và mã commit cần thay thế. Không chạy `start.sh` hay bootstrap trước khi phục hồi.

~~~bash
set -eu
cd "$HOME"
umask 022
snapshot=/duong-dan-tuyet-doi/ban-sao-da-xac-minh
revision=THAY_BANG_MA_COMMIT_40_KY_TU
(cd "$snapshot" && sha256sum -c SHA256SUMS)
git clone --no-checkout https://github.com/quangthai87vn/MTL-Invoice.git mtl-invoice-recovery
cd mtl-invoice-recovery
git switch --detach "$revision"
test "$(git rev-parse HEAD)" = "$revision"
test ! -e .local
(umask 077 && set -C && cat > .env <<'ENV'
COMPOSE_PROJECT_NAME=mtl-invoice-recovery
MTL_TAG=recovery
MTL_PORT=5295
MTL_SECURE_COOKIE=false
ENV
)
sh deploy/restore.sh "$snapshot"
docker compose ps
curl -fsS http://127.0.0.1:5295/healthz
~~~

Đăng nhập bằng tài khoản có sẵn và TOTP. Kiểm tra lại phân công, quyền đã thu hồi sau mốc sao lưu, mã băm, tổng từng tháng, số dòng hàng và Excel. Gắn lại bản sao lịch sử chỉ đọc khi cần. Khi phục hồi bằng P5, các phiên trước đó hết hiệu lực và lịch quét cả hai kho được tạm dừng. Nếu phục hồi bằng P4 hoặc cũ hơn, chủ động kiểm tra và tắt lịch kho chung trước khi cho phép mạng.

Nếu cần quay lui, giữ riêng mọi phát sinh sau mốc trước nâng cấp, kể cả XML, phân công và nhật ký. Khôi phục **mã và bản sao trước nâng cấp cùng thời điểm** theo quy trình trên. Không chỉ đổi image rồi chạy trên DB đã nâng cấp. Giữ hệ thống cũ ở chế độ quản trị để đối chiếu, xử lý các quyền đã bị gỡ và nhập bù. Chỉ chuyển điểm truy cập khi có xác nhận, bảo đảm chỉ một hệ thống được ghi và quét. Với bản trước P1, dùng script khôi phục của chính bản đó và bản sao mật khẩu chung tương ứng.
