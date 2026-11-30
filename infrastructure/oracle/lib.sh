#!/usr/bin/env bash
# Shared helpers for the Oracle Cloud scripts. Source it; do not run it.
set -euo pipefail
# Git Bash on Windows (used for local rehearsals) would otherwise rewrite
# arguments such as "/CN=api" into Windows paths. No effect on Linux.
export MSYS_NO_PATHCONV=1

ORACLE_DIR="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
REPO_ROOT="$(cd "$ORACLE_DIR/../.." && pwd)"
if command -v cygpath >/dev/null 2>&1; then  # Windows rehearsal only
  ORACLE_DIR="$(cygpath -m "$ORACLE_DIR")"
  REPO_ROOT="$(cygpath -m "$REPO_ROOT")"
fi
ENV_FILE="${TOOLMESH_ENV_FILE:-$REPO_ROOT/.env}"
COMPOSE_PROJECT="${COMPOSE_PROJECT_NAME:-toolmesh}"

step() { printf '\n\033[1;33m==> %s\033[0m\n' "$*"; }
ok()   { printf '  \033[32m✔\033[0m %s\n' "$*"; }
warn() { printf '  \033[33m!\033[0m %s\n' "$*" >&2; }
die()  { printf '\033[31mERROR:\033[0m %s\n' "$*" >&2; exit 1; }

# Reads KEY from the env file without executing it as shell code.
env_get() {
  local key="$1"
  [[ -f "$ENV_FILE" ]] || return 0
  grep -E "^${key}=" "$ENV_FILE" | tail -n 1 | cut -d= -f2- | sed -e 's/^"//' -e 's/"$//'
}

require_env_file() {
  [[ -f "$ENV_FILE" ]] || die "$ENV_FILE not found. Run: bash infrastructure/oracle/generate-env.sh <subdomain>.duckdns.org"
}

require_value() {
  local key="$1" value
  value="$(env_get "$key")"
  [[ -n "$value" && "$value" != __* ]] || die "$key is empty in $ENV_FILE. Edit the file and set it."
}

compose() {
  docker compose \
    --project-name "$COMPOSE_PROJECT" \
    --project-directory "$REPO_ROOT" \
    --env-file "$ENV_FILE" \
    -f "$REPO_ROOT/docker-compose.yml" \
    -f "$REPO_ROOT/docker-compose.https.yml" \
    -f "$REPO_ROOT/docker-compose.oracle.yml" \
    "$@"
}

cert_dir() {
  local dir
  dir="$(env_get TLS_CERT_DIR)"
  dir="${dir:-./certs}"
  # Relative paths are relative to the repository ("C:/..." counts as absolute
  # for local rehearsals on Windows).
  if [[ "$dir" != /* && ! "$dir" =~ ^[A-Za-z]:[/\\] ]]; then dir="$REPO_ROOT/${dir#./}"; fi
  printf '%s' "$dir"
}

# Temporary directory usable by native tools (identity on Linux).
make_temp_dir() {
  local dir; dir="$(mktemp -d)"
  if command -v cygpath >/dev/null 2>&1; then cygpath -m "$dir"; else printf '%s' "$dir"; fi
}

# Maintenance flag: watchdog.sh leaves the stack alone while deploy.sh or
# restore.sh runs. It sits in the repository (writable with or without sudo,
# git-ignored) and is ignored after three hours in case a script was killed
# before removing it.
MAINTENANCE_FLAG="${TOOLMESH_MAINTENANCE_FLAG:-$REPO_ROOT/.toolmesh-maintenance}"
maintenance_begin() {
  touch "$MAINTENANCE_FLAG" 2>/dev/null || { warn "Could not create $MAINTENANCE_FLAG"; return 0; }
  trap 'rm -f "$MAINTENANCE_FLAG"' EXIT
}
maintenance_active() {
  [[ -f "$MAINTENANCE_FLAG" ]] && [[ -z "$(find "$MAINTENANCE_FLAG" -mmin +180 2>/dev/null)" ]]
}

require_root() {
  # TOOLMESH_ALLOW_NON_ROOT=1 is only for local rehearsals on Docker Desktop.
  [[ "${TOOLMESH_ALLOW_NON_ROOT:-}" == "1" ]] && return 0
  [[ "$(id -u)" -eq 0 ]] || die "Run this with sudo."
}
