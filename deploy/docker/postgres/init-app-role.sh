#!/bin/bash
# Runs once, on an empty volume: gives the application its own role that owns the database and is not a superuser.
# The superuser keeps no password, so it can sign in only from inside the container.
set -euo pipefail

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
\getenv app_password POSTGRES_PASSWORD
CREATE ROLE opspilot LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION PASSWORD :'app_password';
ALTER DATABASE opspilot OWNER TO opspilot;
ALTER ROLE CURRENT_USER PASSWORD NULL;
SQL
