#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
umask 077
[ -n "$(docker compose ps -q web)" ] || { echo 'Start the Web service before backup.' >&2; exit 1; }
[ -s .local/db_owner ] && [ -s .local/db_password ] && [ -n "$(docker compose ps -q db)" ] ||
    { echo 'Backup needs both DB secrets and a running DB.' >&2; exit 1; }
mkdir -p backups
dest="backups/$(date -u +%Y%m%d-%H%M%S)"
mkdir "$dest"
cp .local/db_owner .local/db_password "$dest/"
docker compose stop web
trap 'docker compose start web >&2' EXIT
trap 'exit 1' INT TERM
schema=$(docker compose exec -T db psql -U postgres -d invoice -Atc 'SELECT "MigrationId" FROM "__EFMigrationsHistory" ORDER BY "MigrationId" DESC LIMIT 1')
case "$schema" in
    *_SystemGovernance) echo mtl-invoice-p6 ;;
    *_InvoiceBooks) echo mtl-invoice-p3 ;;
    *_CompanyIntake) echo mtl-invoice-p2 ;;
    *_InitialAccess) echo mtl-invoice-p1 ;;
    *) echo "Unknown schema: $schema" >&2; exit 1 ;;
esac > "$dest/format"
docker compose exec -T db pg_dump -U postgres -Fc invoice > "$dest/invoice.dump"
docker compose exec -T db pg_restore -l < "$dest/invoice.dump" > /dev/null
docker compose run --rm --no-deps -T --entrypoint tar web -czf - -C / data keys > "$dest/volumes.tar.gz.tmp"
tar -tzf "$dest/volumes.tar.gz.tmp" > /dev/null
mv "$dest/volumes.tar.gz.tmp" "$dest/volumes.tar.gz"
(cd "$dest" && sha256sum format volumes.tar.gz invoice.dump db_owner db_password > SHA256SUMS)
echo "Backup OK: $dest"
if [ "${1:-}" = "--keep-stopped" ]; then trap - EXIT; fi
