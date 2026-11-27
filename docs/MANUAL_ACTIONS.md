# Manual Actions and Environment Blocks

This file records the actions that still require a working local developer environment or live external credentials.

The task runner still cannot start PowerShell or cmd.exe, but development is
continuing through source edits and available build/test runners. Recent source
adds knowledge-ingestion auditing plus recipient-scoped SignalR notifications
for approval and document-processing status, retaining polling fallbacks. The
Application project build passed. The focused approval test was not discovered;
the Knowledge test runner passed its existing test assembly, but the latest
source assertions are not verified because the test-project build is blocked by
stale Azure assets (CS0433/CS1503 in Infrastructure).

## 1. Commands to verify latest source and packages

Run these from the repository root in a working PowerShell terminal. The test
project build must succeed before test results validate the new source:

```powershell
dotnet restore ToolMesh.sln
dotnet build backend\ToolMesh.Infrastructure\ToolMesh.Infrastructure.csproj --no-restore
dotnet build backend\ToolMesh.API\ToolMesh.API.csproj --no-restore
dotnet build ToolMesh.sln --no-restore
dotnet test backend\ToolMesh.Tests\ToolMesh.Tests.csproj --logger "console;verbosity=normal"
dotnet test backend\ToolMesh.Tests\ToolMesh.Tests.csproj --filter "FullyQualifiedName~Approval_lifecycle_publishes_workspace_scoped_status_notifications"
dotnet test backend\ToolMesh.Tests\ToolMesh.Tests.csproj --filter "FullyQualifiedName~Ingestion_worker_normalizes_text_and_persists_ordered_chunks"
dotnet list backend\ToolMesh.Infrastructure\ToolMesh.Infrastructure.csproj package --vulnerable --include-transitive
Select-String -Path backend\ToolMesh.Infrastructure\obj\project.assets.json -Pattern 'Azure.Monitor.OpenTelemetry.Exporter/1.8.3|Azure.Core/1.60.0|OpenTelemetry.Exporter.OpenTelemetryProtocol/1.15.3'
Push-Location frontend
npm run build
npm run lint
npm test
Pop-Location
```

Expected package verification: Azure Monitor exporter 1.8.3, Azure.Core 1.60.0,
OTLP exporter 1.15.3, no Azure.Identity direct/transitive duplicate. The build
should compile `DependencyInjection.cs` without CS0433/CS1503; vulnerability
listing should not report the three fixed OTLP advisories. Both focused lifecycle
tests must be discovered and pass before their latest source assertions are
verified; frontend build, lint, and tests validate SignalR-driven cache invalidation.

## 2. PowerShell / command execution

This task runner cannot start the user's terminal processes, so it cannot
independently run the commands above or execute `npm`, Docker Compose, or OpenTofu.
The current source has not yet been validated through a fresh full-solution
build. Prior backend test results apply only to the test assembly available to
Test Explorer at the time; they are not proof that the latest source compiles.
Frontend build/lint/tests and Docker/Compose remain unverified.

## 3. Live infrastructure validation

The following need a host with Docker Desktop and working Compose access:

- PostgreSQL + pgvector
- Redis
- MinIO
- Ollama / local models
- Embeddings service
- API, worker, and frontend startup tests
- Migration execution against live PostgreSQL

No data deletion or destructive cleanup should be performed while validation is pending.

## 4. External provider validation

Live acceptance for the following integrations requires credentials and callback configuration:

- GitHub OAuth
- Google / Gmail / Google Drive OAuth
- Slack OAuth
- Notion OAuth

A stable `IntegrationCredentials__EncryptionKey` and valid redirect URIs must be configured before provider acceptance testing.

## 5. Azure / public deployment readiness

An Azure/OpenTofu baseline and manual GitHub OIDC deployment workflow are now
present, but neither has passed local syntax/provider validation nor been
applied. Deployment still requires a valid subscription, remote state backend,
GitHub environment secrets/variables, OIDC role assignments, and a reachable
Ollama-compatible `KNOWLEDGE_CHAT_ENDPOINT`. OAuth acceptance additionally
requires external provider credentials, callbacks, consent, and live accounts.

## 6. Recommended next step

On a host with working command access, run the
backend and frontend suites, validate OpenTofu, and run Docker Compose checks.
Then verify the Phase 9 and Phase 10 migrations against live PostgreSQL, finish
audit/monitoring and SignalR acceptance, deploy Azure staging, and perform
end-to-end release checks. OAuth/provider acceptance remains dependent on
external credentials.
