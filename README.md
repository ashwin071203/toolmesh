# ToolMesh Handbook

ToolMesh connects AI assistants to business applications through the
[Model Context Protocol (MCP)](https://modelcontextprotocol.io). It gives a team
one controlled place to connect its tools and knowledge. It also controls what
AI clients and agents may read or change, requires human approval for risky
actions, and records an audit trail of what happened.

This handbook explains what the project does, how it is built, and how to run
it. If you are new to the codebase, read sections 1–4 first.

> **Status:** active development, not release-ready. See
> [Current status and limitations](#15-current-status-and-limitations).

----

## Contents

1. [What ToolMesh is](#1-what-toolmesh-is)
2. [Core concepts](#2-core-concepts)
3. [Feature tour](#3-feature-tour)
4. [System architecture](#4-system-architecture)
5. [Code architecture](#5-code-architecture)
6. [Key flows](#6-key-flows)
7. [Data model](#7-data-model)
8. [Security model](#8-security-model)
9. [Repository layout](#9-repository-layout)
10. [Running locally](#10-running-locally)
11. [Configuration reference](#11-configuration-reference)
12. [Integration OAuth setup](#12-integration-oauth-setup)
13. [Observability](#13-observability)
14. [Testing and CI](#14-testing-and-ci)
15. [Current status and limitations](#15-current-status-and-limitations)
16. [Free-tier demo deployment](#16-free-tier-demo-deployment)
17. [Further documentation](#17-further-documentation)

---

## 1. What ToolMesh is

AI assistants become far more useful when they can read company knowledge and
call business tools. Connecting them directly to every system raises some hard
questions:

- **Who is allowed to see what?** A private document should not leak into
  another user's answer.
- **Which actions are safe?** Searching tasks is harmless; creating, changing or
  deleting records may not be.
- **What happened, and who approved it?** Teams need an audit trail.

ToolMesh sits between AI clients and business systems and answers those
questions:

```mermaid
flowchart LR
    subgraph Clients["AI clients"]
        CD["External MCP clients<br/>e.g. Claude Desktop"]
        UI["ToolMesh web app<br/>chat, knowledge, agents"]
    end

    subgraph TM["ToolMesh"]
        GW["MCP gateway<br/>auth + tool policy"]
        KN["Knowledge<br/>hybrid search + cited answers"]
        AG["Agents<br/>plan → execute → answer"]
        AP["Approvals<br/>human sign-off"]
        AU["Audit history"]
    end

    subgraph Systems["Business systems"]
        MCP["Upstream MCP servers"]
        SaaS["GitHub · Gmail · Google Drive<br/>Slack · Notion"]
        Docs["Uploaded documents<br/>PDF · DOCX · TXT · MD"]
    end

    CD -- "MCP over HTTPS" --> GW
    UI --> KN & AG & AP
    GW --> MCP
    AG --> KN & GW
    AP --> GW
    KN --> SaaS & Docs
    GW & AG & AP & KN -.-> AU
```

**Who uses it:**

| Person | What they do in ToolMesh |
| --- | --- |
| Workspace owner / administrator | Connects integrations, registers MCP servers and clients, sets tool policies, approves sensitive operations |
| Team member | Uploads documents, asks questions, chats with agents, requests approvals |
| Auditor | Reviews and exports the audit history |
| External AI client | Connects to `/mcp` with a client ID and secret and sees only the tools enabled for its workspace |

---

## 2. Core concepts

| Concept | Meaning |
| --- | --- |
| **Workspace** | The tenant boundary. Every integration, document, tool, agent and audit event belongs to exactly one workspace. Users join with a role. |
| **Role** | `Owner`, `Administrator`, `Developer`, `Member`, `Viewer` or `Auditor`. Owners and administrators manage integrations, tools and approvals. |
| **Integration** | An OAuth connection to a provider (GitHub, Gmail, Google Drive, Slack, Notion). Tokens are encrypted at rest. |
| **Knowledge document** | An uploaded file or a synchronized provider item. It is split into chunks and embedded for search. |
| **Knowledge source** | A provider item registered for continuous sync, such as a Notion page or a GitHub repository. |
| **MCP server** | An upstream server that exposes tools. ToolMesh discovers its tools and proxies calls to it. |
| **MCP client** | A registered consumer, such as Claude Desktop, with a client ID and a secret shown once. |
| **Tool policy** | Per-tool setting: enabled or disabled, plus a risk level of `ReadOnly`, `LowRiskWrite`, `SensitiveWrite` or `Destructive`. |
| **Approval policy / request** | Rules saying which operations need human sign-off, and the requests raised under them. |
| **Agent profile** | A configured AI agent: model, allowed tools, and limits on steps, tool calls and tokens. |
| **Agent execution** | One run of an agent: an encrypted plan, its steps and checkpoints, and a streamed response. |
| **Audit event** | An append-only record of a security-relevant action, with credentials removed. |

---

## 3. Feature tour

| Module | What it does | Front-end page |
| --- | --- | --- |
| **Identity & workspaces** | Registration, email verification and password reset (via SMTP; Mailpit locally), JWT access tokens with refresh tokens, workspaces, invitations and roles | Landing, Workspaces |
| **Integrations** | OAuth connect, health check, token refresh, and disconnect for GitHub, Gmail, Google Drive, Slack and Notion | Integrations |
| **MCP gateway** | Registers upstream MCP servers, discovers their tools, keeps discovery history, validates input against JSON Schema, applies per-tool policy, registers clients and rotates their secrets, and offers a Tool Explorer | MCP gateway |
| **Knowledge** | Uploads with durable asynchronous indexing; provider source sync; hybrid keyword + vector search; optional reranking; cited answers from a local LLM; retrieval traces | Knowledge |
| **Agents** | Agent profiles and conversations; Semantic Kernel planning; bounded read-only knowledge and MCP execution; clarification questions; streamed responses; cancellation; resume after failure | AI agents |
| **Approvals** | Approval policies, requests, decisions by a *different* administrator, and a single-claim execution by the original requester | Approvals |
| **Audit** | Append-only audit history, workspace filtering, and bounded CSV export | Audit |
| **Health & observability** | Liveness and readiness endpoints, OpenTelemetry, Prometheus metrics and alerts, Grafana dashboard | Health, Dashboard |

---

## 4. System architecture

ToolMesh is a **modular monolith with an independently deployable worker**
([ADR 0001](docs/architecture/decisions/0001-modular-monolith.md)). One API
process serves the web app, the REST API, the SignalR hub and the MCP endpoint.
A separate worker process handles slow background work. Both share the same
application and infrastructure code.

```mermaid
flowchart TB
    Browser["Browser<br/>React 19 + Vite SPA"]
    ExtMcp["External MCP client"]

    subgraph Edge["Edge"]
        Nginx["nginx / Vite dev proxy<br/>serves SPA, proxies /api, /hubs, /mcp"]
    end

    subgraph App[".NET 10 application"]
        API["ToolMesh.API<br/>REST /api/v1 · SignalR /hubs · MCP /mcp"]
        Worker["ToolMesh.Workers<br/>ingestion + source sync loop"]
    end

    subgraph Data["State"]
        PG[("PostgreSQL 17<br/>+ pgvector")]
        Redis[("Redis<br/>OAuth state, locks")]
        Obj[("MinIO / Azure Blob<br/>original files")]
    end

    subgraph AI["Model services"]
        Emb["Text Embeddings Inference<br/>all-MiniLM-L6-v2, 384-d"]
        Rerank["TEI reranker<br/>ms-marco cross-encoder, optional"]
        Ollama["Ollama<br/>llama3.2 by default"]
    end

    subgraph Ext["External"]
        Providers["GitHub · Google · Slack · Notion APIs"]
        Upstream["Upstream MCP servers<br/>incl. bundled Dev MCP server"]
        SMTP["SMTP / Mailpit"]
    end

    subgraph Obs["Observability"]
        OTel["OpenTelemetry Collector"] --> Prom["Prometheus"] --> Graf["Grafana"]
    end

    Browser --> Nginx --> API
    ExtMcp -- "HTTPS + Basic auth" --> Nginx
    API <--> PG & Redis & Obj
    Worker <--> PG & Redis & Obj
    API --> Emb & Rerank & Ollama
    Worker --> Emb
    API & Worker --> Providers
    API --> Upstream
    API --> SMTP
    API & Worker -. telemetry .-> OTel
```

### Runtime components

| Component | Local address | Role |
| --- | --- | --- |
| Frontend (Vite dev / nginx) | `http://localhost:5173` | SPA. Proxies `/api`, `/hubs` and `/mcp` to the API. |
| API | `http://localhost:5217` (script) or `:8080` (Compose) | REST, SignalR, MCP endpoint, OAuth callbacks |
| MCP endpoint for AI clients | `https://localhost:7161/mcp` | MCP over HTTPS. Requires a registered client ID and secret. |
| Worker | — | Polls every 2 s for ingestion jobs and due source syncs, backing off when transient failures occur |
| Dev MCP server | `https://localhost:7300/mcp` | Bundled demo MCP server with team-task tools |
| PostgreSQL + pgvector | `localhost:5432` | All relational data and chunk embeddings |
| Redis | `localhost:6379` | One-time OAuth state, token-refresh locks |
| MinIO | `localhost:9000` (console `:9001`) | Private bucket for original uploaded files |
| Embeddings (TEI) | `localhost:8081` | Sentence-Transformers embeddings |
| Reranker (TEI, `reranker` profile) | `localhost:8082` | Optional cross-encoder reranking |
| Ollama (`ai` profile or host install) | `localhost:11434` | Answer generation, query refinement, agent planning |
| Mailpit | `localhost:8025` | Captures verification and reset emails |
| Prometheus / Grafana | `localhost:9090` / `localhost:3000` | Metrics and dashboard (Compose stack) |

### Technology stack

| Layer | Technologies |
| --- | --- |
| Backend | .NET 10, ASP.NET Core, EF Core + Npgsql, pgvector, FluentValidation, Serilog, BCrypt, JWT bearer auth, SignalR |
| MCP | `ModelContextProtocol.AspNetCore` / `.Core`, `JsonSchema.Net` for input validation |
| AI | Microsoft Semantic Kernel (OpenAI-compatible connector), Ollama, Hugging Face Text Embeddings Inference |
| Documents | PdfPig (PDF), DocumentFormat.OpenXml (DOCX) |
| Storage | MinIO SDK locally, Azure Blob Storage in the cloud |
| Frontend | React 19, TypeScript, Vite, React Router, TanStack Query, Zustand, React Hook Form + Zod, React-Bootstrap, SignalR client, Vitest, oxlint |
| Ops | Docker Compose, OpenTelemetry, Prometheus, Grafana, OpenTofu/Terraform for Azure, GitHub Actions |

---

## 5. Code architecture

The backend follows clean-architecture layering. Project references point
**inward**: Domain depends on nothing, Application depends on Domain, and
Infrastructure, API and Workers depend on Application.

```mermaid
flowchart TB
    API["ToolMesh.API<br/>controllers, auth handlers,<br/>SignalR hub, MCP protocol handlers"]
    Workers["ToolMesh.Workers<br/>background polling loop"]
    Infra["ToolMesh.Infrastructure<br/>EF Core, Redis, MinIO/Blob,<br/>OAuth providers, connectors,<br/>Ollama, TEI, Semantic Kernel"]
    App["ToolMesh.Application<br/>use-case services, abstractions,<br/>DTOs, validation, telemetry"]
    Domain["ToolMesh.Domain<br/>entities and enums"]

    API --> App
    API --> Infra
    Workers --> App
    Workers --> Infra
    Infra --> App
    App --> Domain
```

| Project | Responsibility | Look here first |
| --- | --- | --- |
| [ToolMesh.Domain](backend/ToolMesh.Domain) | Persistence-agnostic entities grouped by module: `Auth`, `Workspaces`, `Integrations`, `McpGateway`, `Knowledge`, `Agents`, `Approvals`, `Audit` | Entity classes |
| [ToolMesh.Application](backend/ToolMesh.Application) | Business rules. `Abstractions/<Module>` defines interfaces; `Features/<Module>` implements services such as `KnowledgeService`, `ApprovalService` and `IntegrationService` | `Features/` |
| [ToolMesh.Infrastructure](backend/ToolMesh.Infrastructure) | Adapters for the outside world: `ToolMeshDbContext` and migrations, OAuth providers, provider connectors, object storage, embedding, reranking and LLM clients, the Semantic Kernel agent engine, AES-GCM credential protector | [DependencyInjection.cs](backend/ToolMesh.Infrastructure/DependencyInjection.cs) |
| [ToolMesh.API](backend/ToolMesh.API) | HTTP surface: versioned controllers under `/api/v1`, the MCP client Basic-auth handler, `AgentExecutionHub`, health checks, production configuration validation | [Program.cs](backend/ToolMesh.API/Program.cs) |
| [ToolMesh.Workers](backend/ToolMesh.Workers) | Hosted service that alternately processes the next ingestion job and the next due knowledge-source sync | [Worker.cs](backend/ToolMesh.Workers/Worker.cs) |
| [ToolMesh.DevMcpServer](backend/ToolMesh.DevMcpServer) | Standalone MCP server with task tools (`search_tasks`, `create_task`, …) stored on disk, for testing without third-party accounts | `TaskTools.cs` |
| [ToolMesh.Tests](backend/ToolMesh.Tests) | xUnit tests: services, connectors, endpoint behaviour, persistence, configuration | — |

### Frontend structure

The SPA in [frontend/src](frontend/src) is organized by feature:

```text
frontend/src/
├── app/          # app shell, routing, providers
├── layouts/      # page layouts
├── pages/        # top-level pages (e.g. AuthLanding)
├── features/     # one folder per module:
│   ├── auth  workspaces  integrations  mcp-gateway  knowledge
│   └── agents  approvals  audit  dashboard  health
├── components/   # shared UI components
├── shared/       # API client, utilities
└── styles/       # theme
```

Each feature folder holds its `components/` and `services/`. Server state uses
TanStack Query, and agent responses stream over SignalR.

---

## 6. Key flows

### 6.1 Connecting an integration (OAuth authorization-code flow)

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Workspace admin
    participant SPA as ToolMesh SPA
    participant API as ToolMesh API
    participant R as Redis
    participant P as Provider (e.g. Notion)
    participant DB as PostgreSQL

    Admin->>SPA: Click "Connect"
    SPA->>API: POST /integrations/{ws}/{provider}/authorization
    API->>API: Check role is Owner/Administrator
    API->>R: Store one-time state (10 min TTL, + PKCE verifier if used)
    API-->>SPA: { authorizationUrl }
    SPA->>P: Browser redirect to consent screen
    P-->>API: GET /integrations/{provider}/callback?code&state
    API->>R: GETDEL state (single use)
    API->>P: Exchange code for tokens
    API->>P: Verify identity (e.g. /users/me)
    API->>DB: Save AES-GCM-encrypted access/refresh tokens
    API-->>SPA: Redirect to FrontendCallbackUri?integration=…&status=connected
```

GitHub, Google and Slack use PKCE. Notion uses its standard authorization-code
flow with HTTP Basic client authentication. Tokens close to expiry are
refreshed before use, and a rejected refresh marks the connection for
reauthorization.

### 6.2 Document ingestion

```mermaid
flowchart LR
    U["Upload<br/>PDF/DOCX/TXT/MD ≤ 10 MiB"] --> A["API validates<br/>202 Accepted"]
    A --> S[("MinIO<br/>private object")]
    A --> J[("Ingestion job<br/>in PostgreSQL")]
    J --> W["Worker claims job"]
    W --> X["Extract text<br/>PdfPig / OpenXml"]
    X --> C["Chunk<br/>800 chars, 120 overlap"]
    C --> E["Embed via TEI<br/>384-d vectors"]
    E --> V[("Chunks + vectors<br/>pgvector")]
    V --> D["New version becomes current"]
```

Connected sources (Notion pages, GitHub repositories, Gmail, Drive, Slack
channels) go through the same pipeline. The worker reads them with the
connection's decrypted token. If a provider returns 401, 403 or 404, the source
is disabled and its content drops out of search.

### 6.3 Cited answers (retrieval-augmented generation)

```mermaid
sequenceDiagram
    autonumber
    actor User
    participant API as Knowledge API
    participant DB as PostgreSQL + pgvector
    participant Emb as Embeddings (TEI)
    participant Rr as Reranker (optional)
    participant LLM as Ollama

    User->>API: POST /knowledge/answers { question }
    API->>Emb: Embed question
    API->>DB: Keyword search + vector search<br/>(workspace + document ACL filtered)
    API->>API: Weighted reciprocal-rank fusion
    opt Too few results
        API->>LLM: Suggest ≤ 2 refined queries
        API->>DB: Re-search (same authorization checks)
    end
    opt Reranking enabled
        API->>Rr: Rerank candidates
    end
    alt No evidence
        API-->>User: Insufficient evidence (model not called)
    else Evidence found (≤ 8 passages)
        API->>LLM: Answer using only cited passages
        API->>API: Accept only known citation IDs, set isGrounded
        API->>DB: Store trace (IDs only, no raw text)
        API-->>User: Answer + resolved citations + trace ID
    end
```

### 6.4 External AI client calling a tool through the MCP gateway

```mermaid
sequenceDiagram
    autonumber
    participant C as MCP client (e.g. Claude Desktop)
    participant GW as ToolMesh /mcp
    participant DB as PostgreSQL
    participant S as Upstream MCP server

    C->>GW: tools/list (HTTPS, Basic client-id:secret)
    GW->>DB: Validate credentials + scopes (workspace:read, tool:invoke)
    GW-->>C: Only tools enabled in the client's workspace
    C->>GW: tools/call name + arguments
    GW->>GW: Validate arguments against the tool's JSON Schema
    GW->>GW: Check tool policy and risk level
    GW->>S: Forward call
    S-->>GW: Result
    GW->>DB: Record invocation + audit event
    GW-->>C: Result
```

### 6.5 Approvals for sensitive operations

Writes that a policy covers cannot run directly. A second administrator has to
approve them first:

```mermaid
stateDiagram-v2
    [*] --> Pending: Requester submits exact operation
    Pending --> Approved: Different admin approves
    Pending --> Rejected: Admin rejects
    Pending --> Expired: 24 h elapse
    Pending --> Invalidated: Policy changed/disabled or operation hash mismatch
    Approved --> Executing: Original requester claims execution (single claim)
    Executing --> Completed
    Executing --> Failed
    Executing --> UnknownOutcome: Provider result uncertain (never auto-retried)
    Rejected --> [*]
    Expired --> [*]
    Invalidated --> [*]
    Completed --> [*]
    Failed --> [*]
    UnknownOutcome --> [*]
```

### 6.6 Agent execution

```mermaid
flowchart TB
    Q["User message"] --> P["Plan with Semantic Kernel<br/>≤ MaximumIterations steps,<br/>≤ MaximumToolCalls MCP steps"]
    P --> CL{"Needs clarification?"}
    CL -- yes --> ASK["Ask user a question"]
    CL -- no --> ENC["Persist encrypted plan"]
    ENC --> LOOP["Execute each step:<br/>knowledge search or read-only MCP tool"]
    LOOP --> CK["Checkpoint step result<br/>redacted, ≤ 4,000 chars"]
    CK --> LOOP
    LOOP --> FIN["Compose final answer from evidence"]
    FIN --> STR["Stream redacted chunks<br/>over SignalR /hubs/agent-executions"]
    LOOP -. failure .-> RES["Bounded resume with backoff,<br/>skipping completed steps"]
    RES --> LOOP
```

Agents execute only **read-only** steps. Writes go through the approval flow.
Users can cancel an active execution.

---

## 7. Data model

A simplified view of the main entities (all scoped by workspace):

```mermaid
erDiagram
    USER ||--o{ WORKSPACE_MEMBER : "has"
    WORKSPACE ||--o{ WORKSPACE_MEMBER : "has"
    WORKSPACE ||--o{ WORKSPACE_INVITATION : "sends"
    WORKSPACE ||--o{ INTEGRATION_CONNECTION : "owns"
    INTEGRATION_CONNECTION ||--o{ KNOWLEDGE_SOURCE : "syncs"
    WORKSPACE ||--o{ KNOWLEDGE_DOCUMENT : "owns"
    KNOWLEDGE_SOURCE ||--o{ KNOWLEDGE_DOCUMENT : "produces"
    KNOWLEDGE_DOCUMENT ||--o{ KNOWLEDGE_DOCUMENT_CHUNK : "split into"
    KNOWLEDGE_DOCUMENT ||--o{ KNOWLEDGE_INGESTION_JOB : "queued as"
    WORKSPACE ||--o{ KNOWLEDGE_RETRIEVAL_TRACE : "records"
    WORKSPACE ||--o{ MCP_SERVER : "registers"
    MCP_SERVER ||--o{ MCP_TOOL : "exposes"
    MCP_SERVER ||--o{ MCP_DISCOVERY_RUN : "history"
    WORKSPACE ||--o{ MCP_CLIENT : "authorizes"
    MCP_CLIENT ||--o{ MCP_CLIENT_CREDENTIAL : "uses"
    MCP_TOOL ||--o{ MCP_INVOCATION : "invoked as"
    WORKSPACE ||--o{ APPROVAL_POLICY : "defines"
    APPROVAL_POLICY ||--o{ APPROVAL_REQUEST : "governs"
    APPROVAL_REQUEST ||--o{ APPROVAL_DECISION : "receives"
    WORKSPACE ||--o{ AGENT_PROFILE : "configures"
    AGENT_PROFILE ||--o{ AGENT_CONVERSATION : "hosts"
    AGENT_CONVERSATION ||--o{ AGENT_CONVERSATION_MESSAGE : "contains"
    AGENT_CONVERSATION ||--o{ AGENT_EXECUTION : "runs"
    AGENT_EXECUTION ||--o{ AGENT_EXECUTION_STEP : "has"
    WORKSPACE ||--o{ AUDIT_EVENT : "logs"
```

The source of truth is
[ToolMeshDbContext.cs](backend/ToolMesh.Infrastructure/Persistence/ToolMeshDbContext.cs)
and its EF Core migrations under `backend/ToolMesh.Infrastructure/Persistence/Migrations`.

---

## 8. Security model

| Concern | How ToolMesh handles it |
| --- | --- |
| User authentication | BCrypt password hashes, short-lived JWT access tokens, stored refresh tokens, email verification |
| MCP client authentication | HTTP Basic with a client ID and secret on `/mcp` only. Secrets are shown once and can be rotated or revoked. HTTPS is required. A user JWT is not accepted there. |
| Authorization | Every query is scoped to a workspace and checked against the caller's role. Private documents are visible only to their uploader and admins. Provider-synced documents are visible only to the integration owner. |
| Secrets at rest | OAuth tokens and agent plans are encrypted with AES-GCM using `IntegrationCredentials__EncryptionKey`. This key must stay stable while data encrypted with it exists. |
| OAuth safety | Random single-use state in Redis (10-minute TTL), PKCE where the provider supports it, HTTPS redirect URIs (HTTP only on loopback) |
| Tool safety | JSON Schema validation, per-tool enable flag and risk level, approvals for sensitive operations, no automatic retry when an outcome is uncertain |
| Privacy in logs and traces | Health output omits connection strings. Retrieval traces store IDs, never prompts, answers or excerpts. Query strings are stripped from telemetry spans. Agent output is redacted as it streams. |
| Production guardrails | `ProductionConfigurationValidator` refuses to start with missing or insecure secrets. The HTTPS Compose profile runs in Production mode. |

Keep `.env` out of source control. Only `.env.example` is tracked.

---

## 9. Repository layout

```text
toolmesh/
├── backend/                     # .NET solution projects (see §5)
├── frontend/                    # React + Vite SPA
├── infrastructure/
│   ├── docker/                  # Dockerfiles, nginx (HTTP + HTTPS) configs
│   ├── observability/           # OTel collector, Prometheus rules, Grafana dashboards
│   └── azure/                   # OpenTofu/Terraform for Azure
├── scripts/                     # start-local, stop-local, run-tests, Import-DotEnv
├── docs/                        # spec, progress, verification, API catalog, ADRs
├── docker-compose.yml           # full local stack
├── docker-compose.https.yml     # HTTPS overlay (Production mode)
├── .env.example                 # configuration template
└── ToolMesh.sln
```

---

## 10. Running locally

### 10.1 Quick start (one command)

**Prerequisites:** Docker Desktop (running and not paused), .NET 10 SDK,
Node.js 24, and [Ollama](https://ollama.com) with a model pulled once:

```powershell
ollama pull llama3.2
powershell -ExecutionPolicy Bypass -File scripts\start-local.ps1
```

The script does the following:

1. Creates `.env` from `.env.example` and generates a credential-encryption key
   if one is missing.
2. Starts PostgreSQL+pgvector, Redis, MinIO, Mailpit and the embeddings server
   in Docker, and waits until they are healthy.
3. Trusts the .NET HTTPS development certificate (Windows asks once; click
   **Yes**).
4. Builds the solution and applies EF Core migrations.
5. Opens windows for the API, the worker, the Dev MCP server and the Vite
   frontend. Re-running it skips anything already running.

| What | URL |
| --- | --- |
| ToolMesh app | <http://localhost:5173> |
| API readiness | <http://localhost:5217/api/v1/health/ready> |
| Mailpit (verification / reset emails) | <http://localhost:8025> |
| MinIO console | <http://localhost:9001> |
| Dev MCP server (register in MCP gateway) | <https://localhost:7300/mcp> |
| ToolMesh MCP endpoint for AI clients | <https://localhost:7161/mcp> (HTTP Basic: client ID + secret) |

Stop everything with `scripts\stop-local.ps1`. Add `-RemoveVolumes` to wipe the
data. Run all test suites with `scripts\run-tests.ps1`.

### 10.2 First walkthrough

1. Register an account on the landing page. The verification email appears in
   Mailpit.
2. Create a workspace under **Workspaces**.
3. Under **Knowledge**, upload a document and ask a question. The answer comes
   back with citations.

To try tools, agents and approvals without any third-party account, use the
bundled **Dev MCP server**:

1. **MCP gateway** → register server `https://localhost:7300/mcp` → *Connect / discover*.
2. Select `search_tasks`, set **Read-only**, tick **Enabled**, then *Save tool
   policy*. Register a client and use *Validate and invoke* in the Tool Explorer.
3. **Approvals** → pick `create_task` in *Discovered tool* and *Save* a policy.
   Back in the Tool Explorer, set `create_task` to **Sensitive write** and
   enable it.
4. **Approvals** → *Request approval for an MCP operation*. A **different**
   administrator approves it (invite one under **Workspaces → Team**). The
   requester then clicks *Execute approved operation*.
5. **AI agents** → configure an agent with the allowed tool names and ask
   "Which open tasks are assigned to priya?".

**Connecting an external MCP client:** point it at `https://localhost:7161/mcp`
with HTTP Basic auth, using a client ID and secret from **MCP gateway →
Authorized clients**. The client sees only enabled tools in its workspace.

**Notes:**

- `llama3.2` (3B) runs on most laptops. Citation and planning quality is
  noticeably better with a larger model, for example `ollama pull llama3.1:8b`
  plus `Knowledge__Chat__Model=llama3.1:8b` in `.env`.
- GitHub, Gmail, Slack, Notion and Google Drive show **Needs OAuth app** until
  you register OAuth apps and fill in the `Integrations__*` values (see
  [§12](#12-integration-oauth-setup)). ToolMesh never shows a provider as
  connected without real credentials.

### 10.3 Full Docker Compose stack

1. Copy `.env.example` to `.env` and override values if needed.
2. Run `docker compose up --build`.
3. Open <http://localhost:5173>. API readiness is at
   <http://localhost:8080/api/v1/health/ready> and liveness at
   `/api/v1/health/live`. In Development, OpenAPI is at
   <http://localhost:8080/openapi/v1.json>.

Optional profiles:

| Profile | Adds | Command |
| --- | --- | --- |
| `ai` | Ollama container | `docker compose --profile ai up -d ollama`, then `docker compose exec ollama ollama pull llama3.2` |
| `reranker` | Cross-encoder reranker | `docker compose --profile reranker up -d`, with `Knowledge__Retrieval__EnableReranking=true` |

If Ollama is unavailable, answer requests return `503`. Search keeps working
on its own.

Useful commands:

```text
docker compose down
docker compose logs -f api
docker compose run --rm migrate
dotnet build ToolMesh.sln
dotnet test ToolMesh.sln
npm ci --prefix frontend
npm run build --prefix frontend
```

To iterate on the API outside Compose:

1. Start the dependencies with `docker compose up -d postgres redis`.
2. Run the API with `dotnet run --project backend/ToolMesh.API --launch-profile http`.
3. Run the frontend with `npm run dev --prefix frontend`. The Vite proxy targets
   `http://localhost:5217`.

The Compose credentials are for local development only. Never reuse them in a
shared or production environment.

### 10.4 HTTPS Compose profile

The HTTPS overlay exercises the production path: TLS at nginx, TLS between
nginx and the API, and Production-mode configuration checks. Create
certificates with [mkcert](https://github.com/FiloSottile/mkcert):

```powershell
New-Item -ItemType Directory -Force certs
mkcert -install
mkcert -cert-file certs/frontend.crt -key-file certs/frontend.key localhost 127.0.0.1
mkcert -cert-file certs/api.crt -key-file certs/api.key api
Copy-Item "$(mkcert -CAROOT)\rootCA.pem" certs/ca.crt
openssl pkcs12 -export -out certs/api.pfx -inkey certs/api.key -in certs/api.crt -certfile certs/ca.crt
```

Then set these values in `.env`:

- `API_TLS_CERT_PASSWORD`: the password you entered when exporting the PFX.
- `JWT_SIGNING_KEY` and `IntegrationCredentials__EncryptionKey`: independent,
  stable random values. Generate each with `openssl rand -base64 32`.
- `PUBLIC_HTTPS_BASE_URL`: no trailing slash, for example
  `https://localhost:5173`.

Never copy `rootCA-key.pem` into the repository or the certificate mount. Then
run:

```text
docker compose -f docker-compose.yml -f docker-compose.https.yml up --build
```

The UI, API, OAuth callbacks and MCP endpoint are then all served through
`https://localhost:5173`. The API is not published directly to the host. In
this profile, every OAuth redirect URI is derived from `PUBLIC_HTTPS_BASE_URL`:

```text
${PUBLIC_HTTPS_BASE_URL}/api/v1/integrations/{github|gmail|googledrive|slack|notion}/callback
```

Production deployments should mount certificates from a secret manager and use
a publicly trusted certificate authority rather than mkcert.

---

## 11. Configuration reference

Configuration comes from environment variables. A double underscore maps to a
configuration section, so `Knowledge__Chat__Model` becomes
`Knowledge:Chat:Model`. The full template is
[.env.example](.env.example). The most important groups are:

| Group | Key examples | Notes |
| --- | --- | --- |
| Security | `JWT_SIGNING_KEY`, `IntegrationCredentials__EncryptionKey` | Required in Production. The encryption key is 32 random bytes, base64-encoded. |
| HTTPS | `PUBLIC_HTTPS_BASE_URL`, `API_TLS_CERT_PASSWORD`, `TLS_CERT_DIR` | HTTPS profile only |
| Integrations | `Integrations__<Provider>__ClientId` / `ClientSecret` / `RedirectUri`, `Integrations__FrontendCallbackUri` | Google uses one client with separate Gmail and Drive redirect URIs |
| Embeddings | `Knowledge__Embeddings__Endpoint`, `KNOWLEDGE_EMBEDDINGS_MODEL`, `KNOWLEDGE_EMBEDDINGS_DIMENSIONS` | Default `all-MiniLM-L6-v2`, 384 dimensions. Dimensions are validated during indexing and search. |
| Retrieval | `Knowledge__Retrieval__CandidateMultiplier`, `ReciprocalRankConstant`, `KeywordWeight`, `SemanticWeight`, `MinimumResultsBeforeRefinement`, `MaximumRefinementQueries`, `EnableReranking` | Bounds are validated at startup |
| Answers | `Knowledge__Chat__Endpoint`, `Knowledge__Chat__Model` | Default Ollama `llama3.2` |
| Agents | `Agents__Models__OpenAICompatible__Endpoint` / `ApiKey` | OpenAI-compatible model endpoint for agents |
| Storage | `Storage:Minio:*` | Private bucket. Database rows keep object keys, never public URLs. |
| Observability | `GRAFANA_ADMIN_USER`, `GRAFANA_ADMIN_PASSWORD` | Local Grafana defaults to `admin` / `toolmesh-local` |

---

## 12. Integration OAuth setup

Configure only the providers you intend to use. A provider without credentials
stays marked unavailable in the catalog. Register each callback URI **exactly**
in the provider console.

| Provider | Variables | Default HTTP callback | Notes |
| --- | --- | --- | --- |
| GitHub OAuth App | `Integrations__GitHub__ClientId`, `…__ClientSecret`, `…__RedirectUri` | `http://localhost:8080/api/v1/integrations/github/callback` | PKCE. Tokens are revoked on disconnect. |
| Google (Gmail + Drive) | `Integrations__Google__ClientId`, `…__ClientSecret`, `Integrations__Gmail__RedirectUri`, `Integrations__GoogleDrive__RedirectUri` | `…/gmail/callback`, `…/googledrive/callback` | PKCE. Enable the Gmail and Drive APIs. Read-only scopes. |
| Slack app | `Integrations__Slack__ClientId`, `…__ClientSecret`, `…__RedirectUri` | must be HTTPS | PKCE. Enable token rotation. Tokens are revoked on disconnect. |
| Notion public integration | `Integrations__Notion__ClientId`, `…__ClientSecret`, `…__RedirectUri` | `http://localhost:8080/api/v1/integrations/notion/callback` | Authorization-code flow. The code only reads content. Revoke access from Notion's settings. |

Also set `Integrations__FrontendCallbackUri` (default `http://localhost:5173/`)
and `IntegrationCredentials__EncryptionKey`.

> The redirect URI depends on how you run ToolMesh. With `start-local.ps1` the
> API is on port 5217, so use `http://localhost:5217/api/v1/integrations/<provider>/callback`.
> With plain Compose it is port 8080. With the HTTPS profile it is
> `${PUBLIC_HTTPS_BASE_URL}/api/v1/integrations/<provider>/callback`.

Token lifecycle:

- The health check refreshes tokens within 5 minutes of expiry and stores
  rotated refresh tokens.
- A rejected refresh marks the connection for reauthorization.
- Gmail and Drive may share one Google grant. Revoke it from Google Account
  security settings rather than in ToolMesh.
- Google may require consent-screen configuration and scope verification before
  external users can connect.

---

## 13. Observability

- **Health:** `/api/v1/health/live` (process only) and `/api/v1/health/ready`
  (PostgreSQL + Redis, returns `503` when a dependency is down).
- **Telemetry:** the API and worker export OpenTelemetry to the local collector.
  URL query strings are removed before spans are exported.
- **Metrics:** Prometheus (<http://localhost:9090>) scrapes MCP, agent, RAG,
  approval, integration and worker-poll metrics, and evaluates a stale-worker
  alert.
- **Dashboards:** Grafana (<http://localhost:3000>) provisions the ToolMesh
  operations dashboard automatically.
- **Logs:** Serilog to the console and to files.

This is a development setup. It does not cover production retention, alert
delivery or Azure Monitor configuration.

---

## 14. Testing and CI

```powershell
scripts\run-tests.ps1          # backend + frontend
dotnet test ToolMesh.sln       # backend xUnit suite
npm test --prefix frontend     # Vitest (run from PowerShell on Windows)
```

GitHub Actions ([.github/workflows/ci.yml](.github/workflows/ci.yml)) runs four
jobs:

| Job | Steps |
| --- | --- |
| backend | restore → Release build → tests |
| frontend | `npm ci` → build → lint (oxlint) → tests |
| legacy_azure_config | `tofu fmt`, `init`, `validate` on retained Azure IaC |
| containers | `docker compose config` and image builds |

The deployment target is a Render API with a Cloudflare Pages frontend.
Azure IaC remains in the repository as a legacy reference; its deployment
workflow has been removed.

---

## 15. Current status and limitations

**Results of the latest local check on 2026-11-26:**

- The solution build passed (6/6 projects).
- Backend tests passed (172/172).
- The frontend build and tests passed.
- The stack ran live on localhost against real PostgreSQL/pgvector, Redis,
  MinIO, the embeddings server and Ollama. These worked end to end:
  registration, workspace creation, document upload → worker indexing → hybrid
  search, cited answers, and a multi-step agent conversation.

**Not yet verified or complete:**

- Provider OAuth against real apps
- The HTTPS MCP endpoint in production conditions
- Render and Cloudflare Pages deployment
- Audit retention
- Production alerting
- End-to-end release testing

`isGrounded` is a syntactic check: every answer sentence must carry a resolved
citation. It does not semantically verify the answer. The offline RRF
evaluation is a small deterministic fixture, not a live benchmark.

See [docs/DEVELOPMENT_PROGRESS.md](docs/DEVELOPMENT_PROGRESS.md) and
[docs/VERIFICATION_REPORT.md](docs/VERIFICATION_REPORT.md) for the detailed,
dated record.

---

## 16. Free-tier demo deployment

The current deployment target is a **Render free web service** for the .NET API
and **Cloudflare Pages** for the static React frontend. The Render Blueprint is
[`render.yaml`](render.yaml); Cloudflare Pages Functions proxy `/api`, `/hubs`,
and `/mcp` through the same Pages origin so the refresh cookie and SignalR
requests remain same-origin.

### Setup

1. Create a Cloudflare Pages project named `toolmesh-demo` from this repository.
   Set the root directory to `frontend`, the build command to
   `npm ci && npm run build`, and the output directory to `dist`. The
   [`frontend/wrangler.toml`](frontend/wrangler.toml) configures the Pages
   project and Functions build.
2. Create an R2 bucket and a scoped S3 API token. R2 is used through the
   application's MinIO-compatible S3 client; bucket data is separate from the
   Render service's ephemeral filesystem.
3. In Render, create a Blueprint from this repository's `render.yaml` and use
   its free plans. When prompted, set the R2 endpoint, access key, secret key,
   bucket name, and the Pages URL for `Auth__FrontendBaseUrl` and
   `Integrations__FrontendCallbackUri`.
4. After Render creates the API, set `RENDER_API_ORIGIN` under `[vars]` in
   [`frontend/wrangler.toml`](frontend/wrangler.toml) to the API's HTTPS
   origin and redeploy Pages. The file is the source of truth for Pages
   settings, so a dashboard value is not used.

**Live demo:** <https://toolmesh-demo.pages.dev> (API:
`https://toolmesh-api-k9a2.onrender.com`). The Pages proxy replays a request
only when Cloudflare reports a 522, meaning that it never reached Render.
5. Verify the API at `/api/v1/health/ready` through the Pages origin. A sleeping
   Render service can take about a minute to wake up.

The Render service applies EF migrations at startup. This is enabled only for
the Render demo; production deployments should use a separate migration job.

### Free-tier limitations

This is a best-effort **demo**, not a production deployment or a guarantee of
zero charges. Render free web services sleep after 15 minutes without traffic,
have ephemeral local filesystems, and limited compute. Render free Postgres is
limited to 1 GB and expires after 30 days; free Key Value has 25 MB and does not
persist across restarts. Watch provider quotas and billing controls.

The free Blueprint does not run the background worker, embeddings model, or
chat model. As a result, queued document indexing and source synchronization,
retrieval answers, and agent chat are unavailable. Email delivery also needs a
separately configured SMTP provider. Do not upload important or sensitive data
to this demo.

The previous Azure deployment workflow was removed to prevent accidental
provisioning. The OpenTofu configuration remains under
[`infrastructure/azure`](infrastructure/azure) as a legacy reference; see its
[README](infrastructure/azure/README.md) for Azure-specific prerequisites and
cost warnings.

---

## 17. Further documentation

| Document | Contents |
| --- | --- |
| [docs/MASTER_DEVELOPMENT_PROMPT.md](docs/MASTER_DEVELOPMENT_PROMPT.md) | Complete product specification |
| [docs/architecture/architecture.md](docs/architecture/architecture.md) | Architecture notes and retrieval design |
| [docs/architecture/decisions](docs/architecture/decisions) | Architecture decision records |
| [docs/api/README.md](docs/api/README.md) | REST API catalog and behaviour details |
| [docs/DEVELOPMENT_PROGRESS.md](docs/DEVELOPMENT_PROGRESS.md) | Implementation progress log |
| [docs/VERIFICATION_REPORT.md](docs/VERIFICATION_REPORT.md) | Verified results and blockers |
| [MANUAL_ACTIONS.md](MANUAL_ACTIONS.md) | Steps that need a human (OAuth apps, certificates, cloud accounts) |
