#!/usr/bin/env bash
# Points <subdomain>.duckdns.org at this server's public IP.
#
#   bash infrastructure/oracle/duckdns.sh update     # update once
#   sudo bash infrastructure/oracle/duckdns.sh install  # update now + every 5 minutes
#
# DuckDNS detects the public IP from the request, so no IP lookup is needed.
# An Oracle "reserved public IP" (free) keeps the address stable anyway.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file

domain="$(env_get PUBLIC_DOMAIN)"
token="$(env_get DUCKDNS_TOKEN)"
[[ "$domain" == *.duckdns.org ]] || die "PUBLIC_DOMAIN ($domain) is not a duckdns.org name."
require_value DUCKDNS_TOKEN
subdomain="${domain%.duckdns.org}"

update() {
  local result
  # The URL (with the token) is passed to curl as a config file on stdin so
  # the token never appears in the process list.
  result="$(printf 'url = "https://www.duckdns.org/update?domains=%s&token=%s&verbose=true"\n' "$subdomain" "$token" \
    | curl -fsS --max-time 20 -K -)" \
    || die "Could not reach duckdns.org."
  if [[ "$(head -n1 <<<"$result")" != "OK" ]]; then
    die "DuckDNS rejected the update (check DUCKDNS_TOKEN and that '$subdomain' belongs to your account)."
  fi
  ok "$domain -> $(sed -n 2p <<<"$result") ($(sed -n 4p <<<"$result"))"
}

case "${1:-update}" in
  update)
    update
    ;;
  install)
    require_root
    update
    cat > /etc/cron.d/toolmesh-duckdns <<CRON
# Keeps $domain pointed at this server.
*/5 * * * * root /usr/bin/env bash $ORACLE_DIR/duckdns.sh update >/var/log/toolmesh-duckdns.log 2>&1
CRON
    chmod 644 /etc/cron.d/toolmesh-duckdns
    ok "Cron job installed (/etc/cron.d/toolmesh-duckdns, every 5 minutes)"
    ;;
  *)
    die "Usage: $0 update|install"
    ;;
esac
