#!/usr/bin/env bash
# Backups for the Oracle deployment. Read-only for the running stack.
#
#   sudo bash infrastructure/oracle/backup.sh run      # one backup now
#   sudo bash infrastructure/oracle/backup.sh install  # daily at 02:30 server time
#   sudo bash infrastructure/oracle/backup.sh list
#
# Each backup (BACKUP_DIR/<timestamp>/) contains:
#   postgres.dump   pg_dump custom format (users, workspaces, knowledge, vectors, audit, ...)
#   minio.tar.gz    uploaded original documents (MinIO volume)
#   redis.tar.gz    Redis append-only data
#   config.tar.gz   .env (secrets, incl. the OAuth-token encryption key) and TLS files
#   SHA256SUMS
# Ollama and embedding model caches are not backed up; they re-download.
# Local copies older than BACKUP_RETENTION_DAYS are deleted. If
# BACKUP_OCI_PAR_URL is set, an encrypted copy is uploaded to Oracle Object
# Storage (Always Free: 20 GB).
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file

BACKUP_ROOT="$(env_get BACKUP_DIR)"; BACKUP_ROOT="${BACKUP_ROOT:-/var/backups/toolmesh}"
RETENTION="$(env_get BACKUP_RETENTION_DAYS)"; RETENTION="${RETENTION:-7}"

volume_of() {  # Docker volume name for a Compose volume key
  docker volume ls -q \
    --filter "label=com.docker.compose.project=$COMPOSE_PROJECT" \
    --filter "label=com.docker.compose.volume=$1" | head -n1
}

archive_volume() {  # archive_volume <compose-volume> <output file>
  local volume; volume="$(volume_of "$1")"
  [[ -n "$volume" ]] || die "Docker volume for '$1' not found."
  docker run --rm -v "$volume:/data:ro" -v "$(dirname "$2"):/backup" alpine:3.20 \
    tar czf "/backup/$(basename "$2")" -C /data .
}

run_backup() {
  local stamp dir
  stamp="$(date -u +%Y%m%dT%H%M%SZ)"
  dir="$BACKUP_ROOT/$stamp"
  umask 077
  mkdir -p "$dir"
  step "Backing up to $dir"

  compose exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom --compress=6' \
    > "$dir/postgres.dump"
  [[ -s "$dir/postgres.dump" ]] || die "pg_dump produced an empty file."
  ok "PostgreSQL dump ($(du -h "$dir/postgres.dump" | cut -f1))"

  archive_volume minio-data "$dir/minio.tar.gz"
  ok "MinIO documents ($(du -h "$dir/minio.tar.gz" | cut -f1))"

  archive_volume redis-data "$dir/redis.tar.gz"
  ok "Redis data ($(du -h "$dir/redis.tar.gz" | cut -f1))"

  tar --force-local -czf "$dir/config.tar.gz" -C "$REPO_ROOT" .env -C "$(dirname "$(cert_dir)")" "$(basename "$(cert_dir)")"
  ok "Configuration and certificates"

  (cd "$dir" && sha256sum postgres.dump minio.tar.gz redis.tar.gz config.tar.gz > SHA256SUMS)

  local par passphrase
  par="$(env_get BACKUP_OCI_PAR_URL)"
  if [[ -n "$par" ]]; then
    passphrase="$(env_get BACKUP_ENCRYPTION_PASSPHRASE)"
    [[ -n "$passphrase" ]] || die "BACKUP_ENCRYPTION_PASSPHRASE is required for off-server copies."
    local bundle="$BACKUP_ROOT/toolmesh-$stamp.tar.enc"
    tar cf - -C "$BACKUP_ROOT" "$stamp" \
      | BACKUP_PASS="$passphrase" openssl enc -aes-256-cbc -pbkdf2 -iter 200000 -salt -pass env:BACKUP_PASS -out "$bundle"
    printf 'upload-file = "%s"\nurl = "%s%s"\n' "$bundle" "${par%/}/" "toolmesh-$stamp.tar.enc" \
      | curl -fsS --max-time 1800 -K - >/dev/null \
      && ok "Encrypted copy uploaded to Oracle Object Storage (toolmesh-$stamp.tar.enc)" \
      || warn "Upload to Object Storage failed; the local backup is still complete."
    rm -f "$bundle"
  fi

  find "$BACKUP_ROOT" -mindepth 1 -maxdepth 1 -type d -name '20*T*Z' -mtime "+$RETENTION" -print -exec rm -rf {} + \
    | sed 's/^/  removed old backup /'
  ok "Backup complete: $dir"
}

case "${1:-run}" in
  run) require_root; run_backup ;;
  install)
    require_root
    cat > /etc/cron.d/toolmesh-backup <<CRON
# Daily ToolMesh backup (see infrastructure/oracle/backup.sh).
30 2 * * * root /usr/bin/env bash $ORACLE_DIR/backup.sh run >>/var/log/toolmesh-backup.log 2>&1
CRON
    chmod 644 /etc/cron.d/toolmesh-backup
    ok "Daily backup scheduled at 02:30 (/etc/cron.d/toolmesh-backup, log /var/log/toolmesh-backup.log)"
    ;;
  list) ls -1 "$BACKUP_ROOT" 2>/dev/null || echo "No backups yet." ;;
  *) die "Usage: $0 run|install|list" ;;
esac
