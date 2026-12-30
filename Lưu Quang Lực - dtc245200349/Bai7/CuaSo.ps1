param([string]$App,[string]$Pattern)
$ErrorActionPreference='Stop'
$dir=if ($App.StartsWith('Event')) {'PubSubDemo'} else {'EventDrivenNotificationSystem'}
Set-Location (Join-Path $PSScriptRoot $dir)
Write-Host $PWD.Path -ForegroundColor Cyan
Write-Host "git rev-parse --short HEAD" -ForegroundColor Yellow
git rev-parse --short HEAD
$env:Logging__LogLevel__Microsoft='Warning'
$exe="src/$App/bin/Debug/net10.0/$App.dll"
if ($App -in 'EventPublisher','Submission.RealtimeClient') {Start-Sleep 8}
Write-Host "dotnet $exe $Pattern" -ForegroundColor Green
if ($Pattern) {dotnet $exe $Pattern} else {dotnet $exe}
