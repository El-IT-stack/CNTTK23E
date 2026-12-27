# Chạy bằng dot-source: . .\scripts\env.ps1 (mỗi terminal mới).
$ErrorActionPreference = 'Stop'
$Bai7Root = Split-Path $PSScriptRoot -Parent
$Bai7Dotnet = Join-Path $env:ProgramFiles 'dotnet'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    if (-not (Test-Path (Join-Path $Bai7Dotnet 'dotnet.exe'))) { throw 'Can cai .NET SDK 10.' }
    $env:Path = "$Bai7Dotnet;$env:Path"
}
$env:DOTNET_CLI_HOME = Join-Path $Bai7Root '.tools'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:NUGET_PACKAGES = Join-Path $env:USERPROFILE '.nuget\packages'
Set-Location $Bai7Root
Write-Host 'Bai 7 | Hoang Tien Anh | dtc235200025 | submission dau: 2501'
