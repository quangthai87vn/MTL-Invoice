#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
umask 077
[ -n "$(docker compose ps -q web)" ] || { echo 'Start the Web service before backup.' >&2; exit 1; }
[ -s .local/web_password ] || { echo 'Missing .local/web_password' >&2; exit 1; }
mkdir -p backups
dest="backups/$(date -u +%Y%m%d-%H%M%S)"
mkdir "$dest"
cp .local/web_password "$dest/web_password"
docker compose stop web
trap 'docker compose start web >&2' EXIT
trap 'exit 1' INT TERM
docker compose run --rm --no-deps -T --entrypoint tar web -czf - -C / data keys > "$dest/volumes.tar.gz.tmp"
tar -tzf "$dest/volumes.tar.gz.tmp" > /dev/null
mv "$dest/volumes.tar.gz.tmp" "$dest/volumes.tar.gz"
(cd "$dest" && sha256sum volumes.tar.gz web_password > SHA256SUMS)
echo "Backup OK: $dest"
if [ "${1:-}" = "--keep-stopped" ]; then trap - EXIT; fi
