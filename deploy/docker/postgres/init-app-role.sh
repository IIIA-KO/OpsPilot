#!/bin/bash
# Creates the two roles of OpsPilot: opspilot owns the database and migrates it, opspilot_app is for the API and the
# Worker. "migrate" gives opspilot_app its permissions, so it runs after this. Neither role is a superuser.
# PostgreSQL runs this on an empty volume. Running it again is safe, and an older installation needs it once:
#   docker compose exec postgres bash /docker-entrypoint-initdb.d/init-app-role.sh
set -euo pipefail
: "${POSTGRES_PASSWORD:?}" "${POSTGRES_APP_PASSWORD:?}"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname "$POSTGRES_DB" <<'SQL'
\getenv owner_password POSTGRES_PASSWORD
\getenv app_password POSTGRES_APP_PASSWORD
SELECT to_regrole('opspilot') IS NULL AS no_owner, to_regrole('opspilot_app') IS NULL AS no_app, rolsuper AS superuser
FROM pg_roles WHERE rolname = current_user \gset
\if :no_owner
CREATE ROLE opspilot LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION;
\endif
\if :no_app
CREATE ROLE opspilot_app LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION;
\endif
ALTER ROLE opspilot PASSWORD :'owner_password';
ALTER ROLE opspilot_app PASSWORD :'app_password';
\if :superuser
ALTER DATABASE opspilot OWNER TO opspilot;
-- Without a password the superuser can sign in only from inside the container.
ALTER ROLE CURRENT_USER PASSWORD NULL;
\else
-- The administrator of a managed database is no superuser and must belong to a role to give it a database.
GRANT opspilot TO CURRENT_USER;
ALTER DATABASE opspilot OWNER TO opspilot;
\endif
SQL
