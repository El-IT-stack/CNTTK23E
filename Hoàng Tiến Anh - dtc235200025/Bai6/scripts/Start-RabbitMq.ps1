$ErrorActionPreference = 'Stop'
$docker = Get-Command docker -ErrorAction SilentlyContinue
if ($docker) {
    $dockerExe = $docker.Source
} else {
    $candidates = @(
        "$env:LOCALAPPDATA/Programs/DockerDesktop/resources/bin/docker.exe",
        "$env:ProgramFiles/Docker/Docker/resources/bin/docker.exe"
    )
    $dockerExe = $candidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
}
if (-not $dockerExe) { throw 'Chua tim thay Docker Desktop. Hay cai va mo Docker Desktop truoc.' }
# Also lets Docker locate its credential helper when the current terminal has an old PATH.
$env:PATH = (Split-Path -Parent $dockerExe) + ';' + $env:PATH
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    & $dockerExe compose up -d --wait
    if ($LASTEXITCODE -ne 0) { throw 'Khong bat duoc RabbitMQ. Kiem tra Docker Desktop dang chay.' }
    Write-Host 'RabbitMQ san sang: http://localhost:15672 (guest / guest)'
} finally { Pop-Location }
