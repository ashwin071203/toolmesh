#!/usr/bin/env bash
# TLS certificates for the Oracle deployment. Files live in TLS_CERT_DIR
# (default ./certs, git-ignored) and are mounted by docker-compose.https.yml:
#   ca.crt         internal CA that nginx uses to verify the API
#   api.pfx        API certificate (SAN "api"), password API_TLS_CERT_PASSWORD
#   frontend.crt   public certificate served by nginx (Let's Encrypt)
#   frontend.key   its private key
#
#   sudo bash infrastructure/oracle/certificates.sh bootstrap    # internal CA, API cert, placeholder public cert
#   sudo bash infrastructure/oracle/certificates.sh letsencrypt  # real certificate (stack must be running)
#   sudo bash infrastructure/oracle/certificates.sh install-public  # certbot deploy hook
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_env_file

CERTS="$(cert_dir)"
DOMAIN="$(env_get PUBLIC_DOMAIN)"
WEBROOT="$(env_get ACME_WEBROOT)"; WEBROOT="${WEBROOT:-/var/www/certbot}"
NGINX_UID=101   # nginxinc/nginx-unprivileged
APP_UID=1654    # mcr.microsoft.com/dotnet/aspnet "app" user

own() {  # own <uid> <file>; no-op when not root (e.g. local Docker Desktop tests)
  if [[ "$(id -u)" -eq 0 ]]; then chown "$1:$1" "$2"; fi
}

bootstrap() {
  mkdir -p "$CERTS"
  chmod 755 "$CERTS"
  export API_TLS_CERT_PASSWORD
  API_TLS_CERT_PASSWORD="$(env_get API_TLS_CERT_PASSWORD)"
  require_value API_TLS_CERT_PASSWORD

  if [[ -f "$CERTS/ca.crt" && -f "$CERTS/api.pfx" ]]; then
    ok "Internal CA and API certificate already exist"
  else
    step "Creating the internal CA and API certificate (nginx -> API TLS)"
    local work; work="$(make_temp_dir)"
    openssl req -x509 -newkey rsa:3072 -nodes -sha256 -days 3650 \
      -keyout "$work/ca.key" -out "$work/ca.crt" -subj "/CN=ToolMesh internal CA" \
      -addext "basicConstraints=critical,CA:TRUE" -addext "keyUsage=critical,keyCertSign,cRLSign" 2>/dev/null
    openssl req -newkey rsa:2048 -nodes -sha256 -keyout "$work/api.key" -out "$work/api.csr" -subj "/CN=api" 2>/dev/null
    printf 'subjectAltName=DNS:api,DNS:localhost\nbasicConstraints=CA:FALSE\nkeyUsage=critical,digitalSignature,keyEncipherment\nextendedKeyUsage=serverAuth\n' > "$work/ext.cnf"
    openssl x509 -req -sha256 -days 3650 -in "$work/api.csr" -CA "$work/ca.crt" -CAkey "$work/ca.key" \
      -CAcreateserial -out "$work/api.crt" -extfile "$work/ext.cnf" 2>/dev/null
    openssl pkcs12 -export -out "$work/api.pfx" -inkey "$work/api.key" -in "$work/api.crt" \
      -passout env:API_TLS_CERT_PASSWORD
    install -m 644 "$work/ca.crt" "$CERTS/ca.crt"
    install -m 600 "$work/api.pfx" "$CERTS/api.pfx"
    own "$APP_UID" "$CERTS/api.pfx"
    # The CA key is not kept: nothing else is ever signed with it. Re-running
    # after deleting ca.crt/api.pfx creates a new pair.
    rm -rf "$work"
    ok "ca.crt and api.pfx created"
  fi

  if [[ -f "$CERTS/frontend.crt" && -f "$CERTS/frontend.key" ]]; then
    ok "Public certificate already present"
  else
    step "Creating a temporary self-signed public certificate (replaced by Let's Encrypt)"
    openssl req -x509 -newkey rsa:2048 -nodes -sha256 -days 30 \
      -keyout "$CERTS/frontend.key" -out "$CERTS/frontend.crt" -subj "/CN=$DOMAIN" \
      -addext "subjectAltName=DNS:$DOMAIN" 2>/dev/null
    chmod 644 "$CERTS/frontend.crt"
    chmod 600 "$CERTS/frontend.key"
    own "$NGINX_UID" "$CERTS/frontend.key"
    ok "Placeholder frontend.crt/frontend.key created"
  fi
}

install_public() {
  local live="/etc/letsencrypt/live/$DOMAIN"
  [[ -f "$live/fullchain.pem" ]] || die "$live/fullchain.pem not found."
  install -m 644 "$live/fullchain.pem" "$CERTS/frontend.crt"
  install -m 600 "$live/privkey.pem" "$CERTS/frontend.key"
  own "$NGINX_UID" "$CERTS/frontend.key"
  if compose ps --status running --services 2>/dev/null | grep -qx frontend; then
    compose exec -T frontend nginx -s reload >/dev/null
    ok "nginx reloaded with the new certificate"
  fi
  ok "Installed Let's Encrypt certificate for $DOMAIN (expires $(openssl x509 -enddate -noout -in "$CERTS/frontend.crt" | cut -d= -f2))"
}

letsencrypt() {
  require_root
  require_value LETSENCRYPT_EMAIL
  command -v certbot >/dev/null || die "certbot is missing; run setup-server.sh first."
  mkdir -p "$WEBROOT"
  step "Requesting a Let's Encrypt certificate for $DOMAIN (HTTP-01 via $WEBROOT)"
  certbot certonly --webroot -w "$WEBROOT" -d "$DOMAIN" \
    --email "$(env_get LETSENCRYPT_EMAIL)" --agree-tos --no-eff-email --non-interactive \
    --keep-until-expiring \
    --deploy-hook "/usr/bin/env bash $ORACLE_DIR/certificates.sh install-public"
  install_public
  systemctl enable --now certbot.timer >/dev/null 2>&1 || true
  ok "Automatic renewal: $(systemctl is-active certbot.timer 2>/dev/null || echo 'certbot cron') (runs the deploy hook after each renewal)"
}

case "${1:-}" in
  bootstrap) bootstrap ;;
  letsencrypt) letsencrypt ;;
  install-public) require_root; install_public ;;
  *) die "Usage: $0 bootstrap|letsencrypt|install-public" ;;
esac
