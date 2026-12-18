#!/bin/sh
# Only for integration/test.ps1, on disposable fixture volumes.
set -eu
test -f /fixture/p0-check.cjs
cd /backup
case "$1" in
  backup)
    test ! -e volumes.tar.gz
    (cd / && find data keys -type f -exec sha256sum {} +) > files.sha256
    tar -czf volumes.tar.gz -C / data keys
    sha256sum volumes.tar.gz files.sha256 > archive.sha256
    ;;
  restore)
    sha256sum -c archive.sha256
    cd /
    test -z "$(ls -A data)"
    test -z "$(ls -A keys)"
    tar --no-same-owner --no-overwrite-dir -xzf /backup/volumes.tar.gz data keys
    sha256sum --quiet -c /backup/files.sha256
    wc -l /backup/files.sha256
    ;;
  *) exit 2 ;;
esac
