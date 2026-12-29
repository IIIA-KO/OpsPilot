#!/usr/bin/env bash
# Starts an isolated copy of OpsPilot, runs the browser tests against it and removes the copy.
# It never reads .env and never touches the containers or volumes of a normal installation.
set -euo pipefail

web="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
root="$(cd "$web/../.." && pwd)"
work="$(mktemp -d)"
export E2E_KEY_FILE="$work/key"
openssl rand -base64 32 | tr -d '\n' > "$E2E_KEY_FILE"
chmod 644 "$E2E_KEY_FILE"
POSTGRES_PASSWORD="$(openssl rand -hex 24)"
export POSTGRES_PASSWORD
export Security__AiEndpoints__AllowedHosts__0=host.docker.internal
export E2E_COMPOSE="docker compose -p opspilot-e2e --project-directory $(printf %q "$root") --env-file /dev/null \
-f $(printf %q "$root/docker-compose.yml") -f $(printf %q "$root/docker-compose.dev.yml") \
-f $(printf %q "$web/e2e/compose.yml") --profile demo"

compose() { eval "$E2E_COMPOSE \"\$@\""; }
cleanup() {
  if ! compose down --volumes > "$work/down.log" 2>&1; then
    cat "$work/down.log" >&2
    echo "The test containers were not removed. Project: opspilot-e2e" >&2
  fi
  rm -f "$E2E_KEY_FILE" "$work/down.log"
  rmdir "$work"
}
trap cleanup EXIT

compose build --quiet
compose up --detach --no-build --wait --wait-timeout 120
cd "$web"
pnpm exec playwright test "$@"
