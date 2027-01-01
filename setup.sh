#!/usr/bin/env bash
# Runs OpsPilot with the sample shop on your own computer. For a server, see the page "Run it for your team".
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")"

key=secrets/credential_encryption_key

usage() {
  cat <<'TEXT'
Usage: ./setup.sh [command]

  start     Create the password and the key if they are missing, and start OpsPilot (default)
  code      Create a new setup code for the first account
  status    Show what is running
  stop      Stop OpsPilot. Accounts and investigations stay
  prepare   Create the password and the key only, without starting anything
  compose   Run any other "docker compose" command, for example: ./setup.sh compose logs api
TEXT
}

fail() {
  echo >&2
  printf '%s\n' "$@" >&2
  exit 1
}

compose() {
  local files=(-f docker-compose.yml -f docker-compose.dev.yml)
  [ ! -f docker-compose.override.yml ] || files+=(-f docker-compose.override.yml)
  docker compose "${files[@]}" --profile demo "$@"
}

check_docker() {
  command -v docker > /dev/null ||
    fail "Docker is not installed. Get it from https://docs.docker.com/get-started/get-docker/"
  docker info > /dev/null 2>&1 ||
    fail "Docker does not answer. Start Docker Desktop or the Docker service, and run this again."

  local version major minor patch
  version="$(docker compose version --short 2> /dev/null || true)"
  version="${version#v}"
  IFS=.- read -r major minor patch _ <<< "${version:-0.0.0}"
  patch="${patch%%[^0-9]*}"
  ((major > 2 || (major == 2 && (minor > 24 || (minor == 24 && ${patch:-0} >= 4))))) ||
    fail "OpsPilot needs Docker Compose 2.24.4 or newer. You have: ${version:-none}."
}

has_password() {
  [ -f .env ] && grep -Eq "^$1=." .env
}

add_password() {
  [ -f .env ] || (umask 077 && cp .env.example .env)
  local rest
  rest="$(grep -v "^$1=" .env || true)"
  printf '%s=%s\n%s\n' "$1" "$(openssl rand -hex 24)" "$rest" > .env
  echo "Created $1 in .env"
}

has_database() {
  command -v docker > /dev/null && [ -n "$(docker volume ls --quiet \
    --filter "label=com.docker.compose.project=${COMPOSE_PROJECT_NAME:-opspilot}" \
    --filter "label=com.docker.compose.volume=postgres_data" 2> /dev/null)" ]
}

prepare() {
  command -v openssl > /dev/null || fail "openssl is not installed. Install it with your package manager."

  if ! has_password POSTGRES_PASSWORD; then
    has_database && fail "There is already a database, but .env has no password for it." \
      "Put the old password after POSTGRES_PASSWORD= in .env."
    add_password POSTGRES_PASSWORD
  fi
  has_password POSTGRES_APP_PASSWORD || add_password POSTGRES_APP_PASSWORD
  chmod 600 .env

  if [ ! -s "$key" ]; then
    has_database && fail "There is already a database, but $key is missing." \
      "Put the old key back. If it is lost, create a new one as the installation guide shows," \
      "and enter the passwords and AI keys in OpsPilot again."
    mkdir -p secrets
    chmod 700 secrets
    openssl rand -base64 32 > "$key"
    # On Linux, the program in the container reads the file as another user. The folder stays closed to others.
    chmod 644 "$key"
    echo "Created the encryption key in $key"
  fi
}

create_code() {
  compose run --rm --no-deps migrate create-setup-code
}

start() {
  check_docker
  prepare
  if has_database; then
    # A database from an older version has no role for the API and the Worker yet.
    if ! compose up --detach --wait --wait-timeout 60 postgres ||
      ! compose exec -T postgres bash /docker-entrypoint-initdb.d/init-app-role.sh > /dev/null; then
      fail "The database did not start, or its roles could not be updated. The message above says why."
    fi
  fi
  echo "Starting OpsPilot. The first start builds it and takes a few minutes."
  compose up --detach --build --wait --wait-timeout 180 ||
    fail "OpsPilot did not start. The message above says why." \
      "\"port is already allocated\": another program uses this port. Stop it and run this again." \
      "Anything else: see the page \"Solve problems\", or run ./setup.sh status."

  local answer
  echo
  if answer="$(create_code 2>&1)"; then
    grep '^Setup code:' <<< "$answer"
    echo "Open http://localhost:8080 and enter this code. It works once, within 24 hours."
  elif [[ "$answer" == *"A workspace exists already"* ]]; then
    echo "OpsPilot is running. Open http://localhost:8080 and sign in."
  else
    fail "OpsPilot is running, but it did not create a setup code:" "$answer"
  fi
}

case "${1:-start}" in
  start) start ;;
  code) check_docker && create_code ;;
  status) check_docker && compose ps --all ;;
  stop) check_docker && compose down ;;
  prepare) check_docker && prepare ;;
  compose)
    shift
    compose "$@"
    ;;
  help | -h | --help) usage ;;
  *)
    usage >&2
    exit 2
    ;;
esac
