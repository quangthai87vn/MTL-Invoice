#!/bin/sh
set -eu
if [ ! -s /data/ca.crt ]; then
  openssl req -x509 -newkey rsa:2048 -nodes -keyout /data/key -out /data/ca.crt -subj "/CN=imap.test" -addext "subjectAltName=DNS:imap.test" -days 2 2>/dev/null
fi
exec node /fixture/mock.cjs
