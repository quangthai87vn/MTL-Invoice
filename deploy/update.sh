#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
container=$(docker compose ps -q web)
[ -n "$container" ] || { echo 'Start the existing Web service before updating.' >&2; exit 1; }
old=$(docker inspect --format '{{.Image}}' "$container")
tag="rollback-$(date -u +%Y%m%d-%H%M%S)"
docker image tag "$old" "mtl-invoice-web:$tag"
printf 'Previous image: mtl-invoice-web:%s\n' "$tag"
docker compose build web
sh deploy/backup.sh --keep-stopped
if docker compose up -d --no-build --wait --wait-timeout 90 web; then
    echo "Update OK. To roll back: MTL_TAG=$tag docker compose up -d --no-build --wait web"
else
    echo 'Startup failed. Trying the previous image.' >&2
    MTL_TAG="$tag" docker compose up -d --no-build --wait --wait-timeout 90 web
    exit 1
fi
