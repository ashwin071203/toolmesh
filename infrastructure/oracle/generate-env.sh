#!/usr/bin/env bash
# Creates ./.env from env.production.template with fresh random secrets.
#
#   bash infrastructure/oracle/generate-env.sh toolmesh-demo.duckdns.org
#
# Refuses to overwrite an existing .env (that would orphan the database
# password and the key that encrypts stored OAuth tokens).
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"

domain="${1:-}"
[[ -n "$domain" ]] || die "Usage: $0 <subdomain>.duckdns.org"
[[ "$domain" =~ ^[a-z0-9]([a-z0-9-]*[a-z0-9])?(\.[a-z0-9]([a-z0-9-]*[a-z0-9])?)+$ ]] \
  || die "'$domain' is not a valid lower-case host name."
if [[ -f "$ENV_FILE" ]]; then
  die "$ENV_FILE already exists. Edit it instead; regenerating would lock you out of the existing database and encrypted credentials."
fi
command -v openssl >/dev/null || die "openssl is required."

hex()  { openssl rand -hex 24; }
b64()  { openssl rand -base64 32 | tr -d '\n'; }
jwt()  { openssl rand -base64 48 | tr -d '\n'; }

umask 077
tmp="$(mktemp)"
while IFS= read -r line || [[ -n "$line" ]]; do
  line="${line//__DOMAIN__/$domain}"
  while [[ "$line" == *__GENERATE_HEX__* ]]; do line="${line/__GENERATE_HEX__/$(hex)}"; done
  while [[ "$line" == *__GENERATE_B64_32__* ]]; do line="${line/__GENERATE_B64_32__/$(b64)}"; done
  while [[ "$line" == *__GENERATE_JWT__* ]]; do line="${line/__GENERATE_JWT__/$(jwt)}"; done
  printf '%s\n' "$line"
done < "$ORACLE_DIR/env.production.template" > "$tmp"
mv "$tmp" "$ENV_FILE"
chmod 600 "$ENV_FILE"

ok "Created $ENV_FILE (mode 600) for https://$domain"
echo "Now edit it and fill DUCKDNS_TOKEN, LETSENCRYPT_EMAIL and the SMTP_* values:"
echo "  nano $ENV_FILE"
