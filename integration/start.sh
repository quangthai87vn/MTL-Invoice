#!/bin/sh
set -eu
if [ ! -s /data/ca.crt ]; then
  # Docker Desktop can move its VM clock backwards after the certificate is
  # generated. Give only this disposable imap.test certificate a small margin.
  umask 077
  tmp=$(mktemp -d)
  : > "$tmp/index"
  echo 01 > "$tmp/serial"
  cat > "$tmp/fixture.cnf" <<EOF
[ca]
default_ca=fixture
[fixture]
database=$tmp/index
serial=$tmp/serial
new_certs_dir=$tmp
default_md=sha256
policy=names
x509_extensions=server
[names]
commonName=supplied
[server]
subjectAltName=DNS:imap.test
extendedKeyUsage=serverAuth
basicConstraints=critical,CA:FALSE
EOF
  openssl req -new -newkey rsa:2048 -nodes -keyout /data/key -out "$tmp/req" -subj "/CN=imap.test" 2>/dev/null
  openssl ca -batch -selfsign -config "$tmp/fixture.cnf" -keyfile /data/key -in "$tmp/req" \
    -startdate "$(date -u -d '1 hour ago' +%Y%m%d%H%M%SZ)" -days 2 -notext -out /data/ca.crt
  openssl verify -CAfile /data/ca.crt -purpose sslserver -verify_hostname imap.test \
    -attime "$(date -u -d '5 minutes ago' +%s)" /data/ca.crt
fi
exec node /fixture/mock.cjs
