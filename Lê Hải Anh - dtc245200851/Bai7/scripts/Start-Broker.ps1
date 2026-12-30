$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot -Parent
$existing=docker ps -a --filter 'name=^/bai7-rabbitmq-dtc245200851$' --format '{{.Names}}'
if($LASTEXITCODE -ne 0){throw 'Docker Desktop chua san sang.'}
if($existing -eq 'bai7-rabbitmq-dtc245200851'){docker start bai7-rabbitmq-dtc245200851}
else{docker compose -f (Join-Path $root 'compose.yaml') up -d}
if($LASTEXITCODE -ne 0){throw 'Docker chua san sang hoac cong 5674/15674 dang ban.'}
Write-Host 'RabbitMQ: localhost:5674. Management: http://localhost:15674 (guest/guest)'
Write-Host 'Hostname: rabbit@rmq-dtc245200851. Khong dung compose down -v neu muon giu tin.'
