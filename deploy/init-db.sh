#!/bin/sh
set -eu
export INVOICE_PASSWORD="$(cat /run/secrets/db_password)"
psql -v ON_ERROR_STOP=1 --username postgres --dbname invoice <<'SQL'
\getenv app_password INVOICE_PASSWORD
CREATE ROLE invoice_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE PASSWORD :'app_password';
REVOKE ALL ON DATABASE invoice FROM PUBLIC;
GRANT CONNECT ON DATABASE invoice TO invoice_app;
GRANT USAGE, CREATE ON SCHEMA public TO invoice_app;
SQL
unset INVOICE_PASSWORD
