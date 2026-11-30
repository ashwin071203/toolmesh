#!/usr/bin/env bash
# Builds and (re)starts the whole ToolMesh stack, then waits until it is healthy.
# Database migrations run automatically (the "migrate" job) before the API starts;
# they only apply pending EF Core migrations and never drop data.
#
#   bash infrastructure/oracle/deploy.sh            # build + start / update
#   bash infrastructure/oracle/deploy.sh --no-build # restart with existing images
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file
for key in PUBLIC_HTTPS_BASE_URL POSTGRES_PASSWORD REDIS_PASSWORD MINIO_ROOT_PASSWORD \
           JWT_SIGNING_KEY IntegrationCredentials__EncryptionKey API_TLS_CERT_PASSWORD \
           GRAFANA_ADMIN_PASSWORD SMTP_HOST SMTP_FROM; do
  require_value "$key"
done

CERTS="$(cert_dir)"
for file in ca.crt api.pfx frontend.crt frontend.key; do
  [[ -f "$CERTS/$file" ]] || die "$CERTS/$file is missing. Run: sudo bash infrastructure/oracle/certificates.sh bootstrap"
done

maintenance_begin

build_flag="--build"
[[ "${1:-}" == "--no-build" ]] && build_flag=""

step "Validating the Compose configuration"
compose config --quiet
ok "docker-compose.yml + docker-compose.https.yml + docker-compose.oracle.yml are valid"

step "Building and starting containers (first build on Ampere A1 takes about 10-20 minutes)"
# shellcheck disable=SC2086
compose up -d $build_flag

wait_healthy() {
  local service="$1" timeout="$2" waited=0 status
  while (( waited < timeout )); do
    status="$(docker inspect --format '{{if .State.Health}}{{.State.Health.Status}}{{else}}{{.State.Status}}{{end}}' \
      "$(compose ps -q "$service")" 2>/dev/null || echo missing)"
    if [[ "$status" == "healthy" ]]; then ok "$service is healthy"; return 0; fi
    sleep 5; waited=$((waited + 5))
  done
  compose logs --tail 60 "$service" >&2 || true
  die "$service did not become healthy within ${timeout}s (last status: $status)."
}

step "Waiting for services"
wait_healthy postgres 180
wait_healthy redis 120
wait_healthy minio 180
wait_healthy api 600
wait_healthy frontend 300

step "Waiting for the chat model download (llama3.2 is about 2 GB)"
pull_id="$(compose ps -a -q ollama-pull)"
waited=0
while [[ "$(docker inspect --format '{{.State.Status}}' "$pull_id")" == "running" ]] && (( waited < 1800 )); do
  sleep 10; waited=$((waited + 10))
done
exit_code="$(docker inspect --format '{{.State.ExitCode}}' "$pull_id")"
if [[ "$exit_code" == "0" ]]; then
  ok "Chat model ready: $(compose exec -T ollama ollama list | awk 'NR>1 {print $1, $3, $4}' | paste -sd ', ')"
else
  compose logs --tail 20 ollama-pull >&2
  warn "Model download did not finish (exit $exit_code). Retry with: docker compose ... up -d ollama-pull"
fi

step "Embeddings server"
for _ in $(seq 1 60); do
  if compose exec -T api curl -fsS http://embeddings:80/health >/dev/null 2>&1; then ok "Embeddings server is ready"; break; fi
  sleep 10
done

step "Running containers"
compose ps --format 'table {{.Service}}\t{{.Status}}'
echo
ok "ToolMesh is running at $(env_get PUBLIC_HTTPS_BASE_URL)"
