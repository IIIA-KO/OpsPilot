#!/usr/bin/env bash
# Starts an isolated copy of OpsPilot, runs the browser tests against it and removes the copy.
# e2e/run.sh tests a normal installation, e2e/run.sh demo the public demo with recordings and e2e/run.sh demo-live
# the demo with real incidents. More arguments go to Playwright.
# It never reads .env and never touches the containers or volumes of a normal installation.
set -euo pipefail

web="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
root="$(cd "$web/../.." && pwd)"
overlay=docker-compose.dev.yml
isolated=compose.yml
profile="--profile demo"
export E2E_NAME=opspilot
project=opspilot-e2e
if [ "${1:-}" = demo ] || [ "${1:-}" = demo-live ]; then
  E2E_NAME="$1"
  shift
  overlay="docker-compose.$E2E_NAME.yml"
  isolated="$E2E_NAME.compose.yml"
  profile=""
  project="opspilot-e2e-$E2E_NAME"
fi

work="$(mktemp -d)"
export E2E_KEY_FILE="$work/key"
openssl rand -base64 32 | tr -d '\n' > "$E2E_KEY_FILE"
chmod 644 "$E2E_KEY_FILE"
POSTGRES_PASSWORD="$(openssl rand -hex 24)"
POSTGRES_APP_PASSWORD="$(openssl rand -hex 24)"
export POSTGRES_PASSWORD POSTGRES_APP_PASSWORD
export Security__AiEndpoints__AllowedHosts__0=host.docker.internal
export E2E_COMPOSE="docker compose -p $project --project-directory $(printf %q "$root") --env-file /dev/null \
-f $(printf %q "$root/docker-compose.yml") -f $(printf %q "$root/$overlay") \
-f $(printf %q "$web/e2e/$isolated") $profile"

compose() { eval "$E2E_COMPOSE \"\$@\""; }
cleanup() {
  if ! compose down --volumes > "$work/down.log" 2>&1; then
    cat "$work/down.log" >&2
    echo "The test containers were not removed. Project: $project" >&2
  fi
  rm -f "$E2E_KEY_FILE" "$work/down.log"
  rmdir "$work"
}
trap cleanup EXIT

compose build --quiet
compose up --detach --no-build --wait --wait-timeout 120
cd "$web"
pnpm exec playwright test "$@"
