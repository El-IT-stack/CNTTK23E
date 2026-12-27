$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
foreach($solution in @('PubSubDemo','EventDrivenNotificationSystem')){
 dotnet build (Join-Path $root "$solution/$solution.slnx") --tl:off
 if($LASTEXITCODE -ne 0){throw "Build failed: $solution"}
}
