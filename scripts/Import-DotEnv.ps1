<#
.SYNOPSIS
  Loads KEY=VALUE pairs from the repository .env file into the current process
  environment. Blank values are skipped so appsettings defaults still apply.
#>
param(
    [string]$Path = (Join-Path $PSScriptRoot '..\.env')
)

if (-not (Test-Path $Path)) {
    Write-Warning "No .env file found at $Path"
    return
}

foreach ($line in Get-Content $Path) {
    $trimmed = $line.Trim()
    if ($trimmed -eq '' -or $trimmed.StartsWith('#')) { continue }
    $separator = $trimmed.IndexOf('=')
    if ($separator -lt 1) { continue }
    $name = $trimmed.Substring(0, $separator).Trim()
    $value = $trimmed.Substring($separator + 1).Trim()
    if ($value -eq '') { continue }
    Set-Item -Path "Env:$name" -Value $value
}
