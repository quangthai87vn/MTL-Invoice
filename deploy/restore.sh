#!/bin/sh
# Restore a trusted backup to a fresh Docker Compose project only.
set -eu
[ "$#" = 1 ] || { echo 'Usage: sh deploy/restore.sh /path/to/backup-directory' >&2; exit 1; }
src=$(cd "$1" && pwd)
cd "$(dirname "$0")/.."
umask 077
(cd "$src" && sha256sum --check SHA256SUMS)
[ -s "$src/web_password" ] && [ -s "$src/volumes.tar.gz" ] || exit 1
[ ! -e .local/web_password ] || { echo 'A Web password already exists. Use a fresh install directory.' >&2; exit 1; }
mkdir -p .local
chmod 700 .local
cp "$src/web_password" .local/web_password
chmod 444 .local/web_password
docker compose build web
docker compose run --rm --no-deps -T --entrypoint sh web -ec '
    if [ -n "$(ls -A /data)" ] || [ -n "$(ls -A /keys)" ]; then
        echo "Refusing to overwrite existing volumes." >&2
        exit 1
    fi
    tar --no-same-owner --no-overwrite-dir -xzf - -C / data keys
' < "$src/volumes.tar.gz"
docker compose up -d --no-build --wait web
