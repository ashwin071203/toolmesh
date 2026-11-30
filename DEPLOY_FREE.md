# Deploy ToolMesh for free on Oracle Cloud

This guide puts the complete ToolMesh stack on one **Oracle Cloud Always Free**
server. The stack includes the frontend, API, worker, PostgreSQL + pgvector,
Redis, MinIO, the embeddings server, Ollama with `llama3.2`, OpenTelemetry,
Prometheus and Grafana. It uses a free **DuckDNS** name, a free **Let's Encrypt**
certificate and free SMTP email. Infrastructure cost is ₹0 per month.

The application code and Docker architecture are unchanged. The deployment adds
one Compose overlay ([docker-compose.oracle.yml](docker-compose.oracle.yml)) and
the scripts in [infrastructure/oracle/](infrastructure/oracle).

| What | Free-tier resource used |
|---|---|
| Server | `VM.Standard.A1.Flex`, 4 OCPU (Arm), 24 GB RAM, Ubuntu 24.04 |
| Disk | 100 GB boot volume (the Always Free allowance is 200 GB) |
| Public address | `<name>.duckdns.org` → the server's public IP |
| HTTPS | Let's Encrypt, renewed automatically by `certbot.timer` |
| Email | Gmail SMTP with an App Password (or Brevo) |
| Off-server backups (optional) | Oracle Object Storage, Always Free 20 GB |

---

## 1. What you do once in the browser (about 30 minutes)

### 1.1 Create the Oracle Cloud account
1. Sign up at <https://signup.cloud.oracle.com/>. Oracle asks for a card to
   verify identity. Always Free resources are not charged.
2. Choose your **home region** carefully, because it cannot be changed later.
   Pick one close to you. If Arm capacity is short there (step 1.2), you can
   only retry; you cannot move regions.
3. Stay on the **Free Tier** account type. Do not create anything that lacks
   the "Always Free-eligible" label.
4. **Recommended for real 24/7 uptime: upgrade the account to Pay As You Go**
   (**Billing → Upgrade and manage payment**). On a Free Tier account, Oracle
   may stop an Always Free VM that looks idle for 7 days (see section 5). A
   Pay As You Go account never has its Always Free VM reclaimed, and the VM in
   this guide stays free. Right after upgrading, create a safety net:
   **Billing → Budgets → Create budget**, amount ₹1 (or $1), alert at 100%, so
   you get an email if anything ever starts costing money. Upgrading can take
   a day to be approved; you can continue with the rest of the guide meanwhile.

### 1.2 Create the server
**Compute → Instances → Create instance**:

| Field | Value |
|---|---|
| Name | `toolmesh` |
| Image | **Canonical Ubuntu 24.04** (the aarch64 build is chosen automatically) |
| Shape | **Ampere → VM.Standard.A1.Flex**, **4 OCPUs**, **24 GB** memory |
| Networking | Create a new virtual cloud network and public subnet; **Assign a public IPv4 address: Yes** |
| SSH keys | Upload your public key, or download the generated private key and keep it safe |
| Boot volume | **Specify a custom boot volume size: 100 GB** |

If you see **"Out of capacity for shape VM.Standard.A1.Flex"**, try another
availability domain, try again later, or temporarily use 2 OCPU / 12 GB and
resize later. 12 GB still runs everything, just with less headroom.

Write down the instance's **Public IP address**.

### 1.3 Open ports 80 and 443 in Oracle's network firewall
**Networking → Virtual cloud networks → (your VCN) → Subnets → (public subnet)
→ Security lists → Default security list → Add ingress rules**. Add two rules:

| Source CIDR | IP protocol | Destination port |
|---|---|---|
| `0.0.0.0/0` | TCP | `80` |
| `0.0.0.0/0` | TCP | `443` |

Port 22 (SSH) is already open. Do **not** open 5432, 6379, 9000, 11434 or any
other port. The setup script also opens 80/443 in the server's own iptables
firewall.

### 1.4 Get a DuckDNS name
1. Sign in at <https://www.duckdns.org> (GitHub or Google login).
2. Add a sub-domain, for example `toolmesh-ashwin` → `toolmesh-ashwin.duckdns.org`.
3. In **current ip**, enter the server's public IP and click **update ip**.
4. Copy the **token** shown at the top of the page.

### 1.5 Create a Gmail App Password (for sign-up and password-reset email)
1. Turn on 2-Step Verification for the Gmail account at <https://myaccount.google.com/security>.
2. Open <https://myaccount.google.com/apppasswords>, create an app named `ToolMesh`
   and copy the 16-character password.

Alternative: create a free Brevo account (300 emails/day), verify a sender
address, and use **SMTP & API → SMTP** credentials (`smtp-relay.brevo.com`, port 587).

---

## 2. What you run on the server (about 30–45 minutes, mostly waiting)

From Windows PowerShell (OpenSSH is built in). If the key was downloaded from
Oracle, first restrict it to your user, or ssh refuses to use it:
`icacls <key-file> /inheritance:r /grant:r "$($env:USERNAME):R"`.

```bash
ssh -i <your-private-key> ubuntu@<PUBLIC_IP>

sudo apt-get update && sudo apt-get install -y git
git clone -b deploy/oracle-free https://github.com/ashwin071203/toolmesh.git
cd toolmesh

# Create .env with freshly generated secrets (never committed; mode 600)
bash infrastructure/oracle/generate-env.sh toolmesh-ashwin.duckdns.org
nano .env
```

In `.env`, fill these values:

```ini
DUCKDNS_TOKEN=<token from duckdns.org>
LETSENCRYPT_EMAIL=<your email>
SMTP_USERNAME=<you>@gmail.com
SMTP_PASSWORD=<16-character app password, no spaces>
SMTP_FROM=<you>@gmail.com
```

Then install everything:

```bash
sudo bash infrastructure/oracle/install.sh
```

`install.sh` runs these steps in order. Each step is idempotent, so you can
re-run it after fixing a problem:

1. `setup-server.sh` installs Docker and Compose, certbot and cron. It opens
   80/443 in iptables, adds 4 GB of swap, caps Docker log size and sets the
   kernel parameters Redis needs.
2. `duckdns.sh install` points the DuckDNS name at this server now and every 5 minutes.
3. It waits until the name resolves to the server.
4. `certificates.sh bootstrap` creates the internal CA, the API certificate for
   nginx→API TLS and a placeholder public certificate.
5. `deploy.sh` builds the images on the Arm server, starts every container,
   applies database migrations, waits for health checks and downloads `llama3.2`.
6. `certificates.sh letsencrypt` gets the real certificate through
   `/.well-known/acme-challenge` and reloads nginx. Renewals happen
   automatically without downtime.
7. `backup.sh install` and `backup.sh run` schedule a daily backup at 02:30 and take the first one.
8. `watchdog.sh install` checks the stack every 5 minutes. It restarts any
   container that turns unhealthy, starts the stack if the site stops
   answering, and clears unused images when the disk is over 85% full.
9. `verify.sh` runs the infrastructure checks and the functional end-to-end test.

When it finishes, open **https://toolmesh-ashwin.duckdns.org** and register your account.

### 2.1 Prove it runs without your laptop
1. On the server, run `sudo reboot`. Wait about 3–5 minutes. Docker starts at
   boot and brings every container back.
2. Shut your laptop down (or turn off its Wi-Fi). On your phone, using
   **mobile data**, open `https://<name>.duckdns.org`. It should load and let you
   sign in.
3. Optionally, SSH back in and run `bash infrastructure/oracle/verify.sh --skip-e2e`.

### 2.2 Retire the laptop tunnel
Once 2.1 works, the ngrok link is no longer needed. Share the DuckDNS address
instead. To stop the laptop copy, run this in the project folder on the laptop:

```powershell
docker rm -f toolmesh-ngrok
docker compose -p toolmesh-prodtest stop
```

Your normal local development setup (`scripts\start-local.ps1`) is unaffected.

> First build: about 10–20 minutes on 4 Arm cores. First model download:
> about 2 GB. Later deploys reuse the cached layers.

---

## 3. Connect Google Drive, Gmail, GitHub, Slack and Notion

Print the exact callback URLs for your domain:

```bash
bash infrastructure/oracle/print-oauth-callbacks.sh
```

| Provider | Where to register | Callback URL |
|---|---|---|
| Google (Drive and Gmail share one client) | Google Cloud Console → APIs & Services → Credentials → OAuth client (Web) | `https://<domain>/api/v1/integrations/googledrive/callback` and `https://<domain>/api/v1/integrations/gmail/callback`; JavaScript origin `https://<domain>` |
| GitHub | Settings → Developer settings → OAuth Apps | `https://<domain>/api/v1/integrations/github/callback` |
| Slack | api.slack.com/apps → OAuth & Permissions → Redirect URLs | `https://<domain>/api/v1/integrations/slack/callback` |
| Notion | notion.so/my-integrations → Public integration → Redirect URIs | `https://<domain>/api/v1/integrations/notion/callback` |

Put each client ID and secret into `.env` (`Integrations__Google__ClientId`,
`Integrations__Google__ClientSecret`, and so on), then restart:

```bash
bash infrastructure/oracle/deploy.sh --no-build
```

Google note: while the OAuth consent screen is in **Testing**, only the Google
accounts listed under **Test users** can connect. Add yours there.

---

## 4. Operating the server

| Task | Command |
|---|---|
| Status | `docker compose ps` (run inside `~/toolmesh`; the scripts use `infrastructure/oracle/lib.sh`) |
| Full check | `bash infrastructure/oracle/verify.sh` (`--skip-e2e` for infrastructure only) |
| Logs | `docker compose -f docker-compose.yml -f docker-compose.https.yml -f docker-compose.oracle.yml logs -f api worker` |
| Update to the latest code | `git pull && bash infrastructure/oracle/deploy.sh` (migrations apply automatically and never drop data) |
| Backup now | `sudo bash infrastructure/oracle/backup.sh run` |
| List backups | `sudo bash infrastructure/oracle/backup.sh list` |
| Restore drill (non-destructive) | `sudo bash infrastructure/oracle/restore.sh verify /var/backups/toolmesh/<timestamp>` |
| Restore for real (overwrites live data) | `sudo bash infrastructure/oracle/restore.sh restore /var/backups/toolmesh/<timestamp> --confirm-overwrite` |
| Watchdog activity | `cat /var/log/toolmesh-watchdog.log` (empty means nothing needed fixing) |
| Grafana / Prometheus | Local to the server only: `ssh -L 3000:127.0.0.1:3000 ubuntu@<ip>`, then open <http://localhost:3000> (user `admin`, password `GRAFANA_ADMIN_PASSWORD` in `.env`) |

The services survive reboots. Docker starts at boot, and every container has
`restart: unless-stopped`. A watchdog restarts containers that hang. Ubuntu
installs security updates automatically (`unattended-upgrades`). DuckDNS is
refreshed every 5 minutes, so the name follows the server if its IP changes.

### Backups
* The daily backup contains a `pg_dump` of the database, the MinIO documents,
  the Redis data, `.env` and the certificates, plus SHA-256 checksums. Seven
  days are kept in `/var/backups/toolmesh`.
* **Keep a copy of `.env` somewhere safe off the server.** It holds the key
  that encrypts stored OAuth tokens and the database password.
* Optional off-server copy, still free: create a bucket in **Storage → Buckets**.
  Then go to **Pre-authenticated requests → Create**, choose bucket level with
  "Permit object writes", and set an expiry about a year out. Put the URL in
  `BACKUP_OCI_PAR_URL`. Each backup is then uploaded, encrypted with
  `BACKUP_ENCRYPTION_PASSPHRASE`. To decrypt:
  `openssl enc -d -aes-256-cbc -pbkdf2 -iter 200000 -in file.tar.enc -out file.tar`.
* **Moving to a new server:** prepare it with sections 1.2–1.3. Clone the repo,
  then run `sudo tar xzf <backup>/config.tar.gz -C ~/toolmesh` to restore `.env`
  and the certificates. Run `sudo bash infrastructure/oracle/install.sh`, then
  `restore.sh restore …`.

---

## 5. Free-tier limits to know about

| Limitation | Effect | Mitigation |
|---|---|---|
| **CPU-only AI** | `llama3.2` answers take about 5–30 s, and an agent run with planning takes longer. One request is processed at a time (`OLLAMA_NUM_PARALLEL=1`). | Expected on free hardware. nginx allows 300 s per API call. |
| **Idle reclamation** | On Free Tier accounts, Oracle may stop Always Free instances that stay idle for 7 days (95th-percentile CPU, network and memory all below 20%). | Upgrade to Pay As You Go (step 1.1.4); that removes reclamation and the VM stays free. Without the upgrade, `OLLAMA_KEEP_ALIVE=-1` keeps llama3.2 loaded, which holds memory use near the 20% line, but that is not guaranteed. If the VM is ever stopped, start it again from the Oracle console. |
| **Arm capacity** | New A1 instances can be "out of capacity" in popular regions. | Retry, or start with 2 OCPU / 12 GB. |
| **Email quota** | Gmail allows about 500 messages/day, Brevo 300/day. | Enough for sign-up and reset email. |
| **DuckDNS name** | A `duckdns.org` sub-domain, not your own domain. | Any domain can replace it later: change `PUBLIC_DOMAIN`/`PUBLIC_HTTPS_BASE_URL`, point DNS at the server and re-run `certificates.sh letsencrypt`. |
| **Google OAuth "Testing" mode** | Only listed test users can connect Drive/Gmail; refresh tokens expire after 7 days in Testing. | Add test users. For permanent tokens, publish the consent screen (Google verification may be required for Gmail/Drive scopes). |
| **Single server** | No high availability. A server failure means restoring from backup. | Daily backups, plus optional encrypted off-server copies. |
| **Reranker** | The optional reranker profile stays off, as it is locally. | Enable it with `--profile reranker` and `Knowledge__Retrieval__EnableReranking=true`; the arm64 image is already set. |

---

## 6. Troubleshooting

| Symptom | Fix |
|---|---|
| `install.sh` stops at "resolves to …" | Check `DUCKDNS_TOKEN` and the sub-domain in `PUBLIC_DOMAIN`, then run `bash infrastructure/oracle/duckdns.sh update`. |
| Let's Encrypt "Timeout during connect" | Port 80 is blocked. Check the security-list rules from section 1.3, then run `sudo iptables -L INPUT -n --line-numbers` (80/443 ACCEPT must come before REJECT). |
| Browser warns about the certificate | The placeholder certificate is still installed. Run `sudo bash infrastructure/oracle/certificates.sh letsencrypt`. |
| Verification email never arrives | Check `SMTP_*` in `.env` (the app password has no spaces) and look at `docker compose … logs api`. Then run `deploy.sh --no-build`. |
| AI answers time out | The first request after a restart loads the model (about 20 s). Check with `docker compose … exec ollama ollama ps`. |
| "MCP server URLs must use HTTPS" | The MCP gateway only connects to HTTPS MCP servers (or loopback HTTP during local development). |
