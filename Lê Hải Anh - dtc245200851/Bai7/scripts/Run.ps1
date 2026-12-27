param(
 [ValidateSet('EventPublisher','EventSubscriber','Submission.Api','Notification.Api','Grading.Worker','Submission.RealtimeClient','Analytics.Worker')]
 [string]$Project='Submission.Api',
 [Parameter(ValueFromRemainingArguments=$true)][string[]]$AppArgs
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$solution=if($Project -in @('EventPublisher','EventSubscriber')){'PubSubDemo'}else{'EventDrivenNotificationSystem'}
$projectPath=Join-Path $root "$solution/src/$Project/$Project.csproj"
Push-Location $root
try {
 Write-Host (Get-Location).Path -ForegroundColor Cyan
 git rev-parse --short HEAD
 dotnet run --no-build --project $projectPath -- @AppArgs
 exit $LASTEXITCODE
} finally {Pop-Location}
