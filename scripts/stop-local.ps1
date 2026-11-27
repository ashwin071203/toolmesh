<#
.SYNOPSIS
  Stops the locally running ToolMesh API, worker and frontend, then stops the
  Docker services. Data volumes are kept; pass -RemoveVolumes to delete them.
#>
param(
    [switch]$RemoveVolumes
)

$root = Resolve-Path (Join-Path $PSScriptRoot '..')
Set-Location $root

foreach ($name in 'ToolMesh.API', 'ToolMesh.Workers', 'ToolMesh.DevMcpServer') {
    Get-Process -Name $name -ErrorAction SilentlyContinue | Stop-Process -Force
}

try {
    $vite = Get-NetTCPConnection -LocalPort 5173 -State Listen -ErrorAction Stop
    $vite | ForEach-Object { Stop-Process -Id $_.OwningProcess -Force -ErrorAction SilentlyContinue }
} catch {
    # Nothing listening on the frontend port.
}

if ($RemoveVolumes) {
    docker compose down -v
} else {
    docker compose stop
}

Write-Host 'ToolMesh stopped.' -ForegroundColor Yellow
