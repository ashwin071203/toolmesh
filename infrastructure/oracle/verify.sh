#!/usr/bin/env bash
# Verifies a running Oracle deployment: containers, restart policies, TLS,
# redirects, exposed ports, AI services, backups, then a full functional
# end-to-end test (e2e-check.mjs) through the public HTTPS URL.
#
#   bash infrastructure/oracle/verify.sh                 # everything
#   bash infrastructure/oracle/verify.sh --skip-e2e      # infrastructure only
#   E2E_EMAIL=you+e2e@gmail.com bash infrastructure/oracle/verify.sh
#
# The functional test registers a test account and a workspace named
# "E2E check <time>"; it never changes existing data.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file

DOMAIN="$(env_get PUBLIC_DOMAIN)"
BASE="$(env_get PUBLIC_HTTPS_BASE_URL)"
HTTPS_PORT="$(env_get HTTPS_PORT)"; HTTPS_PORT="${HTTPS_PORT:-443}"
HTTP_PORT="$(env_get HTTP_PORT)"; HTTP_PORT="${HTTP_PORT:-80}"
failures=0
fail() { printf '  \033[31m✘\033[0m %s\n' "$*"; failures=$((failures + 1)); }

step "Containers"
while read -r service; do
  id="$(compose ps -a -q "$service")"
  [[ -n "$id" ]] || { fail "$service: no container"; continue; }
  read -r state health exit_code restart < <(docker inspect --format \
    '{{.State.Status}} {{if .State.Health}}{{.State.Health.Status}}{{else}}-{{end}} {{.State.ExitCode}} {{.HostConfig.RestartPolicy.Name}}' "$id")
  case "$service" in
    migrate|ollama-pull)
      [[ "$state" == "exited" && "$exit_code" == "0" ]] && ok "$service completed successfully" || fail "$service: $state (exit $exit_code)" ;;
    *)
      if [[ "$state" != "running" ]]; then fail "$service: $state"
      elif [[ "$health" != "-" && "$health" != "healthy" ]]; then fail "$service: $health"
      elif [[ "$restart" != "unless-stopped" && "$restart" != "always" ]]; then fail "$service: restart policy '$restart'"
      else ok "$service running$([[ "$health" == "-" ]] || echo ", $health") (restart: $restart)"; fi ;;
  esac
done < <(compose config --services)

step "Public TLS certificate"
cert="$(echo | openssl s_client -connect "127.0.0.1:$HTTPS_PORT" -servername "$DOMAIN" 2>/dev/null | openssl x509 -noout -issuer -enddate -ext subjectAltName 2>/dev/null || true)"
if [[ -z "$cert" ]]; then fail "No certificate served on port $HTTPS_PORT"
else
  issuer="$(grep -i '^issuer' <<<"$cert" | sed 's/^issuer= *//')"
  expiry="$(grep -i '^notAfter' <<<"$cert" | cut -d= -f2)"
  if grep -qi "let's encrypt\|O = Let's Encrypt\|CN *= *[ER][0-9]" <<<"$issuer"; then ok "Let's Encrypt certificate, expires $expiry"
  else fail "Certificate is not from Let's Encrypt yet (issuer: $issuer). Run: sudo bash infrastructure/oracle/certificates.sh letsencrypt"; fi
  grep -q "DNS:$DOMAIN" <<<"$cert" && ok "Certificate covers $DOMAIN" || fail "Certificate does not list $DOMAIN"
fi
if systemctl is-active --quiet certbot.timer 2>/dev/null; then ok "certbot.timer active (automatic renewal)"; else warn "certbot.timer not active"; fi

step "HTTP redirect and ACME path"
location="$(curl -s -o /dev/null -w '%{redirect_url}' -H "Host: $DOMAIN" "http://127.0.0.1:$HTTP_PORT/some/path?x=1")"
[[ "$location" == "$BASE/some/path?x=1" ]] && ok "http:// redirects to $BASE" || fail "Unexpected redirect: '$location'"

step "Ports reachable from outside"
if command -v ss >/dev/null; then
  exposed="$(ss -H -tln | awk '{print $4}' | grep -v -E '^(127\.|\[::1\]|\[?::ffff:127\.)' \
    | sed -E 's/.*:([0-9]+)$/\1/' | sort -un | grep -v -x -E '22|80|443|53' || true)"
  if [[ -n "$exposed" ]]; then fail "Unexpected public listeners: $(tr '\n' ' ' <<<"$exposed")"
  else ok "Only 22, 80 and 443 listen on public interfaces"; fi
fi

step "AI services"
compose exec -T api curl -fsS http://embeddings:80/health >/dev/null && ok "Embeddings server healthy" || fail "Embeddings server not reachable"
model="$(env_get Knowledge__Chat__Model)"; model="${model:-llama3.2}"
if compose exec -T ollama ollama list 2>/dev/null | awk 'NR>1 {print $1}' | grep -q "^${model}"; then ok "Ollama has $model"
else fail "Ollama model $model missing"; fi
start=$(date +%s)
reply="$(compose exec -T api curl -fsS --max-time 240 http://ollama:11434/api/generate \
  -d "{\"model\":\"$model\",\"prompt\":\"Reply with the single word: ready\",\"stream\":false,\"options\":{\"num_predict\":8}}" 2>/dev/null \
  | sed -n 's/.*"response":"\([^"]*\)".*/\1/p')"
[[ -n "$reply" ]] && ok "Ollama generated \"$reply\" in $(( $(date +%s) - start ))s" || fail "Ollama generation failed"

step "Backups"
[[ -f /etc/cron.d/toolmesh-backup ]] && ok "Daily backup cron installed" || warn "Backup cron not installed (sudo bash infrastructure/oracle/backup.sh install)"
[[ -f /etc/cron.d/toolmesh-duckdns ]] && ok "DuckDNS refresh cron installed" || warn "DuckDNS cron not installed"
[[ -f /etc/cron.d/toolmesh-watchdog ]] && ok "Watchdog cron installed (restarts unhealthy containers)" || warn "Watchdog not installed (sudo bash infrastructure/oracle/watchdog.sh install)"
backup_root="$(env_get BACKUP_DIR)"; backup_root="${backup_root:-/var/backups/toolmesh}"
latest="$(ls -1d "$backup_root"/20*Z 2>/dev/null | tail -n1 || true)"
[[ -n "$latest" ]] && ok "Latest backup: $latest" || warn "No backup taken yet"

if [[ "${1:-}" != "--skip-e2e" ]]; then
  step "Functional end-to-end test through $BASE"
  email="${E2E_EMAIL:-}"
  if [[ -z "$email" ]]; then
    from="$(env_get SMTP_FROM)"
    email="${from%@*}+toolmesh-e2e-$(date +%s)@${from#*@}"
  fi
  # The container resolves the public name to this host so the check also
  # works where the cloud network does not hairpin to the server's own IP.
  docker run --rm --add-host "$DOMAIN:host-gateway" \
    -v "$ORACLE_DIR:/check:ro" node:24-alpine \
    node /check/e2e-check.mjs "$BASE" run "$email" | tee /tmp/toolmesh-e2e.log || failures=$((failures + 1))
fi

echo
if (( failures == 0 )); then ok "All checks passed for $BASE"; else die "$failures check(s) failed."; fi
