#!/usr/bin/env bash
# One-command install on a prepared Oracle Cloud server (after .env is filled).
#
#   sudo bash infrastructure/oracle/install.sh
#
# Runs, in order: setup-server -> DuckDNS -> DNS check -> certificates
# (internal + placeholder) -> deploy -> Let's Encrypt -> backups -> watchdog
# -> verify.
# Every step is idempotent, so it is safe to re-run after fixing a problem.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_root
require_env_file
for key in PUBLIC_DOMAIN DUCKDNS_TOKEN LETSENCRYPT_EMAIL SMTP_HOST SMTP_USERNAME SMTP_PASSWORD SMTP_FROM; do
  require_value "$key"
done
DOMAIN="$(env_get PUBLIC_DOMAIN)"

bash "$ORACLE_DIR/setup-server.sh"
bash "$ORACLE_DIR/duckdns.sh" install

step "Waiting for $DOMAIN to resolve to this server"
public_ip="$(curl -fsS --max-time 10 https://api.ipify.org || curl -fsS --max-time 10 https://ifconfig.me)"
for _ in $(seq 1 30); do
  resolved="$(getent ahostsv4 "$DOMAIN" | awk 'NR==1 {print $1}')"
  [[ "$resolved" == "$public_ip" ]] && break
  sleep 10
done
[[ "$resolved" == "$public_ip" ]] || die "$DOMAIN resolves to '${resolved:-nothing}', expected $public_ip."
ok "$DOMAIN -> $public_ip"

bash "$ORACLE_DIR/certificates.sh" bootstrap
bash "$ORACLE_DIR/deploy.sh"
# Let's Encrypt validates over port 80, which also proves the Oracle security
# list and the instance firewall allow inbound traffic.
bash "$ORACLE_DIR/certificates.sh" letsencrypt
bash "$ORACLE_DIR/backup.sh" install
bash "$ORACLE_DIR/backup.sh" run
bash "$ORACLE_DIR/watchdog.sh" install
bash "$ORACLE_DIR/verify.sh"
