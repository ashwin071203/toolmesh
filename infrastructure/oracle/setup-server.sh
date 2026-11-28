#!/usr/bin/env bash
# Prepares a fresh Oracle Cloud Ubuntu 22.04/24.04 (arm64 Ampere A1) server.
# Idempotent: safe to run again.
#
#   sudo bash infrastructure/oracle/setup-server.sh
#
# Installs Docker Engine + Compose plugin, certbot, cron and jq; opens ports
# 80/443 in the instance firewall (iptables); adds swap; caps Docker log size;
# and prepares the Let's Encrypt webroot.
source "$(dirname "${BASH_SOURCE[0]}")/lib.sh"
require_root

TARGET_USER="${SUDO_USER:-ubuntu}"

step "Checking the server"
arch="$(uname -m)"
if [[ "$arch" != "aarch64" ]]; then
  warn "This server is $arch, not aarch64. Set EMBEDDINGS_IMAGE=ghcr.io/huggingface/text-embeddings-inference:cpu-1.8 in .env for x86_64."
fi
. /etc/os-release
[[ "${ID:-}" == "ubuntu" ]] || die "These scripts target Ubuntu (found ${ID:-unknown})."
mem_gb=$(( $(awk '/MemTotal/ {print $2}' /proc/meminfo) / 1024 / 1024 ))
cpus="$(nproc)"
ok "Ubuntu $VERSION_ID, $arch, $cpus CPUs, ${mem_gb} GB RAM"
if (( mem_gb < 11 )); then
  warn "Less than 12 GB RAM. Oracle Always Free allows 4 OCPU / 24 GB on VM.Standard.A1.Flex; llama3.2 needs about 4 GB on its own."
fi

step "Installing packages"
export DEBIAN_FRONTEND=noninteractive
apt-get update -y
apt-get install -y ca-certificates curl gnupg git openssl jq cron certbot \
  iptables-persistent netfilter-persistent unattended-upgrades
systemctl enable --now cron

if ! command -v docker >/dev/null 2>&1 || ! docker compose version >/dev/null 2>&1; then
  step "Installing Docker Engine and the Compose plugin from download.docker.com"
  install -m 0755 -d /etc/apt/keyrings
  curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
  chmod a+r /etc/apt/keyrings/docker.asc
  echo "deb [arch=$(dpkg --print-architecture) signed-by=/etc/apt/keyrings/docker.asc] https://download.docker.com/linux/ubuntu ${VERSION_CODENAME} stable" \
    > /etc/apt/sources.list.d/docker.list
  apt-get update -y
  apt-get install -y docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
fi

step "Configuring Docker (log rotation, start on boot)"
mkdir -p /etc/docker
if [[ ! -f /etc/docker/daemon.json ]]; then
  cat > /etc/docker/daemon.json <<'JSON'
{
  "log-driver": "json-file",
  "log-opts": { "max-size": "20m", "max-file": "5" }
}
JSON
  systemctl restart docker
fi
systemctl enable --now docker containerd
usermod -aG docker "$TARGET_USER"
ok "$(docker --version)"
ok "$(docker compose version)"

compose_version="$(docker compose version --short | sed 's/^v//')"
if [[ "$(printf '%s\n2.24.4\n' "$compose_version" | sort -V | head -n1)" != "2.24.4" ]]; then
  die "Docker Compose $compose_version is too old; 2.24.4 or newer is required."
fi

step "Opening TCP 80 and 443 in the instance firewall"
# Oracle's Ubuntu images ship an iptables INPUT chain that ends in REJECT.
# New rules must go before that REJECT rule. SSH (22) is already allowed.
for port in 80 443; do
  if iptables -C INPUT -p tcp -m state --state NEW -m tcp --dport "$port" -j ACCEPT 2>/dev/null; then
    ok "Port $port already open"
    continue
  fi
  reject_line="$(iptables -L INPUT --line-numbers -n | awk '$2=="REJECT" {print $1; exit}')"
  if [[ -n "$reject_line" ]]; then
    iptables -I INPUT "$reject_line" -p tcp -m state --state NEW -m tcp --dport "$port" -j ACCEPT
  else
    iptables -A INPUT -p tcp -m state --state NEW -m tcp --dport "$port" -j ACCEPT
  fi
  ok "Opened port $port"
done
# Persist only the filter table rules we manage. Docker re-creates its own
# chains when it starts, so they are excluded from the saved file.
iptables-save -t filter | grep -v -E 'DOCKER|docker0|br-' > /etc/iptables/rules.v4.toolmesh
if ! diff -q /etc/iptables/rules.v4.toolmesh /etc/iptables/rules.v4 >/dev/null 2>&1; then
  cp /etc/iptables/rules.v4 "/etc/iptables/rules.v4.bak.$(date +%Y%m%d%H%M%S)" 2>/dev/null || true
  mv /etc/iptables/rules.v4.toolmesh /etc/iptables/rules.v4
else
  rm -f /etc/iptables/rules.v4.toolmesh
fi
if command -v ufw >/dev/null 2>&1 && ufw status | grep -q "Status: active"; then
  ufw allow 80/tcp && ufw allow 443/tcp
fi

step "Adding swap (helps image builds and model loading)"
if ! swapon --show | grep -q .; then
  fallocate -l 4G /swapfile
  chmod 600 /swapfile
  mkswap /swapfile
  swapon /swapfile
  grep -q '^/swapfile' /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
  ok "4 GB swap enabled"
else
  ok "Swap already present"
fi

step "Kernel settings"
cat > /etc/sysctl.d/99-toolmesh.conf <<'SYSCTL'
# Redis background saves need overcommit.
vm.overcommit_memory = 1
vm.swappiness = 10
SYSCTL
sysctl --system >/dev/null
ok "vm.overcommit_memory=1, vm.swappiness=10"

step "Preparing directories"
mkdir -p /var/www/certbot /var/backups/toolmesh
chmod 755 /var/www/certbot
chmod 700 /var/backups/toolmesh
ok "/var/www/certbot and /var/backups/toolmesh ready"

step "Server prepared"
echo "Log out and back in (or run 'newgrp docker') so $TARGET_USER can use docker without sudo."
