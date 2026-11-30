#!/usr/bin/env bash
# Restore helpers for backups made by backup.sh.
#
#   sudo bash infrastructure/oracle/restore.sh verify <backup-dir>
#       Non-destructive restore drill: checks checksums, restores the database
#       dump into a temporary database "toolmesh_restore_check", compares row
#       counts with the live database, then drops only that temporary database.
#
#   sudo bash infrastructure/oracle/restore.sh restore <backup-dir> --confirm-overwrite
#       DESTRUCTIVE: replaces the live database, uploaded documents and Redis
#       data with the backup. API, worker and frontend are stopped meanwhile.
#
# Moving to a new server: run setup-server.sh, clone the repo, then
#   sudo tar xzf <backup-dir>/config.tar.gz -C <repo>   (restores .env and certs/)
# and run deploy.sh before "restore".
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file
require_root

action="${1:-}"; dir="${2:-}"
[[ -n "$action" && -n "$dir" ]] || die "Usage: $0 verify|restore <backup-dir> [--confirm-overwrite]"
[[ -d "$dir" ]] || die "$dir is not a directory."
dir="$(cd "$dir" && pwd)"

step "Checking backup integrity"
(cd "$dir" && sha256sum --check --quiet SHA256SUMS) || die "Checksum mismatch in $dir."
ok "All checksums match"

LIVE_DB="$(env_get POSTGRES_DB)"; LIVE_DB="${LIVE_DB:-toolmesh}"

# psql_live <database> <sql>   (SQL goes over stdin, so no nested quoting)
psql_live() {
  printf '%s\n' "$2" | compose exec -T postgres sh -c 'psql -v ON_ERROR_STOP=1 -At -U "$POSTGRES_USER" -d "$1"' _ "$1"
}

count_rows() {  # count_rows <database>: row counts of every public table
  psql_live "$1" "SELECT string_agg(format('%s=%s', t.relname, (xpath('/row/c/text()', query_to_xml(format('SELECT count(*) AS c FROM public.%I', t.relname), false, true, '')))[1]::text), E'\n' ORDER BY t.relname) FROM pg_class t JOIN pg_namespace n ON n.oid = t.relnamespace WHERE n.nspname = 'public' AND t.relkind = 'r';"
}

case "$action" in
  verify)
    check_db="toolmesh_restore_check"
    step "Restoring into temporary database $check_db"
    psql_live postgres "DROP DATABASE IF EXISTS $check_db" >/dev/null
    psql_live postgres "CREATE DATABASE $check_db" >/dev/null
    compose exec -T postgres sh -c "pg_restore -U \"\$POSTGRES_USER\" -d $check_db --no-owner --exit-on-error" < "$dir/postgres.dump"
    ok "Dump restored cleanly"
    live="$(count_rows "$LIVE_DB")"
    restored="$(count_rows "$check_db")"
    psql_live postgres "DROP DATABASE $check_db" >/dev/null
    [[ -n "$restored" ]] || die "The restored database has no tables."
    join -t= -a1 <(sort <<<"$restored") <(sort <<<"$live") \
      | awk -F= '{printf "  %-34s backup=%-8s live=%s\n", $1, $2, ($3==""?"-":$3)}'
    tar --force-local -tzf "$dir/minio.tar.gz" >/dev/null && ok "minio.tar.gz is readable ($(tar --force-local -tzf "$dir/minio.tar.gz" | grep -c -v '/$') files)"
    tar --force-local -tzf "$dir/config.tar.gz" | grep -qx '.env' && ok "config.tar.gz contains .env"
    ok "Restore drill passed (live data untouched; differences only reflect changes since the backup)"
    ;;
  restore)
    [[ "${3:-}" == "--confirm-overwrite" ]] || die "Restoring overwrites live data. Re-run with --confirm-overwrite."
    maintenance_begin
    step "Stopping API, worker and frontend"
    compose stop frontend api worker
    step "Restoring PostgreSQL"
    compose exec -T postgres sh -c 'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists --no-owner --exit-on-error' < "$dir/postgres.dump"
    ok "Database restored"
    for pair in minio:minio-data:minio.tar.gz redis:redis-data:redis.tar.gz; do
      IFS=: read -r service volume_key file <<<"$pair"
      volume="$(docker volume ls -q --filter "label=com.docker.compose.project=$COMPOSE_PROJECT" --filter "label=com.docker.compose.volume=$volume_key" | head -n1)"
      compose stop "$service"
      docker run --rm -v "$volume:/data" -v "$dir:/backup:ro" alpine:3.20 \
        sh -c "find /data -mindepth 1 -delete && tar xzf /backup/$file -C /data"
      compose start "$service"
      ok "$service data restored"
    done
    step "Starting API, worker and frontend"
    compose up -d
    ok "Restore complete. Run: bash infrastructure/oracle/verify.sh"
    ;;
  *) die "Usage: $0 verify|restore <backup-dir> [--confirm-overwrite]" ;;
esac
