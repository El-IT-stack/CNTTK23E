# Chi dung trong PT3. Dung worker dung truoc khi chay lenh nay.
# Bien moi truong chi ap dung trong qua trinh thu, duoc khoi phuc o finally.
$old=$env:GRADING_ROUTING_KEY
try {
 $env:GRADING_ROUTING_KEY='submission.grade'
 & (Join-Path $PSScriptRoot 'Run.ps1') -Project Grading.Worker
} finally {$env:GRADING_ROUTING_KEY=$old}
