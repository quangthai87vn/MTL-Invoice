#!/bin/sh
set -eu
cd "$(dirname "$0")/.."
mkdir -p .local
chmod 700 .local
if [ ! -e .local/web_password ]; then
    (umask 077; openssl rand -base64 30 > .local/web_password.tmp)
    mv .local/web_password.tmp .local/web_password
fi
[ -f .local/web_password ] && [ -s .local/web_password ] || { echo "Check .local/web_password" >&2; exit 1; }
# The host folder is private. The non-root container needs to read the mounted file.
chmod 444 .local/web_password
docker compose up -d --build --wait
printf '%s\n' 'MTL Invoice Web - password in .local/web_password'
