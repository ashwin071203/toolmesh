#!/usr/bin/env bash
# Self-healing for the Oracle deployment. Docker's "unless-stopped" policy
# restarts containers that crash, but not ones that hang and turn unhealthy.
# This watchdog covers that gap and keeps the server tidy.
#
#   sudo bash infrastructure/oracle/watchdog.sh install  # run every 5 minutes (cron)
#   sudo bash infrastructure/oracle/watchdog.sh run      # one pass now
#
# Each pass:
#   * restarts the Docker service if it stopped responding,
#   * restarts any ToolMesh container whose health check reports "unhealthy",
#   * starts the stack again (without rebuilding) if the public HTTPS
#     endpoint stops answering,
#   * removes unused images and build cache when the disk is over 85% full.
# It does nothing while deploy.sh or restore.sh is running (maintenance flag).
# Actions are logged to /var/log/toolmesh-watchdog.log.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file

log() { printf '%s %s\n' "$(date -u +%FT%TZ)" "$*"; }

run_pass() {
  if maintenance_active; then return 0; fi

  if ! timeout 30 docker info >/dev/null 2>&1; then
    log "Docker is not responding; restarting the docker service"
    systemctl restart docker
    sleep 30
  fi

  local id name
  while read -r id name; do
    [[ -n "$id" ]] || continue
    log "$name is unhealthy; restarting it"
    docker restart "$id" >/dev/null
  done < <(docker ps --filter "label=com.docker.compose.project=$COMPOSE_PROJECT" \
             --filter health=unhealthy --format '{{.ID}} {{.Names}}')

  local https_port domain
  https_port="$(env_get HTTPS_PORT)"; https_port="${https_port:-443}"
  domain="$(env_get PUBLIC_DOMAIN)"
  if ! curl -fsSk --max-time 15 --resolve "$domain:$https_port:127.0.0.1" \
       "https://$domain:$https_port/healthz" >/dev/null 2>&1; then
    log "https://$domain/healthz is not answering; starting the stack"
    compose up -d --no-build >/dev/null 2>&1 || log "compose up failed; see: docker compose ... ps"
  fi

  local used
  used="$(df --output=pcent / | tail -n1 | tr -dc '0-9')"
  if (( used > 85 )); then
    log "Disk ${used}% full; removing unused images and build cache (volumes are never touched)"
    docker image prune -af >/dev/null 2>&1 || true
    docker builder prune -af >/dev/null 2>&1 || true
  fi
}

case "${1:-run}" in
  run)
    require_root
    run_pass
    ;;
  install)
    require_root
    cat > /etc/cron.d/toolmesh-watchdog <<CRON
# Restarts unhealthy ToolMesh containers (see infrastructure/oracle/watchdog.sh).
*/5 * * * * root /usr/bin/env bash $ORACLE_DIR/watchdog.sh run >>/var/log/toolmesh-watchdog.log 2>&1
CRON
    chmod 644 /etc/cron.d/toolmesh-watchdog
    cat > /etc/logrotate.d/toolmesh <<'ROTATE'
/var/log/toolmesh-*.log {
    weekly
    rotate 8
    compress
    missingok
    notifempty
    copytruncate
}
ROTATE
    ok "Watchdog scheduled every 5 minutes (/etc/cron.d/toolmesh-watchdog, log /var/log/toolmesh-watchdog.log)"
    ;;
  *) die "Usage: $0 run|install" ;;
esac
