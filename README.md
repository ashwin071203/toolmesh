# ToolMesh

ToolMesh connects AI assistants to business applications through the Model
Context Protocol, with permission-aware retrieval, approvals, durable
execution, and auditability.

The complete product specification is
[docs/MASTER_DEVELOPMENT_PROMPT.md](docs/MASTER_DEVELOPMENT_PROMPT.md).
Current implementation state and verified results are tracked in
[docs/DEVELOPMENT_PROGRESS.md](docs/DEVELOPMENT_PROGRESS.md) and
[docs/VERIFICATION_REPORT.md](docs/VERIFICATION_REPORT.md).

Current status: identity/workspaces, integrations, MCP gateway, knowledge
retrieval, agent orchestration, approvals, execution recovery, and audit history
have substantial implementations. Agents can request clarification before
execution, stream final responses over
authenticated SignalR groups with incremental secret redaction, and users can
cancel an active request. Local observability includes OpenTelemetry,
Prometheus, and a provisioned Grafana dashboard.

Latest local checks (2026-11-26): solution build passed (6/6 projects),
backend tests passed (172/172), frontend build and tests passed (4/4). The
stack was run live on localhost against real PostgreSQL/pgvector, Redis, MinIO,
the embeddings server and Ollama: registration, workspace creation, document
upload → worker indexing → hybrid search, cited RAG answers, and a multi-step
agent conversation all worked end to end. Provider OAuth (needs your OAuth
apps), the HTTPS MCP endpoint, and Azure deployment remain unverified; this
repository is not yet release-ready.

## Quick start (localhost, one command)

Prerequisites: Docker Desktop (running, not paused), .NET 10 SDK, Node.js 24,
and [Ollama](https://ollama.com) with a model pulled once:

```powershell
ollama pull llama3.2
powershell -ExecutionPolicy Bypass -File scripts\start-local.ps1
```

The script creates `.env` (with a generated credential-encryption key) if it
is missing, starts PostgreSQL+pgvector, Redis, MinIO, Mailpit and the
embeddings server in Docker, trusts the .NET HTTPS development certificate
(Windows asks once; click **Yes**), builds the solution, applies EF Core
migrations, and opens four windows: the API, the worker, the dev MCP server and
the Vite frontend. Re-running it skips anything already running.

| What | URL |
| --- | --- |
| ToolMesh app | <http://localhost:5173> |
| API readiness | <http://localhost:5217/api/v1/health/ready> |
| Mailpit (verification / reset emails) | <http://localhost:8025> |
| MinIO console | <http://localhost:9001> |
| Dev MCP server (register in MCP gateway) | <https://localhost:7300/mcp> |
| ToolMesh MCP endpoint for AI clients | <https://localhost:7161/mcp> (HTTP Basic: client id + secret) |

Register an account on the landing page, create a workspace under
**Workspaces**, then upload a document under **Knowledge** and ask a question.

To try tools, agents and approvals without any third-party account, use the
bundled **dev MCP server** (`backend/ToolMesh.DevMcpServer`, a real MCP server
with team-task tools that persist to disk):

1. **MCP gateway** → register server `https://localhost:7300/mcp` → *Connect / discover*.
2. Select `search_tasks`, set **Read-only**, tick **Enabled**, *Save tool policy*.
   Register a client and use *Validate and invoke* in the Tool Explorer.
3. **Approvals** → pick `create_task` in *Discovered tool*, *Save* a policy;
   back in the Tool Explorer set `create_task` to **Sensitive write** and enable it.
4. **Approvals** → *Request approval for an MCP operation*. A **different**
   administrator approves it (invite one under **Workspaces → Team**); the
   requester then clicks *Execute approved operation*.
5. **AI agents** → configure an agent with the tool names allowed and ask
   "Which open tasks are assigned to priya?".
Other scripts: `scripts\stop-local.ps1` (add `-RemoveVolumes` to wipe data)
and `scripts\run-tests.ps1` (backend + frontend suites).

Notes:

- `llama3.2` (3B) runs on most laptops, but citation and planning quality is
  noticeably better with a larger model, e.g. `ollama pull llama3.1:8b` and
  `Knowledge__Chat__Model=llama3.1:8b` in `.env`.
- GitHub, Gmail, Slack, Notion and Google Drive show **Needs OAuth app** until
  you register OAuth apps and fill in the `Integrations__*` values in `.env`
  (see *Integration OAuth setup* below). ToolMesh never shows a provider as
  connected without real credentials.
- External MCP clients (for example Claude Desktop) connect to
  `https://localhost:7161/mcp` with HTTP Basic auth using a client id and secret
  from **MCP gateway → Authorized clients**. They see only enabled tools in that
  client's workspace.

## Local development

Prerequisites: Docker Desktop with Compose, .NET 10 SDK, Node.js 24, and npm.

1. Copy `.env.example` to `.env` and override development values if needed.
2. Start the stack: `docker compose up --build`.
3. Open the frontend at <http://localhost:5173>.
4. API readiness is available at <http://localhost:8080/api/v1/health/ready>;
   liveness is at <http://localhost:8080/api/v1/health/live>.
5. OpenAPI is available in the Development environment at
   <http://localhost:8080/openapi/v1.json>.

The default Compose stack sends API and worker telemetry through the local
OpenTelemetry Collector. Prometheus is available at
<http://localhost:9090>, and Grafana is available at <http://localhost:3000>.
Grafana automatically provisions the ToolMesh operations dashboard for MCP,
agent, RAG, approval, integration, and worker-poll health metrics. Its local
default login is `admin` / `toolmesh-local`; override it with
`GRAFANA_ADMIN_USER` and `GRAFANA_ADMIN_PASSWORD`. Local spans are emitted to
collector logs, and query-string URL attributes are removed before span export.
Prometheus evaluates a stale-worker polling alert. This is a development setup,
not production retention, alert delivery, or Azure monitoring. The worker
retries known transient dependency failures with capped exponential backoff.

Useful commands:

```text
docker compose down
docker compose logs -f api
docker compose run --rm migrate
dotnet build ToolMesh.sln
dotnet test ToolMesh.sln
npm ci --prefix frontend
npm run build --prefix frontend
docker compose --profile ai up --build
```

For frontend/API iteration outside the full Compose stack, start PostgreSQL and
Redis with `docker compose up -d postgres redis`, run the API with
`dotnet run --project backend/ToolMesh.API --launch-profile http`, and start Vite
with `npm run dev --prefix frontend`. The Vite proxy targets the
API's `http://localhost:5217` development profile.

The `ai` profile starts Ollama; downloading a model is a separate action. The
default Compose stack also starts the CPU Sentence-Transformers inference
service for knowledge embeddings; its first startup downloads the model. The
Ollama-backed knowledge answer endpoint requires the `ai` profile and model
download. Start it with `docker compose --profile ai up -d ollama`, then run
`docker compose exec ollama ollama pull llama3.2` (or set another
`Knowledge__Chat__Model` in `.env`). If Ollama is unavailable, answer requests
return a service-unavailable error; search remains available independently.
The Compose credentials are for local development only. Never reuse them in a
shared or production environment.

### HTTPS Compose profile

The default Compose profile is HTTP for isolated local development. To exercise
the HTTPS deployment path, provision a trusted leaf certificate for `localhost`
and an internal API certificate whose subject alternative name includes `api`.
For local development, [mkcert](https://github.com/FiloSottile/mkcert) can
create both certificates and install its local CA into the host trust store:

```powershell
New-Item -ItemType Directory -Force certs
mkcert -install
mkcert -cert-file certs/frontend.crt -key-file certs/frontend.key localhost 127.0.0.1
mkcert -cert-file certs/api.crt -key-file certs/api.key api
Copy-Item "$(mkcert -CAROOT)\rootCA.pem" certs/ca.crt
openssl pkcs12 -export -out certs/api.pfx -inkey certs/api.key -in certs/api.crt -certfile certs/ca.crt
```

Set `API_TLS_CERT_PASSWORD` in `.env` to the password entered when exporting the
PFX. Set `JWT_SIGNING_KEY` and `IntegrationCredentials__EncryptionKey` to
independent, stable random values (for example, generate each with
`openssl rand -base64 32`). The HTTPS profile uses the Production environment
and refuses to start without these secrets. Do not copy `rootCA-key.pem` into
the repository or certificate mount. Then run:

```text
docker compose -f docker-compose.yml -f docker-compose.https.yml up --build
```

The secure profile serves the UI, API, OAuth callbacks, and MCP endpoint
through `https://localhost:5173`. Nginx verifies the
API certificate against `certs/ca.crt`; the API is not published directly to
the host. Keep `PUBLIC_HTTPS_BASE_URL` free of a trailing slash and set it to
the public frontend origin for deployments. Register the resulting HTTPS
callback URIs in each OAuth provider console. Production deployments should
mount certificates from their secret manager and use a publicly trusted
certificate authority rather than mkcert.

### Integration OAuth setup

Configure only the providers you intend to use in `.env`; unset credentials
keep the provider marked unavailable in the integration catalog. Register
each callback URI exactly in its provider console:

- GitHub OAuth App: `Integrations__GitHub__ClientId`,
  `Integrations__GitHub__ClientSecret`, and
  `Integrations__GitHub__RedirectUri` (default callback:
  `http://localhost:8080/api/v1/integrations/github/callback`)
- Google OAuth web client: `Integrations__Google__ClientId`,
  `Integrations__Google__ClientSecret`, and separate
  `Integrations__Gmail__RedirectUri` /
  `Integrations__GoogleDrive__RedirectUri` callbacks. Enable the Gmail and
  Google Drive APIs in the Google Cloud project.
- Slack app: `Integrations__Slack__ClientId`,
  `Integrations__Slack__ClientSecret`, and `Integrations__Slack__RedirectUri`.
  Slack requires an HTTPS redirect URI. Enable token rotation in the Slack
  app's OAuth settings to receive expiring access and rotating refresh tokens.
- Notion OAuth integration: `Integrations__Notion__ClientId`,
  `Integrations__Notion__ClientSecret`, and
  `Integrations__Notion__RedirectUri`; configure its capabilities in Notion.
- `Integrations__FrontendCallbackUri` (default
  `http://localhost:5173/`).
- `IntegrationCredentials__EncryptionKey` (32 random bytes, base64 encoded;
  for example, generate it with `openssl rand -base64 32`).
- For the HTTPS Compose profile, use the HTTPS callback paths on
  `PUBLIC_HTTPS_BASE_URL`; the profile derives callback values from that base
  URL instead of the HTTP defaults above.

Keep all client secrets and the encryption key out of source control. The
encryption key must remain stable while credentials or resumable agent plans
encrypted with it are in use. Google may require OAuth consent-screen
configuration and scope verification before external users can connect.

GitHub, Google, and Slack authorization use PKCE. The health check refreshes
near-expiry tokens and stores rotated refresh tokens; rejected refresh tokens
mark a connection for reauthorization. Providers that issue non-expiring
tokens continue to work without a refresh token. GitHub and Slack tokens are
revoked when a supported integration is removed. Google access can be shared
between Gmail and Drive grants, so revoke that authorization from the Google
Account security settings to avoid unexpectedly disconnecting the other
provider. Notion authorization is revoked from its integration settings.

## Current scope

The repository includes identity/workspaces, registered MCP clients and a
limited Tool Explorer, OAuth connectors for GitHub, Gmail, Google Drive, Slack,
and Notion, and an asynchronous PDF/DOCX/TXT/Markdown knowledge-ingestion
pipeline with pgvector hybrid search and a citation-backed local Ollama answer
endpoint. MCP discovery/lifecycle, durable invocation and discovery history,
full JSON Schema input validation, and an HTTPS Compose profile are
implemented. Connected-source synchronization is implemented for Notion,
GitHub, Gmail, Drive, and Slack. The embedding model and vector dimension are
configurable, with dimensions validated during indexing and search. Durable RAG traces are implemented, with initial retrieval/model failures
recorded without storing prompt content and caller cancellations remaining
cancellations. Agent profiles, conversations, Semantic Kernel planning,
bounded read-only knowledge/MCP execution, persisted execution details, and an
agent chat interface are implemented. Approval execution is wired through a
single-claim endpoint for the original requester, with exact-operation and
policy checks; uncertain provider outcomes are not retried. Agent executions
persist encrypted plans and checkpoints and support bounded, backoff-controlled
resume without repeating completed read-only steps. Approval, MCP, integration
health/disconnection, and synchronization events are recorded in append-only
audit history with credential-free details, workspace filtering, and bounded
CSV export. Agent execution status and redacted
response chunks use authenticated SignalR with polling fallback for status.
Latest Release build and all 142 backend tests pass. Live
PostgreSQL/Ollama/MCP acceptance, audit retention, production alerting,
provider/OAuth acceptance, Azure deployment, and end-to-end release testing
remain incomplete.
The offline RRF evaluation is a small deterministic test fixture, not a
live-service benchmark. See
[docs/DEVELOPMENT_PROGRESS.md](docs/DEVELOPMENT_PROGRESS.md) for the latest
verified status and environment blockers.
