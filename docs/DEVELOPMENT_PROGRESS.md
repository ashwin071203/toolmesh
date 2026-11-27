# Development Progress

Last updated: 2026-11-17

## Current session update

- Added bounded document-ingestion outcome and duration metrics for indexed,
  failed, and retry-scheduled jobs, with Grafana rate and p95 panels. The
  Release solution build and all 144 backend tests pass; live metric export and
  dashboard loading remain unverified.
- Added bounded MCP server discovery connectivity outcome and duration metrics
  with Grafana panels. These report explicit discovery attempts, not continuous
  server availability; periodic probing and live dashboard validation remain
  outstanding.
- Implemented Phase 2 email verification and password reset with expiring
  one-time tokens stored as hashes, SMTP delivery, browser refresh cookies,
  frontend refresh restoration, and verification/reset UI. Workspace editing,
  active-workspace selection, owner transfer, invitation expiry/reissue, and
  invitation email delivery are also implemented. Live SMTP and migration
  acceptance remain outstanding.
- Added Phase 7 streamed final responses over authenticated, workspace-member
  SignalR groups. Response chunks are incrementally redacted before publication;
  a regression test covers a secret split across model chunks. Release build
  and the backend suite pass, but live Ollama/SignalR acceptance remains
  outstanding.
- Extended Phase 10 integration lifecycle auditing to record health checks and
  disconnections with workspace/user attribution and status-only details. Added
  a regression test confirming access and refresh tokens are excluded.
- Added a localhost-only Grafana service to Compose with provisioned Prometheus
  datasource and a dashboard for existing MCP/agent invocation rates and
  duration histograms. Compose parsing could not be run because the command
  runner cannot start PowerShell; the service is not live-verified.
- Added a worker successful-poll timestamp metric, Grafana worker-age panel, and
  Prometheus rule for stale polling. Release build and all 142 backend tests
  pass; runtime alert evaluation remains unverified.
- Added low-cardinality outcome and latency metrics for each authorized RAG
  search attempt and included rate/p95 panels in Grafana. Release build and
  backend tests pass; metric ingestion is not live-verified.
- Added approval-decision wait-time and bounded agent-recovery-attempt metrics
  with Grafana panels. The latest Release build completed without warnings and
  all 144 backend tests pass; Prometheus ingestion and alert evaluation remain
  unverified.
- The worker now retries known transient PostgreSQL, Redis, HTTP, I/O, and
  timeout failures with capped exponential backoff; non-transient failures
  remain visible and terminate the hosted worker. Added a bounded failure metric
  and Compose restart policy. Release build and all 144 backend tests pass;
  live worker recovery remains unverified.
- Integration health-check outcomes are now emitted with bounded provider and
  status labels for the operations dashboard. Credential, account, and workspace
  data are not included; live metric ingestion remains unverified.
- Added an agent "Cancel" control that aborts the active request; the backend
  records the execution as cancelled, releases the conversation, and audits the
  outcome. A focused backend regression test covers the cancellation path.
- Added a strict clarification-only planner operation. It can ask one bounded
  question and cannot be combined with executable MCP or knowledge steps;
  focused parser tests cover valid and mixed plans.
- Latest source validation after these changes: Release solution build passed
  (6/6 projects); backend tests passed (144/144); frontend standalone validation
  passed production build, lint, 4 Vitest tests, and dev-server probe (4/4
  assertions). Docker, OpenTofu, Azure, OAuth/provider, and live database
  acceptance were not run.
- Added a fail-closed, model-assisted evidence check after answer citation
  validation. Unsupported claims now return a neutral fallback and are recorded
  as `unsupported_claims`; user-visible grounding and citation metadata are only
  returned after a positive exact verdict. Tests cover unsupported claims with
  valid citation IDs, verifier output strictness, and citation cleanup.
- Fixed refresh rotation to return the new raw token while persisting only its
  hash. EF Core now performs the revoke-and-replace operation atomically with a
  conditional update, and token lifetimes follow `JwtOptions`. A regression test
  verifies a rotated token can be used once and the previous token is rejected.
- Registration requires email verification; verification and password-reset
  delivery are now implemented as described above.
- Added an opt-in Azure Blob `IObjectStorage` implementation using managed
  identity; MinIO remains the local default. Added optional Azure Monitor
  metrics/trace export and CIDR-restricted forwarded-header processing for
  TLS-terminated ingress.
- Added an Azure OpenTofu baseline for Container Apps, private PostgreSQL with
  pgvector, Redis, Blob Storage, Key Vault, ACR, monitoring, managed identities,
  a private CPU embeddings service, and a migration job. RAG/agent chat now
  requires an explicitly configured Ollama-compatible endpoint. Added a manual
  GitHub OIDC deployment workflow that calls the full CI reusable workflow
  before deployment, plus OpenTofu CI validation and container image scanning.
  No cloud deployment or OpenTofu validation has run.
- The Azure Blob implementation uses `Azure.Identity` managed identity and
  `BlobContainerClient(Uri, TokenCredential)`; OTLP exporter 1.15.3 addresses
  three moderate advisories. The current Release solution build succeeded with
  the configured package graph; live Azure identity and storage access remain
  unverified.
- Implemented Phase 10's first business-audit slice: append-only audit events,
  database update/delete trigger, workspace-admin/auditor filtering and
  pagination, bounded CSV export, and a workspace audit-history UI.
- Approval policy/request/decision/execution and MCP tool invocation paths now
  record audit metadata, correlation IDs, outcomes, and recursively redacted
  arguments. MCP cancellation is recorded as an unknown outcome. Audit records
  intentionally exclude raw tool results and credentials. Completed, failed,
  cancelled, timed-out, recoverable, and resumed agent execution outcomes now
  emit reference-only lifecycle events without task, plan, or result content.
- Added migration `20261115060000_Phase10AuditEvents` and backend tests for role
  enforcement, tenant filtering, CSV safety, schema discovery, redaction, and
  approval audit writes. MCP integration-test hosts use an isolated audit store.
- Fixed a malformed authorization template literal in the agent API client that
  prevented the frontend TypeScript project from compiling.
- Before the current validation, `ToolMesh.sln`, API, Infrastructure, Workers,
  and `ToolMesh.Tests.csproj` builds passed and the backend test assembly passed
  123/123 tests. The latest source validation is documented above.
- Added OpenTelemetry HTTP/runtime metrics and tracing for API/worker, optional
  OTLP export, query-string redaction on spans, and a local Compose Collector /
  Prometheus path. MCP invocation metrics use bounded execution-kind labels.
  Authenticated per-user SignalR agent-execution and checkpoint status events
  retain frontend polling fallback; membership lookup and delivery failures are
  logged without disrupting agent execution, and nginx query-token access logs
  are  off. User-triggered MCP audit events include the authenticated user actor;
  external MCP-client calls remain attributed to the client. Frontend,
  Collector, scrape target, and dashboard have not been live-verified.
- Phase 10 now has source-level SignalR notifications for approval lifecycle
  changes and document-processing status. The API publisher rechecks current
  membership, limits approval events to requesters/current administrators, and
  limits document events to the uploader; both panels invalidate cached data and
  retain polling fallbacks. The latest Release solution build and all 136 backend
  tests pass; live SignalR delivery remains unverified. Frontend build remains
  unverified in this session.
- Integration-sync notifications, full audit coverage/retention, production
  dashboards/alerts, Azure/OpenTofu deployment, live migration/provider
  acceptance, and release verification remain incomplete. Local telemetry is an
  initial slice, not production monitoring.

## Completed

- Phase 0 repository review: repository contained only the root README and
  master specification; no existing application implementation was replaced.
- Phase 1 scaffolding: .NET 10 solution with Domain, Application,
  Infrastructure, API, Workers, and Tests projects.
- React + TypeScript + Vite frontend created.
- PostgreSQL/pgvector, Redis, MinIO, optional Ollama, and Docker Compose
  configuration added.
- EF Core PostgreSQL context and an initial migration to enable pgvector added.
- PostgreSQL EF Core provider, Redis client, Serilog, OpenAPI, and API test
  dependencies configured.
- Versioned liveness/readiness API; readiness checks PostgreSQL and Redis.
- Frontend dashboard reads real readiness data from the API.
- API/frontend Dockerfiles, local development task definitions, and CI
  workflow added.
- Architecture overview, ADR, implementation plan, API catalog, and this
  progress record added.

## Current status

- Phase 1 implementation is complete from the repository and engineering
  baseline perspective: solution structure, backend/infrastructure, React
  frontend, Docker config, health endpoints, EF migrations, and CI are in place.
- Docker Desktop's Linux engine is reported running by the user, but Compose
  and live-service health have not been independently checked because the
  command runner cannot resolve the installed PowerShell executable.
- Phase 2 is materially implemented and validated in the codebase: core
  identity and workspace entities, JWT/auth services, authentication/workspace
  APIs, and authorization wiring are in place and compile cleanly.
- The Phase 2 web experience includes login, registration, workspace
  creation, and pending invitation acceptance/rejection flows in the React
  dashboard so the frontend matches the backend contracts.
- Phase 3 and Phase 4 functionality are present in the codebase, including
  provider integrations, MCP gateway discovery/invocation, durable history,
  and TLS/HTTPS preparation. The remaining acceptance risk is the live runtime
  and external provider validation, not missing core code.
- Phase 5 functionality is present for ingestion, MinIO storage, pgvector
  retrieval, hybrid search, ACL filters, citations, and connected-source sync.
  The remaining work is the live PostgreSQL/Ollama/MinIO validation path.
- Phase 6 retrieval, RAG traces, and grounded answer behavior are implemented
  and covered by backend unit tests. The current blocker is not the code path
  itself but the inability to run the live database/model checks from this
  environment.
- Phase 7 agent profiles, conversations, messages, execution history, and
  read-only MCP/knowledge orchestration are implemented. The code follows the
  existing Semantic Kernel and workspace authorization patterns and is the
  current stable baseline for agent execution.
- Phase 8's approved-operation execution path now passes the current solution
  build and backend test suite; live provider verification remains outstanding.
- Phase 9 now has encrypted durable plans, checkpointed safe resume, atomic
  claims, bounded retries/backoff, and a conversation resume endpoint. Backend
  build/tests pass; live migration and worker-interruption acceptance remain.
- Phase 10 has append-only business audit records for approvals and MCP tool
  invocations, a restricted audit API, paging/filtering, CSV export, and a
  frontend history panel. API/worker HTTP and runtime telemetry supports OTLP;
  local Compose routes it through an OpenTelemetry Collector to Prometheus with
  URL query attributes removed from spans. Authenticated SignalR events report
  agent execution and checkpoint updates to the owning user. MCP audit events
  retain user attribution when available. Broader audit coverage, retention,
  other real-time events, production dashboards/alerts, and live telemetry checks
  remain incomplete.
- Phase 11 has production Dockerfiles, CI container-build/Compose-config
  validation, and an Azure/OpenTofu deployment baseline with managed identity,
  private services, Key Vault references, and a migration-before-rollout
  workflow. Infrastructure syntax/provider validation, resource provisioning,
  secrets integration, and rollback remain unverified.
- Phase 12 CI now runs backend/frontend tests, OpenTofu validation, image
  scanning, and container validation. The workflow has not run, and frontend,
  local Docker, Azure staging, and complete end-to-end/live release acceptance
  have not been performed in this session.
- The remaining local verification blocker is the command runner's missing
  PowerShell executable; backend build and tests ran through Visual Studio.

## Phase 2 implementation status

- Domain entities for users, refresh tokens, workspaces, memberships, and
  invitations were added.
- JWT token generation and refresh token hashing were added in the application
  and infrastructure layers.
- Application services for registration, login, refresh, workspace creation,
  membership management, and invitation handling were added.
- API endpoints for `/api/v1/auth`, `/api/v1/workspaces`, and
  `/api/v1/invitations` are in the codebase.
- JWT authentication and FluentValidation registration were added to the API host.
- Frontend auth and workspace state were added to the dashboard with login,
  registration, and workspace creation flows using the backend API contracts.
- The PostgreSQL migration for the Phase 2 schema was authored in the
  infrastructure migration folder to persist the user/workspace tables.

## Remaining before full product acceptance

- Run the Compose stack and live health checks for PostgreSQL/pgvector, Redis,
  MinIO, embeddings, Ollama, migrations, API, worker, and frontend. Docker
  Desktop is reported running; command access is the blocker.
- Complete Phase 4 HTTPS Compose/certificate and live remote-server
  acceptance. The HTTPS profile is implemented but still requires Compose
  command access, certificates, and a live remote MCP server.
- Complete Phase 5 provider sync acceptance against live Notion, GitHub,
  Gmail, Slack, Google Drive, PostgreSQL, Redis, MinIO, and embedding services.
- Complete Phase 6 live acceptance and verify the new Phase 7 migration/model
  execution against PostgreSQL and Ollama. Continue Phase 8–12 requirements;
  no phase is claimed complete here.
- Perform live OAuth acceptance after provider credentials and the stable
  credential-encryption key are configured.
- Immediate next tasks: restore dependencies and resolve the Azure Monitor
  build blocker, run frontend checks, validate OpenTofu, verify audit/recovery
  migrations against live PostgreSQL, extend audit coverage and operational
  telemetry, then deploy/accept Azure staging and complete end-to-end release
  checks. Docker and OAuth/provider acceptance require their live services and
  external credentials.

## Files created or modified

- Root: `.gitignore`, `.dockerignore`, `.env.example`, `docker-compose.yml`,
  `docker-compose.https.yml`, `ToolMesh.sln`, `.config/dotnet-tools.json`,
  `.vscode/tasks.json`, `README.md`.
- Backend: `backend/ToolMesh.*` projects; audit domain, service, repository,
  controller and Phase 10 migration; approval/MCP audit emission; infrastructure
  DI/DbContext; API health, MCP discovery/invocation history and schema
  validation, connected knowledge-source API and provider connectors, lease
  lifecycle, knowledge endpoints, retrieval configuration, TEI reranking
  adapter, production secret validation, and tests, including the offline
  judged retrieval dataset at
  `backend/ToolMesh.Tests/TestData/rag-retrieval-evaluation.json`.
- Frontend: `frontend` Vite project, typed health API, dashboard,
  MCP discovery history, knowledge-source management UI, reference-only
  retrieval trace history, agent recovery UI, and role-gated audit history and
  CSV export. The package is at `frontend/`; no files exist under the older
  `frontend/toolmesh-web` path.
- Infrastructure: API, worker, migration, and frontend Dockerfiles; HTTP and
  HTTPS Nginx configs; CI workflow.
- Documentation: architecture, ADR, plan, API catalog, development progress,
  verification report, issue-resolution plan, OAuth and HTTPS setup guidance,
  and required manual actions.

## Build and test results

- .NET SDK: `10.0.300-preview.0.26177.108` (preview; installed runtime
  includes ASP.NET Core 10.0.5).
- Node.js: `v24.8.0` confirmed from the process holding the native module.
  npm's last recorded version is `11.6.0`; the latest setup result did not
  print a version.
- Docker CLI: `28.4.0`; Docker Compose: `v2.39.4-desktop.1`.
- Earlier Release solution build after the connected-provider synchronization
  changes passed (6/6 projects), with a `CS8602` warning in
  `DocumentTextExtractor.cs:56`; a later Release build passed without warnings.
  The installed .NET SDK is preview `10.0.300-preview.0.26177.108` and emits
  `NETSDK1057`.
- Previous backend test-project run: 78 passed, 0 failed, 0 skipped. Earlier
  pgvector migration configuration and MCP risk-label expectation failures
  were fixed and verified.
- Latest Debug backend test run after adding the TEI reranker: 84 passed,
  0 failed, 0 skipped. The Debug test project rebuilt successfully before
  running the tests.
- Latest Debug backend test run after production-secret validation changes:
  90 passed, 0 failed, 0 skipped after an explicit Debug build. This includes
  the offline RRF evaluation and production-secret guard tests.
- Latest Release solution build after the reranker and its test analyzer fix:
  all 6 projects succeeded with no reported warnings or errors.
- Latest Release solution build after adding the offline retrieval evaluation:
  all 6 projects succeeded with no reported warnings or errors.
- Latest Release solution build after production-secret validation changes:
  all 6 projects succeeded with no reported warnings or errors.
- Latest Debug build after adding retrieval trace history: 5/5 projects
  succeeded. Latest backend test run: 93 passed, 0 failed, 0 skipped. Latest
  Release solution build: 6/6 projects succeeded.
- After adding initial retrieval timeout tracing: Debug test-project build
  passed (5/5), backend tests passed (96/96), and Release solution build passed
  (6/6).
- After configurable embedding dimensions: Release solution build passed
  (6/6), Debug test-project build passed (5/5), and backend tests passed
  (97/97). The migration discovery/script test passed; the migration has not
  been applied to a live PostgreSQL instance.
- After adding production embedding-adapter dimension tests: Release solution
  build passed (6/6), Debug test-project build passed (5/5), and backend tests
  passed (99/99). The new adapter cases validate configured dimensions and
  mismatched-response errors. The migration remains unapplied to live
  PostgreSQL.
- After starting Phase 7 agent profile management: Release solution build
  passed (6/6), Debug test-project build passed (5/5), and backend tests passed
  (102/102). Profile authorization/validation and profile migration discovery
  passed. The new migration has not been applied to live PostgreSQL.
- After implementing agent conversations, Semantic Kernel planning, read-only
  MCP execution, and the workspace agent UI: Release solution build passed
  (6/6), Debug test-project build passed (5/5), and backend tests passed
  (109/109). Frontend standalone validation passed setup, production build,
  lint, all 3 Vitest tests, and the dev-server HTTP probe. The generated plan
  parser and conversation service are covered offline; live PostgreSQL and
  Ollama acceptance remain pending.
- After changing workspace-scoped frontend panel resets: TypeScript package
  compilation passed; subsequent full standalone validation passed (details
  below).
- Managed dependency installation succeeded. The standalone validation then
  passed `npm ci` (143.2 seconds), TypeScript + Vite production build, lint,
  the two then-existing Vitest cases, and the Vite HTTP 200 probe. Lint exited
  successfully with two `react(set-state-in-effect)` warnings in the existing
  knowledge-workspace reset and MCP gateway effects.
  `frontend/package-lock.json` matches the frontend manifest and passed `npm
  ci`; the root `package-lock.json` is empty and has no root `package.json`,
  so it is unrelated and was left untouched.
- A new knowledge-trace API service test was added after that pass. An
  intermediate standalone attempt failed in `npm ci` with EPERM unlinking
  `frontend/node_modules/@rolldown/binding-win32-x64-msvc/rolldown-binding.win32-x64-msvc.node`.
  Process Explorer found one holder: node.exe PID 19696 running
  `vite --host 127.0.0.1` with current directory `frontend`, started at
  23:27:37 on 2026-11-14 by the validation run. No process was terminated.
  At that time the new test had not executed. The user later checked PID 19696
  and reported it was not found; no process was stopped. The latest standalone
  retry passed: `npm ci` in 161.4s, production build, lint (0 warnings), all
  3 Vitest tests, and the HTTP 200 dev-server probe. Latest result:
  `frontend/.tsupgrader/runtime-validation/standalone-result.json`.
- PowerShell exists at `C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe`
  per the user, but the command runner still cannot resolve `pwsh.exe` or
  `powershell.exe` by name. Docker CLI configuration identifies `docker` and
  `docker compose`; Docker status/Compose commands remain unverified. No
  containers or volumes were modified.
- `docker compose config --quiet` passed for the base stack before retrieval
  environment mappings were added. The updated stack, HTTPS overlay syntax,
  and live TLS proxy chain remain unverified. Docker Desktop is reported
  running, but both the main runner and terminal-executor could not launch
  PowerShell by name, and no supported alternate CLI route was available.
- `dotnet ef migrations script --idempotent`: passed; SQL includes
  `CREATE EXTENSION IF NOT EXISTS vector`.
- `docker compose up -d postgres redis`: blocked; Docker Desktop Linux engine
  returned HTTP 500 while resolving `redis:7.4-alpine` in an earlier attempt.
  The user now reports the engine is running; Compose has not been rerun and
  the migration has not been applied to a live database.

## Known issues and external configuration

- The installed .NET SDK is a preview build; a stable .NET 10 SDK is preferred
  for production CI and reproducible local development.
- GitHub/Gmail/Slack/Notion/Google Drive credentials, Azure subscription,
  model credentials, and OAuth redirect settings are not needed for Phase 1
  and remain unconfigured.
- The worker host polls the durable document-ingestion and Notion-source
  queues; external service connectivity and production retry behavior remain
  unverified.
- MinIO and Ollama images can require significant downloads.
- Live PostgreSQL/Redis/MinIO acceptance, a stable encryption key, and
  configured OAuth apps/redirect URIs are still required. Frontend install,
  build, lint, tests, and runtime probe now pass in the latest standalone run.
- Connected-source synchronization code is present for Notion pages, public
  GitHub repositories, Gmail messages, Google Drive files, and Slack public
  channels. Provider API access, connected accounts, expanded Slack/Drive
  OAuth grants, Docker, trusted TLS certificates, and live storage/database
  services are still required for acceptance.

## Repository restructure (2026-11-13)

- Relocated all six .NET projects under `backend/` and grouped existing domain entities, application interfaces/features, infrastructure implementations, and API controllers by module without changing namespaces or business logic.
- Flattened the nested frontend app into `frontend/`; organized existing frontend files under app, pages, feature services/auth state, shared types, and styles. Existing assets and generated/dependency directories were moved with their parent projects where possible.
- Updated solution project paths, Docker build references, CI, VS Code tasks, README commands, and this document.
- The legacy `frontend/toolmesh-web` wrapper remains as an empty directory because Windows reported that it was held open during removal; no project files remain under it.
- Corrected the local MCP-service parameter name from `arguments` to `toolArguments` to satisfy the TypeScript compiler while preserving the serialized API property name.
- Updated the Vite HTML entry point to the relocated `frontend/src/app/main.tsx`.
- Validation after restructuring: `dotnet build ToolMesh.sln --configuration Release` passed (6/6 projects); `dotnet test ToolMesh.sln --configuration Release` passed (3/3 tests); the TypeScript package compiler passed.
- At the time of this restructure, the Vite production bundle could not be
  rerun because the command runner could not launch PowerShell. A later
  standalone validation on 2026-11-14 passed the production build and dev
  server probe; see the latest results above.

## Backend layout flattening (2026-11-14)

- Moved the six existing .NET projects from the nested source directory directly into `backend/`; project boundaries, file contents, namespaces, and application behavior are unchanged.
- Updated `ToolMesh.sln`, the README run command, and API/worker/migration Dockerfiles to use the new project paths. CI and VS Code tasks use the root solution and required no path changes.
- `dotnet build ToolMesh.sln --configuration Release`: passed, 0 warnings, 0 errors. The installed .NET SDK is preview `10.0.300-preview.0.26177.108` and emitted the NETSDK1057 preview notice.
- `dotnet test ToolMesh.sln --configuration Release --no-build`: passed, 3 tests (0 failed, 0 skipped).
- A repository-wide search found no remaining references to the old nested backend source path.

## Phase 3 real-provider integration (2026-11-14)

- Implemented the first real-provider vertical slice for GitHub: authenticated
  OAuth initiation, one-time Redis-backed state bound to the initiating
  user/workspace, authorization checks on callback, encrypted credential
  storage, and a GitHub `/user` health check.
- Added AES-GCM credential protection and require a stable 32-byte
  base64-encoded `IntegrationCredentials__EncryptionKey` for credential
  operations. Added the GitHub OAuth configuration to `.env.example` and
  Compose.
- Replaced the arbitrary-token integration route and demo-token UI action with
  the GitHub OAuth flow. Extracted dashboard feature panels and shared the
  frontend API client.
- Split the dashboard page into feature components for health, identity,
  workspaces, integrations, and the MCP gateway; `App.tsx` now composes those
  features and coordinates their existing data/actions.
- Documented GitHub setup and routes in the README and API catalog.
- Fixed the test host's stale content-root assumption after the previous
  `backend/src` move and adjusted the AES-GCM tamper test to accept the
  framework's `AuthenticationTagMismatchException` subtype.
- GitHub OAuth has not been tested end-to-end: a GitHub OAuth App and a stable
  encryption key must be configured, and the local Docker engine remains
  unavailable. Live OAuth acceptance and providers beyond GitHub remain
  pending, so Phase 3 is in progress, not complete.

## Phase 3 OAuth hardening and token lifecycle (2026-11-14)

- Added PKCE (`S256`) to GitHub authorization, storing the verifier with the
  single-use Redis state and submitting it during code exchange.
- Requested GitHub's `offline_access` scope and added expiry timestamps for
  access and refresh tokens. Health refresh rotates a near-expiry token pair
  within a five-minute safety window; an expired or rejected refresh marks the
  connection for reauthorization. Non-expiring provider tokens remain valid
  without refresh credentials.
- Added the GitHub OAuth token client and provider-neutral token-refresher
  abstraction. Integration API responses now expose only token expiry times,
  never credentials, and the integrations panel shows access-token expiry.
  A Redis per-connection lock serializes refresh-token rotation so parallel
  health requests cannot consume the same one-use refresh token.
- Added the Phase 3 token-lifecycle migration and synchronized model snapshot
  entries for integration and MCP tables. Added migration metadata to the
  existing Phase 4 migration so EF discovers it; a test generates the
  migration script and checks both schema changes.
- Added tests for PKCE parameters, refresh-token rotation and rejection,
  application-level refresh handling, and migration discovery.
- Added application-service regression tests for the refresh-lock handoff
  (re-read credentials refreshed by a competing request) and non-expiring
  credentials (no refresh or lock acquisition).
- Validation: Debug and Release solution builds passed (6/6 projects each);
  backend tests passed (12/12); migration script generation passed through the
  test suite; TypeScript package compilation passed. Full Vite production
  build, frontend lint, and live OAuth remain unverified. The command runner
  cannot launch PowerShell, and GitHub OAuth credentials/encryption key plus
  working PostgreSQL/Redis services are not configured.
- The newly added refresh-lock and non-expiring-token regression tests remain
  unverified: the focused test command could not start because PowerShell is
  unavailable, and VS Code test discovery found no matching items for the test
  file. Compilation and execution of these new tests are still pending.
- The provider implementation is now present; build/test validation and live
  GitHub/provider acceptance remain outstanding.

## Phase 4 MCP workspace-summary authorization slice (2026-11-14)

- Inspected the Phase 4 acceptance criterion and the existing MCP integration.
  The API already uses ModelContextProtocol.AspNetCore 2.4.0, stateless
  Streamable HTTP, authenticated MCP routing, and assembly-discovered tools;
  however, its `workspace.summary` tool returned a canned response without
  checking workspace access.
- Replaced that canned tool with a read-only summary that requires an
  authenticated `sub` user claim and verifies the user is the workspace owner
  or a member before returning workspace metadata. The MCP endpoint remains
  protected by the existing JWT authorization, and no existing REST routes or
  client-registration behavior were changed.
- Added focused tests for authorized member access, denied non-member access,
  and missing/invalid identity. Tests cover the tool handler directly; an
  external client protocol round-trip and client-secret/token lifecycle are
  still outstanding.
- Validation is blocked: the host cannot launch `pwsh.exe` or `powershell.exe`,
  including through the build-validator. The API build and targeted test command
  were not executed; no passing build/test result or warning status is claimed.
  Whole-solution build: not run. Live PostgreSQL/Redis acceptance remains
  blocked by the previously documented Docker Desktop issue.
- Review follow-up: added support for the JWT bearer handler's mapped
  `ClaimTypes.NameIdentifier` claim as well as a literal `sub`, and changed the
  positive membership test to exercise the mapped claim shape. The targeted
  build/test rerun remains blocked by the unavailable PowerShell command runner.
- Integrity review outcome: PASS; blocking finding MCP-001 was resolved.
  Review record: `docs/review.md`.
- Validation after the Phase 4 slice: `dotnet build ToolMesh.sln
  --configuration Release` passed (6/6 projects). The Debug test project
  build passed (5/5 projects), and `dotnet test` passed all 25 tests (0
  failed/skipped), including MCP workspace membership and identity cases.
- This slice does not yet satisfy Phase 4 acceptance: MCP is still protected
  by user JWT authorization, not a separately authenticated MCP client, and
  external-protocol discovery/invocation has not been demonstrated.

## Phase 4 registered-client MCP endpoint slice (2026-11-14)

- Confirmed `ModelContextProtocol.AspNetCore` is version 2.4.0 in the API
  project and consulted the official C# SDK v2 documentation and v2.4.0
  source/tests before implementation. The supported HTTP client pattern uses
  `HttpClientTransport` with `McpClient.CreateAsync`, `ListToolsAsync`, and
  `CallToolAsync`; the server continues to use its existing SDK `MapMcp`
  endpoint and stateless Streamable HTTP transport.
- Added an explicit `McpClient` authentication scheme using HTTP Basic
  client-id/secret credentials. It resolves the registered client, requires
  active and non-revoked status, checks the stored BCrypt hash and credential
  expiry, and builds an authenticated client principal with its registered
  workspace and exact allowed scope claims. Authentication failures do not
  include or log credential material.
- Bound MCP endpoint authorization to that scheme only. The client must have
  both `workspace:read` and `tool:invoke`; a normal user JWT does not satisfy
  the MCP endpoint policy. Existing REST API JWT configuration and user-facing
  route authorization were not changed. The `/mcp` route rejects non-HTTPS
  requests before authenticating credentials. Require end-to-end HTTPS through
  to the API for MCP; forwarded HTTPS from a TLS-terminating ingress is not
  currently configured or trusted.
- Updated the workspace summary tool to enforce the registered client's
  workspace association and scopes before returning workspace metadata. Its
  existing owner/member authorization path remains for normal user principals.
- Added endpoint-level tests for an SDK Streamable HTTP `tools/list` and
  `tools/call` round-trip, plus expired credential, revoked client, wrong
  secret, insufficient scopes, cross-workspace access, and ordinary-user-JWT
  rejection cases.
- Made the MCP route explicit at `/mcp`; SDK `MapMcp()` without a route maps
  the root path. The first integration run exposed this routing mismatch, and
  the explicit route now matches the tested client endpoint.
- This is one vertical slice, not completion of Phase 4. At the time of this
  update, client lifecycle management, broader registry/server management,
  invocation history, testing-console coverage, and deployment connection
  guidance remained outstanding. Compose currently exposes only HTTP for the
  API, so its `/mcp` route correctly rejects traffic until an end-to-end HTTPS
  listener is configured. The subsequent initial Phase 5 document slice is
  recorded below; Phase 4 remains an outstanding prerequisite before expanding
  Phase 5 further.
- Validation: `dotnet build ToolMesh.sln --configuration Release` passed
  (6/6 projects, no reported warnings/errors). The backend test project passed
  32/32 tests (0 failed, 0 skipped) after its Debug build, including the new
  MCP SDK protocol round-trip and all client-auth rejection cases. These
  authentication tests use ASP.NET Core `WebApplicationFactory`/TestServer
  with in-memory repositories; no live PostgreSQL or Redis acceptance is
  claimed.
- Integrity review outcome: PASS; MCP-001, MCP-002, and MCP-003 are resolved.
  Review record: `docs/review.md`. The review confirmed no application-log
  exposure of client credentials; Compose's HTTP-only API remains a fail-closed
  deployment gap until HTTPS is configured.

## Phase 4 MCP client credential lifecycle (2026-11-14)

- Added workspace-administrator-only credential rotation and client revocation
  endpoints. Rotation invalidates every prior credential and returns a new
  cryptographically generated secret once; revocation marks the client and
  all of its credentials unusable. Authentication now rejects individually
  revoked credentials as well as revoked clients.
- Added the credential revocation timestamp migration and updated the EF
  model snapshot. Corrected the MCP management controller to read either the
  literal `sub` or JWT-mapped name-identifier claim, so authenticated user
  operations work with the configured bearer handler.
- Tightened tool invocation authorization: a client must have the
  `tool:invoke` scope and every scope required by the tool. Documented the
  management routes and secret-handling behavior in the API catalog.
- Added an endpoint-level test that rotates credentials, proves the old secret
  is rejected and the new secret can discover tools, then revokes the client
  and proves the replacement secret is rejected. Migration script assertions
  include the new revocation column.
- Validation: Release solution build passed (6/6 projects); after refreshing
  the Debug test build, all 41 backend tests passed (0 failed/skipped),
  including a non-administrator denial case.
- Phase 4 remains in progress: MCP server connection lifecycle and dynamic
  tool discovery, invocation history, testing-console coverage, and end-to-end
  HTTPS deployment remain open. No live database or Compose acceptance is
  claimed.

## Phase 3 provider implementation (2026-11-14)

- Added provider-neutral OAuth and catalog support for Gmail, Google Drive,
  Slack, and Notion alongside the existing GitHub flow. OAuth state is
  single-use and workspace-bound; provider credentials are encrypted before
  persistence.
- Added provider-specific OAuth exchanges, account health checks, refresh
  handling, and disconnect revocation where supported. Google and Notion
  revocation remains a provider-account-settings action; Google grants can be
  shared between Gmail and Drive.
- Updated the integrations panel, environment template, Compose settings,
  README, and API docs to expose configured providers and setup requirements.
- Added provider client/connector tests and a frontend integration-panel test.
  Added controller regression tests for HTTPS/loopback-only callback
  redirects. Pinned Vitest to the resolved 5.1.0 release instead of a moving
  `latest` selector.
- Corrected frontend callback URI validation to allow only HTTPS or HTTP on a
  loopback host.
- Latest backend verification: `dotnet build ToolMesh.sln
  --configuration Release` passed (6/6 projects); after refreshing the Debug
  test-project build, `dotnet test backend/ToolMesh.Tests/ToolMesh.Tests.csproj`
  passed 25/25 tests (including provider OAuth/connector tests, token-refresh
  edge cases, callback redirect tests, migration discovery, and the Phase 4
  workspace-summary tests). An initial run exposed an incorrect scope
  assertion in the Google provider test; the test was corrected to expect the
  complete granted scope string and then passed.
- Frontend validation remains blocked: the standalone plan stopped during `npm ci`
  because Windows denied unlinking a locked Rolldown native binding
  (`EPERM`). The frontend production build, lint, test, and dev-server probe
  did not run. The available standalone validation result is
  `frontend/.tsupgrader/runtime-validation/standalone-result.json`.
- Live OAuth and PostgreSQL/Redis acceptance remain pending external OAuth
  credentials, the stable credential-encryption key, and a working local
  database/cache runtime. Phase 3 is implemented but not yet verified
  fully accepted end-to-end.

## Phase 5 initial knowledge-ingestion slice (2026-11-14)

- Added workspace-authorized upload, listing, and text search for UTF-8 `.txt`
  and `.md` files. Uploads are limited to 10 MiB, filename and MIME type are
  validated, empty/invalid UTF-8 content is rejected, and upload access is
  denied to read-only workspace roles.
- Added private MinIO object storage, document metadata, durable ingestion
  jobs, worker polling with leases/retries, normalized overlapping text
  chunks, and search constrained to the requesting workspace and indexed
  documents. Document responses do not expose object keys.
- Added the EF migration and model snapshot for documents, chunks, and
  ingestion jobs; registered the storage and knowledge services; configured
  the worker's MinIO endpoint/credentials in Compose; and documented the
  initial knowledge API.
- Validation: Release solution build passed (6/6 projects); Debug test-project
  build passed (5/5 projects); backend tests passed 39/39, including upload
  validation, workspace access, chunking, and migration discovery.
- Not yet verified: live PostgreSQL migration application, Redis/MinIO
  connectivity, Docker Compose parsing/startup, or frontend validation. The
  standalone TypeScript plan failed during dependency setup because Windows
  denied unlinking the locked Rolldown native binding (`EPERM`); no frontend
  build, tests, or runtime assertions ran. Result:
  `frontend/.tsupgrader/runtime-validation/standalone-result.json`.
- This is only the first Phase 5 slice. PDF/DOCX extraction, configurable
  embeddings and pgvector retrieval, frontend knowledge UI, and end-to-end
  storage/search acceptance remain open. Complete the remaining Phase 4 server
  lifecycle and HTTPS deployment gate before expanding this phase.

## Phase 4/5 continuation (2026-11-14)

- Removed the MCP panel's hard-coded demo secret and canned registration
  values. The client secret is now entered or shown once after registration or
  rotation, and the UI exposes explicit registration, rotation, revocation,
  tool filtering, JSON schema display, basic input validation, and a user-
  initiated invocation flow. The REST invocation handler now returns actual
  workspace metadata for the supported `workspace.summary` handler; unknown
  tool handlers are rejected. Unconnected server records report `Offline`.
- Added PDF and DOCX text extraction alongside UTF-8 TXT/Markdown. Upload
  validation now checks PDF/ZIP signatures and bounds DOCX archive expansion;
  PDF processing is capped at 1,000 pages. Added 384-dimensional
  Sentence-Transformers embeddings via the local inference endpoint,
  pgvector/HNSW storage, tenant/category/document-ACL-filtered semantic search,
  and reciprocal-rank hybrid result ordering.
- Added document categories, serial workspace/name version numbers, current
  version promotion after successful indexing, uploader/admin private-document
  ACLs, re-index and delete operations, related EF migrations, and the
  knowledge upload/list/search management panel.
- Added focused tests for extraction, format checks, and hybrid ranking. These
  tests have not run. The build-validator could not launch PowerShell; the
  VS Code task runner returned “No invocation context”; no backend build or
  test result is claimed for this continuation.
- Frontend production build/lint/tests and the required runtime-validation
  plan remain blocked: the standalone plan was run, but its `npm ci` setup
  failed with Windows `EPERM` while unlinking the locked Rolldown native
  binding, so no frontend assertions ran. Result:
  `frontend/.tsupgrader/runtime-validation/standalone-result.json`.
  Docker Compose parsing and all live PostgreSQL,
  Redis, MinIO, and embedding-service checks are also pending. Connected
  application source synchronization, HTTPS deployment, full JSON Schema
  validation, and discovery-run history browsing remain incomplete.

## Phase 4/5 implementation and validation update (2026-11-14)

- Added remote HTTP MCP server discovery through the official SDK for
  Streamable HTTP and SSE transports. Discovery reconciles versioned tools,
  stores discovery-run records, and leaves new tools disabled with a
  conservative write-risk classification. Admin policy changes may enable
  only read-only tools. A hosted lifecycle check periodically rediscovers
  enabled servers; remote requests disable redirects, cookies, and proxy use
  and reject restricted destination addresses.
- Added authenticated SDK `tools/list` and `tools/call` handlers. They resolve
  the registered client/workspace identity, expose only enabled read-only
  tools with required scopes, validate invocation arguments, and share the
  durable invocation recorder with REST calls. Invocation result/error
  summaries are bounded and arguments/credentials are not persisted.
- Replaced the partial MCP input-schema checks with Draft 2020-12 evaluation.
  Local fragment references are supported; remote `$ref` resolution is rejected
  so untrusted server schemas cannot trigger network fetches.
- Added paginated administrator-only discovery-run history to the API and MCP
  panel, alongside the existing durable invocation history.
- Added a production-mode HTTPS Compose overlay: Nginx serves the frontend on
  TLS, verifies its HTTPS connection to Kestrel, removes the API host port,
  proxies `/api` and `/mcp`, and derives HTTPS
  OAuth callbacks from `PUBLIC_HTTPS_BASE_URL`. The overlay requires supplied
  certificates and stable JWT/credential-encryption secrets.
- Added durable Notion page registration, scheduled synchronization, provider
  metadata, and source-specific private access. Revoked or disconnected
  sources are deactivated and excluded from document listing/search. Other
  provider source adapters remain future work.
- Fixed compiler errors encountered during validation in knowledge upload
  validation, MCP SDK metadata/handler signatures, and document extraction
  tests. Added coverage asserting both successful and rejected MCP calls are
  persisted in invocation history.
- Verification: Release solution build passed (6/6 projects, 2 warnings);
  backend tests passed (41/41); TypeScript package compilation passed. The
  standalone runtime plan still fails during `npm ci` with Windows `EPERM`
  unlinking the in-use Rolldown binding, so Vite production build, frontend
  tests, lint, and browser/runtime assertions remain unverified. The HTTPS
  Compose overlay and Notion synchronization have not been accepted against
  live services.
- Still incomplete: TLS certificate and proxy runtime verification; live
  PostgreSQL, Redis, MinIO, and embedding-service acceptance; live Notion/OAuth
  acceptance; source synchronization for providers other than Notion; and
  remote MCP end-to-end acceptance. Phase 4 and Phase 5 remain in progress,
  not complete.

## Phase 4/5 connected-provider synchronization continuation (2026-11-14)

- Added generic connected-source registration for GitHub, Gmail, Google Drive,
  Slack, and Notion, with workspace and integration-owner checks. Added source
  connectors for public GitHub repository metadata/README, Gmail messages,
  supported Drive file types, and member-accessible public Slack channels.
- Added connector registrations and required read-only provider scopes.
  Existing Slack and Drive connections must be reauthorized to grant their
  newly requested channel-history and Drive read permissions.
- Hardened synchronization lease ownership: workers check that their lease is
  still active before storage, and repository completion is conditional on the
  same unexpired lease. Manual re-sync, deactivation, and disconnection
  invalidate older lease IDs. Added connector and lease-invalidation tests.
- Fixed the migration test configuration to register pgvector and corrected
  the MCP workspace-summary risk label to the existing lowercase API contract.
- Initial validation attempts through PowerShell and VS Code test discovery
  were unavailable, but the backend was built and tested through the available
  Python/direct execution route after fixing malformed brace placement in
  `McpGatewayService.cs`: Release build passed (6/6 projects, one `CS8602`
  warning in `DocumentTextExtractor.cs:56`), and the backend test project
  passed 67/67 (0 failed/skipped).
- Replayed the frontend standalone validation plan. Setup failed again during
  `npm ci` with `EPERM` unlinking
  `frontend/node_modules/@rolldown/.binding-win32-x64-msvc-UN9PBtKu/rolldown-binding.win32-x64-msvc.node`;
  production build, lint, tests, and runtime probes therefore did not execute.
  No `node_modules` files were removed and no process was terminated. The
  Computer Use inventory exposed no available windows/apps for safely
  identifying the binding's open-handle owner.
- The TypeScript package compiler passed after the provider UI changes. This
  does not verify Vite bundling, lint, tests, or runtime behavior.
- Still unverified: live MCP HTTPS and remote-server acceptance; PostgreSQL/
  pgvector, Redis, MinIO, and embedding service integration; live provider
  synchronization; and complete frontend production/runtime validation.
  Phase 4 and Phase 5 remain in progress, not complete.

## Windows npm EPERM and backend follow-up (2026-11-14)

- The standalone frontend validation error is specifically `EPERM` on `unlink`
  for `frontend/node_modules/@rolldown/.binding-win32-x64-msvc-UN9PBtKu/rolldown-binding.win32-x64-msvc.node`
  (npm errno `-4048`). No further `npm ci` was attempted because the cause has
  not been shown to be resolved.
- The diagnostic pass did not establish the reason for the EPERM. The binding
  was readable, ACLs showed no restriction, and no process handle owner was
  identified. Do not treat Resource Monitor's empty search result or the
  successful read as proof that no process or file-system filter is blocking
  unlink.
- Read-only inspection found the file exists (23,150,080 bytes) and opening
  and reading 32 bytes succeeded. Its owner is `ASHWIN\ashwi`; `icacls` showed
  inherited Full Control for that account, Administrators, and SYSTEM on the
  file and checked parent directories, with no deny entries.
- At inspection time, five `node.exe` and 24 `Code.exe` processes were listed;
  no `npm.exe` was listed. No file-handle owner was established. `handle.exe`
  and `handle64.exe` were not on PATH; `openfiles /query` reported local
  tracking disabled and remote-file enumeration access denied. Resource
  Monitor had no matching handle result, which does not establish that the
  file is unlocked.
- Defender (`MsMpEng.exe`, `NisSrv.exe`) and SearchIndexer were running, as
  were `WinDefend`, `WdNisSvc`, and `WSearch`. A 48-hour Defender event query
  found no 1116/1117/1123/1124 events; Event 5007 configuration-change entries
  were present, but none linked Defender or indexing to this file. No
  SearchProtocolHost/SearchFilterHost process was listed. A filter/scan
  interaction or transient lock remains possible, but is not demonstrated.
- The initial Release backend build exposed malformed brace placement in
  `McpGatewayService.cs`; the helper was moved outside `EnsureActiveClient`.
  The subsequent Release solution build passed and the backend test project
  passed 67/67 (0 failed/skipped). Editor diagnostics report no errors in the
  corrected file.

## Phase 6 Agentic RAG kickoff (2026-11-14)

- Added citation metadata to hybrid search hits: source kind, provider record
  ID (or document ID), and original source URI where present. The knowledge UI
  now renders these as citation details and a source link. Existing workspace,
  document, and connected-source access filters remain in the database search
  queries.
- Made DOCX body access null-safe to address the previously observed compiler
  warning. The Release solution build reported success across six projects;
  warning details were not included in the command result, so warning
  clearance is not confirmed.
- Updated the API catalog with the citation response fields and currently
  supported connected source providers.
- Editor diagnostics found no errors in the changed backend/frontend files.
  Backend tests could not be run with the available VS Code test runner, and
  the frontend compiler/build could not be run because PowerShell is
  unavailable. No frontend dependency reinstall was attempted.
- Phase 6 remains incomplete: persisted retrieval traces, grounded answer
  generation is now partially implemented by the grounded-answer slice below;
  retrieval planning/reranking, RAG evaluation, and live database/vector
  acceptance remain pending.

## Phase 6 grounded-answer vertical slice (2026-11-14)

- Added authenticated `POST /api/v1/workspaces/{workspaceId}/knowledge/answers`.
  The application validates a bounded question, delegates evidence retrieval to
  the workspace/ACL-enforcing knowledge service, limits context to eight
  passages/8,000 excerpt characters, and returns a no-evidence answer without
  calling a model when retrieval is empty.
- Added an Ollama chat adapter behind an application interface. It treats
  source excerpts as untrusted JSON evidence, limits generated output, returns
  service-unavailable errors rather than success-shaped fallbacks, and removes
  any citation reference that does not map to the retrieved citation set.
  Answers with any uncited sentence or no valid citation are returned as
  ungrounded; the model can also return an explicit insufficient-evidence
  marker. This verifies citation coverage, not semantic entailment.
- Added the answer form and resolved citation rendering to the Knowledge
  panel. Each answer includes a trace ID. Durable traces save result status and
  retrieved citation/document/source/chunk references but intentionally omit
  raw questions, answers, and evidence excerpts. Added the Phase 6 trace schema
  migration and database mappings. Document search remains available
  separately. Updated Compose configuration, `.env.example`, README setup
  guidance, and the API catalog.
- Added tests for no-evidence behavior, citation resolution, uncited sentence
  rejection, question bounds, durable trace references, and model-unavailable
  trace status. Review caught a bracket-normalization
  mismatch that rejected valid `[C1]` citations, then identified that one
  citation could incorrectly mark an otherwise uncited response as grounded.
  The service now normalizes IDs, checks every non-empty sentence for at least
  one resolved citation, strips unknown IDs, and handles explicit
  insufficient-evidence output. Model request timeouts are surfaced as service
  unavailability while caller cancellation is preserved.
- After trace persistence, Release solution build passed (6/6 projects) and
  the backend test project reported 74 passed, 0 failed, 0 skipped. Verification exposed
  and fixed ungrounded responses accidentally echoing retrieved trace citations.
  Migration-discovery and generated-script assertions passed. VS Code's
  focused test discovery did not match the test file; the configured .NET
  full-suite run did execute successfully. Frontend diagnostics found no
  errors in the changed files, but production build/lint/tests remain blocked
  by the Windows npm installation issue.
- Remaining Phase 6 work: measurable RAG evaluation, live-model/adversarial
  validation of evidence sufficiency, and live
  PostgreSQL/pgvector/embedding/Ollama acceptance.

## Phase 6 configurable hybrid ranking (2026-11-14)

- Replaced the hard-coded RRF rank constant and equal-weight fusion with
  validated configuration for candidate multiplier, reciprocal-rank constant,
  keyword weight, and semantic weight. Defaults preserve the existing behavior.
- Added bounded Ollama-assisted query refinement for sparse retrieval. It
  requests at most two short query variants, validates their length and
  uniqueness, applies existing workspace/source/document ACL checks on every
  search, and fuses results with reciprocal-rank fusion. Planner failure is
  surfaced and recorded without persisting raw queries or evidence.
- Added a regression test showing that a configured semantic weight changes
  ordering predictably, plus tests for refinement bounds and model response
  validation. API configuration and `.env.example` document the settings;
  bounded values are checked at application startup.
- Latest Release solution build passed (6/6 projects, 0 warnings, 0 errors);
  after Debug rebuild the backend test project passed 78/78.
- Phase 6 still needs genuine passage reranking, a measurable evaluation
  pipeline, and live database/embedding/model acceptance. Phases 7–12 remain
  unimplemented or unverified and are not marked complete.
