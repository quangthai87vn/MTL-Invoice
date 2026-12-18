#!/bin/sh
# Restore a trusted backup to a fresh Docker Compose project only.
set -eu
[ "$#" = 1 ] || { echo 'Usage: sh deploy/restore.sh /path/to/backup-directory' >&2; exit 1; }
src=$(cd "$1" && pwd)
cd "$(dirname "$0")/.."
umask 077
case "$(cat "$src/format")" in
    mtl-invoice-p1|mtl-invoice-p2|mtl-invoice-p3|mtl-invoice-p6) ;;
    *) echo 'Use the matching backup version.' >&2; exit 1 ;;
esac
(cd "$src" && sha256sum format volumes.tar.gz invoice.dump db_owner db_password | cmp - SHA256SUMS)
[ ! -e .local ] || { echo 'Use a fresh install directory.' >&2; exit 1; }
. ./deploy/fresh.sh
mkdir -m 700 .local
cp "$src/db_owner" "$src/db_password" .local/
chmod 444 .local/db_owner .local/db_password
docker compose build web
docker compose run --rm --no-deps -T --entrypoint sh web -ec '
    if [ -n "$(ls -A /data)" ] || [ -n "$(ls -A /keys)" ]; then
        echo "Refusing to overwrite existing volumes." >&2
        exit 1
    fi
    tar --no-same-owner --no-overwrite-dir -xzf - -C / data keys
    # Only the application can decrypt the legacy scheduler preferences.
    touch /data/.pause-legacy-after-restore
' < "$src/volumes.tar.gz"
docker compose up -d --wait db
docker compose exec -T db pg_restore -U postgres --exit-on-error --single-transaction -d invoice < "$src/invoice.dump"
# Don't revive old sessions, outstanding invitations or password reset codes.
docker compose exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d invoice <<'SQL'
BEGIN;
DELETE FROM "Sessions";
UPDATE "Invitations" SET "Closed"=now() WHERE "Closed" IS NULL;
UPDATE "AspNetUsers" SET "SecurityStamp"=gen_random_uuid()::text;
SELECT to_regclass('public."Exports"') IS NOT NULL AS has_exports \gset
\if :has_exports
UPDATE "Exports" SET "Expires"=now() WHERE "Expires">now();
\endif
-- A recovered copy must not poll the same inbox as the original.
SELECT to_regclass('public."Mailboxes"') IS NOT NULL AS has_intake \gset
\if :has_intake
UPDATE "Runs" SET "FinishedAt"=now(), "State"='Cancelled' WHERE "FinishedAt" IS NULL;
UPDATE "Mailboxes" SET "Paused"=true, "NextAt"=NULL WHERE "RetiredAt" IS NULL;
UPDATE "Companies" SET "Status"='Paused' WHERE "Status"='Connected';
\endif
COMMIT;
SQL
docker compose up -d --no-build --wait web
