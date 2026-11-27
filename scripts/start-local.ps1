<#
.SYNOPSIS
  Starts the full ToolMesh stack on localhost.

.DESCRIPTION
  1. Creates .env from .env.example if needed and generates a local
     credential-encryption key.
  2. Starts PostgreSQL+pgvector, Redis, MinIO, Mailpit and the embeddings
     server in Docker and waits until they are ready.
  3. Builds the .NET solution and applies EF Core migrations.
  4. Opens three terminal windows: API (http://localhost:5217), background
     worker, and the Vite frontend (http://localhost:5173).

  Ollama is used for answers and agents. Install it from https://ollama.com and
  run `ollama pull llama3.2` once; it listens on http://localhost:11434.

.EXAMPLE
  powershell -ExecutionPolicy Bypass -File scripts\start-local.ps1
#>
param(
    [switch]$SkipInfrastructure,
    [switch]$SkipBuild
)

# Native tools (docker, dotnet, npm) write progress to stderr; failures are
# detected through $LASTEXITCODE instead of treating stderr as fatal.
$ErrorActionPreference = 'Continue'
$root = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $root

function Write-Step([string]$message) {
    Write-Host ''
    Write-Host "==> $message" -ForegroundColor Yellow
}

# --- 1. Environment file -----------------------------------------------------
if (-not (Test-Path '.env')) {
    Write-Step 'Creating .env from .env.example'
    Copy-Item '.env.example' '.env'
}

$envText = Get-Content '.env' -Raw
if ($envText -match '(?m)^IntegrationCredentials__EncryptionKey=\s*$') {
    Write-Step 'Generating a local credential-encryption key'
    $bytes = New-Object byte[] 32
    [System.Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    $key = [Convert]::ToBase64String($bytes)
    $envText = $envText -replace '(?m)^IntegrationCredentials__EncryptionKey=\s*$', "IntegrationCredentials__EncryptionKey=$key"
    Set-Content -Path '.env' -Value $envText -NoNewline -Encoding utf8
}

. (Join-Path $PSScriptRoot 'Import-DotEnv.ps1')

# --- 2. Infrastructure --------------------------------------------------------
if (-not $SkipInfrastructure) {
    Write-Step 'Starting Docker services (postgres, redis, minio, mailpit, embeddings)'
    docker compose up -d postgres redis minio mailpit embeddings
    if ($LASTEXITCODE -ne 0) { throw 'docker compose failed. Is Docker Desktop running (and not paused)?' }

    Write-Step 'Waiting for PostgreSQL, Redis and MinIO health checks'
    $deadline = (Get-Date).AddMinutes(3)
    do {
        $statuses = docker compose ps --format '{{.Service}}={{.Health}}' postgres redis minio
        $unhealthy = @($statuses | Where-Object { $_ -notmatch '=healthy$' })
        if ($unhealthy.Count -eq 0) { break }
        Start-Sleep -Seconds 3
    } while ((Get-Date) -lt $deadline)
    if ($unhealthy.Count -gt 0) { throw "Services not healthy: $($unhealthy -join ', ')" }

    Write-Step 'Waiting for the embeddings server (first run downloads the model)'
    $deadline = (Get-Date).AddMinutes(10)
    do {
        try {
            Invoke-WebRequest -UseBasicParsing -Uri 'http://localhost:8081/health' -TimeoutSec 3 | Out-Null
            $embeddingsReady = $true
        } catch {
            $embeddingsReady = $false
            Start-Sleep -Seconds 5
        }
    } while (-not $embeddingsReady -and (Get-Date) -lt $deadline)
    if (-not $embeddingsReady) { Write-Warning 'Embeddings server is not ready yet; document indexing will retry.' }
}

# --- 3. HTTPS dev certificate (needed by the dev MCP server) ------------------
dotnet dev-certs https --check --trust *> $null
if ($LASTEXITCODE -ne 0) {
    Write-Step 'Trusting the .NET HTTPS development certificate (click Yes on the Windows prompt)'
    dotnet dev-certs https --trust
}

# --- 4. Build and migrate -----------------------------------------------------
if (-not $SkipBuild) {
    Write-Step 'Building the .NET solution'
    dotnet build ToolMesh.sln --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed.' }
}

Write-Step 'Applying database migrations'
dotnet tool restore | Out-Null
dotnet ef database update --no-build `
    --project backend/ToolMesh.Infrastructure/ToolMesh.Infrastructure.csproj `
    --startup-project backend/ToolMesh.API/ToolMesh.API.csproj
if ($LASTEXITCODE -ne 0) { throw 'Database migration failed.' }

if (-not (Test-Path 'frontend/node_modules')) {
    Write-Step 'Installing frontend dependencies'
    Push-Location frontend
    npm ci
    Pop-Location
}

# --- 5. Launch processes ------------------------------------------------------
Write-Step 'Launching API, worker, dev MCP server and frontend in new windows'
$importEnv = ". '$(Join-Path $PSScriptRoot 'Import-DotEnv.ps1')'"
# Launch child windows with the same PowerShell executable running this script
# (works for Windows PowerShell 5.1 and PowerShell 7 alike).
$shell = (Get-Process -Id $PID).Path

function Test-PortInUse([int]$port) {
    try {
        return @(Get-NetTCPConnection -LocalPort $port -State Listen -ErrorAction Stop).Count -gt 0
    } catch {
        return $false
    }
}

function Start-ToolMeshWindow([string]$title, [int]$port, [string]$command) {
    if ($port -gt 0 -and (Test-PortInUse $port)) {
        Write-Host "  $title is already running on port $port; leaving it as is."
        return
    }
    if ($port -eq 0 -and (Get-Process -Name 'ToolMesh.Workers' -ErrorAction SilentlyContinue)) {
        Write-Host "  $title is already running; leaving it as is."
        return
    }
    Start-Process $shell -ArgumentList @('-NoExit', '-Command', "`$Host.UI.RawUI.WindowTitle='$title'; $command")
    Write-Host "  Started $title"
}

Start-ToolMeshWindow 'ToolMesh API' 5217 "Set-Location '$root'; $importEnv; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --no-build --no-launch-profile --project backend/ToolMesh.API --urls 'http://localhost:5217;https://localhost:7161'"
Start-ToolMeshWindow 'ToolMesh Worker' 0 "Set-Location '$root'; $importEnv; `$env:DOTNET_ENVIRONMENT='Development'; dotnet run --no-build --no-launch-profile --project backend/ToolMesh.Workers"
Start-ToolMeshWindow 'ToolMesh Dev MCP Server' 7300 "Set-Location '$root'; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --no-build --no-launch-profile --project backend/ToolMesh.DevMcpServer"
Start-ToolMeshWindow 'ToolMesh Frontend' 5173 "Set-Location '$root\frontend'; npm run dev"

Write-Host ''
Write-Host 'ToolMesh is starting:' -ForegroundColor Green
Write-Host '  App        http://localhost:5173'
Write-Host '  API        http://localhost:5217/api/v1/health/ready'
Write-Host '  Mail       http://localhost:8025   (verification and reset emails)'
Write-Host '  MinIO      http://localhost:9001'
Write-Host '  Dev MCP    https://localhost:7300/mcp   (register this in MCP gateway)'
Write-Host '  MCP for AI clients  https://localhost:7161/mcp   (Basic auth: client id + secret)'
Write-Host ''
Write-Host 'Stop everything with: powershell -ExecutionPolicy Bypass -File scripts\stop-local.ps1'
