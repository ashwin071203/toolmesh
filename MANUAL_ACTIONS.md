# Manual Actions Required

These are external/environment actions, not code changes. Do not paste secrets
into chat or commit them.

## 1. Frontend validation

No manual action is currently required. The user checked PID 19696 and
reported it was not found. The latest standalone run then passed `npm ci`,
production build, lint with no warnings, all three Vitest tests, and the
development-server HTTP probe. No process was stopped, and no files or
permissions were altered to clear the lock.

## 2. Restore Docker CLI access for local acceptance

The user reports Windows PowerShell 5.1 is installed at
`C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe` and Docker
Desktop's Linux engine is running. The command runner nevertheless cannot
resolve `powershell.exe` or `pwsh.exe` by name, so it cannot run Docker or
Compose commands.

1. Make the installed PowerShell executable available by name to the command
   runner, or provide an equivalent supported terminal execution route.
2. Then validate Compose configuration and inspect the service health before
   starting the stack. Preserve all named volumes; do not prune or remove them.

## 3. Configure external providers when ready for acceptance

Create OAuth applications and configure their exact callback URIs and requested
read-only scopes for GitHub, Google (Gmail and Drive), Slack, and Notion. Put
client IDs/secrets and a stable 32-byte base64 encryption key in the ignored
local `.env`; do not commit or share the values. Reauthorize connections after
scope changes.

## 4. Prepare production deployment acceptance

Provide access to an Azure subscription with permissions for the planned
resources, an approved deployment identity, and trusted TLS certificate
material. Store secrets in the selected Azure secret store; do not put them in
source control. Deployment is not verified until infrastructure and rollback
procedures have run in that environment.
