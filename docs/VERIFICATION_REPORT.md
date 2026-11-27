# ToolMesh Verification Report

Last updated: 2026-11-17

## Summary

ToolMesh is not release-ready. The latest Release solution build succeeded
(6/6 projects), the freshly built Debug backend test project passed 144/144
tests, and the latest frontend standalone validation passed production build,
lint, 4 Vitest tests, and a dev-server probe (4/4 assertions). Phase 2 email
verification, password reset, and browser refresh-session handling are now
implemented alongside workspace management updates. Phase 7 final-response
streaming is implemented with incremental redaction before SignalR publication.
Live SMTP, Ollama/SignalR, Docker/infrastructure, OpenTofu, Azure, OAuth/provider,
and end-to-end release acceptance remain outstanding.
Phase 6 performs a bounded model-assisted check that
each generated claim is supported by its cited evidence and fails closed on any
verdict other than the exact positive response. Live model accuracy and
adversarial evidence testing remain pending. Docker/live infrastructure,
OpenTofu, Azure deployment, OAuth/provider acceptance, and end-to-end release
work remain pending.

## Full feature sweep (2026-11-26, later)

Automated sweeps against the live local stack, all passing:

- API sweep, 83 checks: auth (register, duplicate, wrong password, login,
  profile, refresh cookie, verification and reset emails via Mailpit),
  workspaces (create/update/invite/accept/reject/role/transfer/remove, tenant
  isolation), integrations (catalog, clear error without OAuth app), knowledge
  (Markdown/TXT/DOCX/PDF upload, rejection of unsupported files, indexing,
  search, cited answer, traces, RAG evaluation, reindex, delete), MCP clients,
  agents (profile CRUD, conversation, grounded reply, outsider denied),
  approval policies, audit list/CSV export/outsider denied.
- MCP + approvals flow, 34 checks, against the new `ToolMesh.DevMcpServer`
  (real MCP server over HTTPS): register, discover, classify, invoke with
  schema validation, wrong/rotated secrets, approval request, self-approval
  refused, approve, execute (task created on the server), single use,
  rejection, agent planning and running an MCP tool step.
- Browser sweep, 28 steps with zero failed API calls or page errors: every
  page's main actions as two real users, including the two-person approval.
- External MCP client: `initialize`, `tools/list` and `tools/call` through
  `https://localhost:7161/mcp`; wrong secret 401; plain HTTP refused; disabled
  tools refused.

Defects found and fixed: MCP credential rotation crashed (500) and approval
decisions could never be saved, both because child rows with client-assigned
keys were added via tracked navigations (EF issued UPDATEs); covered by new
PostgreSQL-backed tests. Auth rate limit was shared with session refresh and
locked users out; server validators never ran; workspace UI had no team
management; Tool Explorer could not classify write tools, so approvals could
not be started from the UI; approval tool list was stale after reclassifying a
tool; raw IDs and raw HTTP errors were shown to users.

Backend 178/178, frontend 9/9, production build and lint pass.

## Live localhost run (2026-11-26)

First run of the full stack against live services (Docker PostgreSQL+pgvector,
Redis, MinIO, Mailpit, TEI embeddings; local Ollama `llama3.2`; API, worker and
Vite run natively via `scripts/start-local.ps1`).

Defects found only by running live, all fixed with regression tests where
testable:

- Hand-written EF model snapshot was invalid (`Navigation("Decisions")` before
  its relationship), so `database update` failed. Snapshot regenerated from the
  DbContext; migrated schema diffed against the model and matches apart from
  extra column defaults, five FK indexes the migrations never created, and one
  nullable column the model marks required.
- `Phase6ConfigurableEmbeddingDimensions` recreated an HNSW index on an
  unbounded `vector` column, which pgvector rejects. The ANN index is dropped;
  similarity search is exact after workspace/ACL filtering.
- JWT inbound claim mapping renamed `sub`, so most controllers rejected valid
  tokens (workspace creation returned 409). `MapInboundClaims = false`.
- The worker could not start: `IMcpRemoteServerClient` was registered only in
  the API host. Moved to Infrastructure.
- The MinIO client was given a URL where the SDK expects `host:port`, so all
  uploads failed. Endpoint parsing accepts both and derives SSL from the scheme.
- `minio/minio` is no longer published on Docker Hub; Compose uses
  `cgr.dev/chainguard/minio` with an `mc ready` healthcheck.
- RAG grounding with a small local model: citations written after the full
  stop were treated as uncited; the whole-answer verifier rejected correct
  answers; refinement-planner JSON errors failed answers that already had
  evidence. Citations are re-attached to their sentence, verification is
  per sentence against only the cited excerpts (still fail-closed), and planner
  failure falls back to initial evidence.
- Agent planner copied the clarification example verbatim; prompt now defaults
  to knowledge steps with a concrete example.

Results: build 6/6, backend tests 172/172, frontend build + 4/4 tests. Live:
register → workspace → upload → indexed → search → cited answers (an
unanswerable question is refused) → two-step agent conversation with a correct
combined answer. With `llama3.2` (3B), individual knowledge steps still fail
grounding intermittently; a larger model is recommended.

## Current session checks (2026-11-16)

- `dotnet build ToolMesh.sln --configuration Release`: passed, 6/6 projects.
- `ToolMesh.Tests.csproj` fresh Debug build and test run: 144 passed, 0 failed,
  0 skipped.
- Frontend standalone runtime validation: production build, lint, 4 Vitest
  tests, and dev-server HTTP probe all passed (4/4 assertions).
- Docker Compose config/image builds, live migrations/services, OpenTofu,
  Azure deployment, OAuth/provider acceptance, and end-to-end release checks
  were not run.

## Latest focused update (2026-11-17)

- Added bounded document-ingestion counters and duration histograms for indexed,
  failed, and retry-scheduled jobs; added corresponding Grafana panels.
- Added bounded MCP server discovery health-outcome and duration metrics with
  Grafana panels. These only measure explicit discovery attempts, not continuous
  availability.
- Release solution build passed (6/6 projects); freshly built backend tests
  passed (144/144, 0 skipped).
- The ingestion metrics and dashboard have not been verified against a live
  Prometheus/Grafana instance. The PowerShell command runner is unavailable.

## Verified

- Release solution build: 6/6 projects succeeded. The native build result
  reported no warnings or errors.
- Backend Release solution build: 6/6 projects succeeded.
- Backend Debug test-project build: succeeded.
- Backend test project: 144 passed, 0 failed, 0 skipped. Agent tests cover
  plan allowlisting/limits, conversation authorization, duplicate execution
  rejection, persisted completion, failure recording, and checkpoint resume.
- Migration discovery and generated SQL assertions passed in the backend test
  suite, including retrieval traces, configurable vector dimensions, and the
  new agent profile schema.
- Authorization and workspace-isolation behavior has automated backend
  coverage; this is not a full security assessment.
- Production startup rejects a missing, weak, or known development JWT secret,
  and rejects an invalid or reused integration-credential encryption key.
  Five focused tests cover production rejection, valid distinct keys, and
  development compatibility.
- The authenticated retrieval-trace listing endpoint passed the Release
  solution build; service tests verify membership enforcement, bounded limits,
  and response privacy.
- Initial retrieval I/O failures and timeouts now persist reference-only
  failure traces; caller cancellations are not converted into service errors.
  Focused cases passed in the backend suite.
- Embedding model ID and dimensions are configurable across the API, worker,
  and Compose embedding service. Indexing and querying validate vector lengths;
  pgvector storage is unbounded with a preserving migration from the prior
  384-dimension column. Tests cover 512-dimensional ingestion/search and SQL
  migration generation; live application remains unverified.
- Phase 7 implementation: profile CRUD and allowlisted tools,
  workspace/user-scoped conversations, persisted messages/executions/steps,
  Semantic Kernel 1.82.0 JSON planning, read-only Knowledge/MCP execution, and
  a React profile/chat/activity UI are implemented. Final responses now stream
  over authenticated SignalR groups with incremental secret redaction. Release
  build, 141 backend tests, and current frontend standalone checks pass. The
  migrations, Ollama model path, live SignalR delivery, and end-to-end
  MCP/knowledge execution have not been accepted against live services.

## Blocked or unverified

- The PowerShell runner cannot spawn `pwsh.exe` or `powershell.exe` (`ENOENT`).
  The current Release solution build and backend tests were run through the
  available .NET validation tools and passed. Docker and OpenTofu CLI checks
  remain blocked from this runner. Earlier frontend eval-plan attempts timed
  out, but the latest standalone run passed all 4 assertions.
- The two reported state-in-effect lint sites were removed by keying the
  workspace-scoped panels to the selected workspace.
- An intermediate `npm ci` attempt failed with EPERM unlinking
  `frontend/node_modules/@rolldown/binding-win32-x64-msvc/rolldown-binding.win32-x64-msvc.node`.
  The root cause was a stale Vite validation process holding the native module,
  not a permanent dependency break. The successful rerun confirmed the issue was
  transient and resolved after the process ended.
- Docker Compose and live service acceptance remain pending because the host
  command environment in this session cannot start PowerShell or run compose
  commands. PostgreSQL/pgvector, Redis, MinIO, Ollama, embeddings, and the
  live migration path are therefore unverified here.
- OAuth flows and synchronization against real GitHub, Gmail, Google Drive,
  Slack, and Notion accounts are not accepted; provider credentials, scopes,
  callbacks, and a stable credential-encryption key are required.
- MCP HTTPS and live remote-server acceptance remain pending.
- No complete frontend-to-backend end-to-end run, performance test,
  accessibility review, production security assessment, or Azure deployment
  validation has been completed in this session.
- This is an environment blocker, not a confirmed code defect in the repository.
  The codebase contains the major Platform, MCP, knowledge, agent, and approval
  implementation paths, but the final live verification remains to be executed
  on a host with working PowerShell/Docker access.

## Phase status

- Phase 1: baseline implementation exists; live infrastructure acceptance is
  pending.
- Phase 2: identity/workspace implementation exists; full production and
  tenant-isolation acceptance remains pending.
- Phases 3–5: substantial implementation exists; external-provider and live
  service acceptance remains pending.
- Phase 6: hybrid retrieval, ACL-filtered grounded-answer slice, persistent
  reference-only retrieval traces, configurable weighted reciprocal-rank
  fusion, bounded Ollama-assisted query refinement, and optional TEI
  cross-encoder reranking are implemented and have automated tests. A
  fail-closed model-assisted check now verifies generated claims against their
  cited excerpts; automated tests cover valid-citation unsupported claims and
  strict verdict parsing. Its accuracy still needs live-model and adversarial
  evaluation. An
  authenticated trace-history endpoint exposes only result status and
  citation references; the corresponding frontend view and its service test
  passed standalone validation. The embedding model and dimensions are
  configurable, and vector sizes are checked before indexing and search.
  Reranking
  request/response behavior was checked against the official TEI schema and
  endpoint source. An offline three-case RRF evaluation reports P@3, Recall@3,
  MRR@3, and nDCG@3; it passes with P@3=0.444, Recall@3=1.000, MRR@3=1.000,
  and nDCG@3=1.000 on that small deterministic fixture. Live retrieval
  evaluation, live evidence-sufficiency accuracy testing, and model/database
  acceptance remain incomplete.
- Phase 7: profiles, conversations, message and execution persistence,
  bounded Semantic Kernel planning, authorized read-only Knowledge/MCP steps,
  frontend chat/activity UI, redacted streamed final responses, and a client
  cancellation control, and a clarification-only planning path are implemented.
  Focused tests cover cancellation persistence and valid/invalid clarification
  plans. Live migrations, Ollama, SignalR, MCP, and RAG execution remain
  unverified.
- Phase 8: approval policies, decisions, a single-use execution endpoint, and
  frontend action are implemented. The current backend build and tests pass;
  live provider acceptance remains pending. Ordinary MCP and agent invocations
  remain read-only; only the claimed, exact approved operation uses the
  dedicated write path.
- Phase 9: stale executions become Recoverable; encrypted validated plans and
  checkpoints support atomic, bounded user-initiated resume. Completed steps
  are preserved, interrupted read-only steps may be retried, and exponential
  backoff is enforced. Client cancellation now marks an execution Cancelled and
  releases its conversation. Live PostgreSQL/worker interruption acceptance
  remains.
- Phase 10: append-only business audit records cover approval lifecycle, MCP
  tool invocations, and reference-only terminal agent execution outcomes.
  Integration health checks and connection disconnections now also create
  credential-free lifecycle audit events. Compose now provisions a localhost
  Grafana instance, Prometheus datasource, and MCP/agent/RAG/approval operations
  dashboard. RAG retrieval emits bounded outcome and latency metrics, approval
  decisions emit wait-time metrics, integration checks report provider/status,
  and agent recovery attempts are counted. A
  successful worker-poll heartbeat, stale-worker alert, and bounded transient
  failure counter are configured. The worker retries known transient dependency
  failures with capped exponential backoff. Compose parsing, alert evaluation,
  live worker recovery, and dashboard loading remain unverified. Document
  ingestion now records bounded outcome and duration metrics with dashboard
  panels, and explicit MCP discovery attempts also report bounded health
  outcomes and duration. Live export and visualization remain unverified;a
  discovery metrics are not a substitute for periodic availability checks.
  Compose parsing, alert evaluation, and live dashboard loading remain
  unverified.
  Workspace admin/auditor APIs provide filtering, pagination, and bounded CSV
  export; the dashboard includes audit history. API/worker HTTP and runtime
  telemetry supports OTLP; local Compose routes metrics through an OpenTelemetry
  Collector to Prometheus and exports traces
  to collector logs after URL query redaction. Authenticated per-user SignalR
  events report agent execution and checkpoint transitions. MCP audit records
  preserve the user actor for user-triggered runs. Source now also publishes
  approval request, decision, invalidation, and execution status updates over
  SignalR, limited to requesters/current administrators; document-processing
  status is sent only to its uploader. The dashboard invalidates cached data and
  retains polling. The current Release solution build and backend test suite
  passed; live SignalR delivery remains unverified. Integration-sync events,
  retention, production dashboards/alerts, and live telemetry checks remain.
- Phase 11: Azure/OpenTofu infrastructure and a manual OIDC rollout workflow
  are present, but formatting/provider validation, cloud deployment, migration
  execution, and rollback acceptance are incomplete.
- Phase 12: final end-to-end, live migration, and release verification is
  incomplete.

The last observed lock holder was a validation-started Vite process (PID
19696). The user checked and reported that PID was not found; no process was
stopped. The successful `npm ci` confirms the EPERM blocker is cleared.

The user reports that PowerShell 5.1, dotnet 10.0.300 preview, npm 11.6.0,
Docker 28.4.0, and Docker Compose are available in their interactive terminal.
This session could not independently verify those versions through its task
runner. No containers or volumes were changed.

## Release decision

**Not ready for release.** The current Release solution build and 136 backend
tests pass, but frontend checks timed out and Docker/live infrastructure,
OpenTofu validation, Azure provisioning, production monitoring, and provider
acceptance remain outstanding. CI includes frontend tests, OpenTofu validation,
image scanning, and production container builds, but that workflow has not run
in this session.

The path to release readiness is therefore:

1. Evaluate evidence-verification false positives against live and adversarial
   inputs, then complete frontend build/lint/tests and OpenTofu checks.
2. Run CI container/Compose validation and apply migrations against the full
   local stack.
3. Apply migrations and verify PostgreSQL/Redis/MinIO/Ollama/embeddings in Compose.
4. Finish audit coverage/retention and production monitoring; deploy and validate Azure staging.
5. Complete OAuth/provider acceptance and the end-to-end release checklist.

Until implementation and those checks pass, do not describe the project as
complete or production-verified.
