#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
[ -s .local/db_owner ] && [ -s .local/db_password ] && [ -n "$(docker compose ps -q db)" ] ||
    { echo 'P1 or later updates only. Do not upgrade pre-P1 volumes in place.' >&2; exit 1; }
container=$(docker compose ps -q web)
[ -n "$container" ] || { echo 'Start the existing Web service before updating.' >&2; exit 1; }
old=$(docker inspect --format '{{.Image}}' "$container")
tag="rollback-$(date -u +%Y%m%d-%H%M%S)"
docker image tag "$old" "mtl-invoice-web:$tag"
printf 'Previous image: mtl-invoice-web:%s\n' "$tag"
docker compose build web
sh deploy/backup.sh --keep-stopped
if docker compose up -d --no-deps --no-build --wait --wait-timeout 90 web; then
    echo 'Update OK. Retain the backup and matching source package.'
else
    docker compose stop web
    echo 'Startup failed. Check logs and recover the matching backup in a fresh project before switching back.' >&2
    exit 1
fi
