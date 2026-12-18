#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
umask 077
[ ! -e .local/web_password ] || { echo 'Pre-P1 install. Use a separate project and folder.' >&2; exit 1; }
mkdir -p .local
chmod 700 .local
if [ ! -e .local/db_owner ] && [ ! -e .local/db_password ]; then
    . ./deploy/fresh.sh
    for file in .local/db_owner .local/db_password; do
        value=$(openssl rand -hex 32)
        (set -C; printf '%.64s' "$value" > "$file")
        unset value
    done
fi
for file in .local/db_owner .local/db_password; do
    [ -f "$file" ] && [ "$(wc -c < "$file")" -ge 24 ] || { echo "Check $file" >&2; exit 1; }
    chmod 444 "$file"
done
docker compose up -d --build --wait
printf '%s\n' 'First Super Admin only: docker compose exec web dotnet MTLInvoice.Web.dll --bootstrap'
