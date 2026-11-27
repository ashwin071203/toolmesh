<#
.SYNOPSIS
  Runs the backend (xUnit) and frontend (Vitest, typecheck, lint) test suites.
#>
# Native tools (docker, dotnet, npm) write progress to stderr; failures are
# detected through $LASTEXITCODE instead of treating stderr as fatal.
$ErrorActionPreference = 'Continue'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $root

dotnet test backend/ToolMesh.Tests/ToolMesh.Tests.csproj --nologo
if ($LASTEXITCODE -ne 0) { throw 'Backend tests failed.' }

Push-Location frontend
try {
    npm run build
    if ($LASTEXITCODE -ne 0) { throw 'Frontend build failed.' }
    npm test
    if ($LASTEXITCODE -ne 0) { throw 'Frontend tests failed.' }
    npm run lint
} finally {
    Pop-Location
}
