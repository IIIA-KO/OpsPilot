#!/bin/bash
# Checks a public demo from outside: bash deploy/demo/check-public.sh https://ADDRESS
# It uses up the sign-ins of your address for one minute.
set -euo pipefail
address="${1:?Give the address of the demo, for example https://demo.example.com}"
work=$(mktemp -d)
trap 'rm -r "$work"' EXIT

fail() { echo "FAILED: $1" >&2; exit 1; }
status() { curl --silent --show-error --max-time 20 --output "$work/body" --write-out '%{http_code}' "$@"; }

for ((i = 0; i < 30; i++)); do
  [ "$(status "$address/" || true)" != 200 ] || break
  sleep 5
done
[ "$(status --dump-header "$work/headers" "$address/")" = 200 ] || fail "the start page does not answer"
grep -qi '^strict-transport-security:' "$work/headers" || fail "the API does not know that visitors use HTTPS"
grep -qi '^content-security-policy:' "$work/headers" || fail "the security headers are missing"
echo "ok: the start page answers over HTTPS with its security headers"

if [[ "$address" == https://* ]]; then
  [[ "$(status "http://${address#https://}/")" =~ ^30[1278]$ ]] || fail "plain HTTP is not redirected"
  echo "ok: plain HTTP is redirected"
fi

for path in /health /health/ready /HEALTH/live /%68ealth/live //health/live /x/../health/ready /./health/live; do
  [ "$(status --path-as-is "$address$path")" != 200 ] || ! grep -qi '"status"\|^healthy' "$work/body" || fail "$path is public"
done
echo "ok: the health checks are private"

token() {
  status --cookie-jar "$work/cookies" --cookie "$work/cookies" "$address/api/v1/auth/antiforgery" > /dev/null
  sed -n 's/.*"token":"\([^"]*\)".*/\1/p' "$work/body"
}
sign_in() {
  status --cookie-jar "$work/cookies" --cookie "$work/cookies" --request POST --header "X-CSRF-TOKEN: $(token)" "$@" "$address/api/v1/auth/demo"
}
[ "$(sign_in)" = 200 ] || fail "a visitor cannot sign in"
[ "$(status --cookie "$work/cookies" "$address/api/v1/auth/me")" = 200 ] || fail "the sign-in does not last"
echo "ok: a visitor signs in"

# Every attempt claims to come from somewhere else. They must still count as one visitor.
limited=false
for ((i = 1; i <= 15; i++)); do
  [ "$(sign_in --header "X-Forwarded-For: 192.0.2.$i")" != 429 ] || { limited=true; break; }
done
[ "$limited" = true ] || fail "a visitor gets around the limits with an invented address"
echo "ok: an invented address does not get around the limits"
