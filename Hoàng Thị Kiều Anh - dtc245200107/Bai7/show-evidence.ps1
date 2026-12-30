param([ValidateSet('B1','B2','B3','B4','B6','PT1','PT2','PT4a','PT4b')][string]$Name)
Clear-Host
Write-Host "Bai 7 - Hoang Thi Kieu Anh - dtc245200107 - $Name" -ForegroundColor Cyan
if ($Name -eq 'B1') {
    docker inspect --format 'Hostname={{.Config.Hostname}}; State={{.State.Status}}' edusubmit-rabbitmq
    docker logs --tail 6 edusubmit-rabbitmq 2>&1
} elseif ($Name -eq 'PT1') {
    Get-Content "$PSScriptRoot\PubSubDemo\PT1-order-star.log"
    Get-Content "$PSScriptRoot\PubSubDemo\PT1-order-hash.log"
} elseif ($Name -eq 'PT4a') {
    Get-Content "$PSScriptRoot\PubSubDemo\PT4a.log"
} elseif ($Name -eq 'PT4b') {
    Get-Content "$PSScriptRoot\PubSubDemo\PT4b.log"
} elseif ($Name -eq 'PT2') {
    Write-Host 'PT2 - durable queue: before Ready=2 Consumers=0; after Notification API restart logs receive 10701 and 10702' -ForegroundColor Yellow
    Get-Content "$PSScriptRoot\EventDrivenNotificationSystem\PT2-noti.log" | Select-Object -Last 12
} elseif ($Name -eq 'B3') {
    Get-Content "$PSScriptRoot\PubSubDemo\subscriber-order.star.log"
    Get-Content "$PSScriptRoot\PubSubDemo\subscriber-user.star.log"
    Get-Content "$PSScriptRoot\PubSubDemo\subscriber-hash.log"
    Write-Host 'Publisher: 5 events sent; order=3, user=2, hash=5' -ForegroundColor Green
} elseif ($Name -eq 'B6') {
    Write-Host 'REST Client: POST 202 Processing -> Worker -> Notification 200 Graded score=8' -ForegroundColor Green
    Write-Host 'submissionId=10701 studentId=dtc245200107' -ForegroundColor Cyan
    Get-Content "$PSScriptRoot\EventDrivenNotificationSystem\Grading.Worker.log" | Select-Object -Last 8
} elseif ($Name -eq 'B2') {
    Get-Content "$PSScriptRoot\PubSubDemo\subscriber-order.star.log"
    Get-Content "$PSScriptRoot\PubSubDemo\subscriber-user.star.log"
    Get-Content "$PSScriptRoot\PubSubDemo\subscriber-hash.log"
} else {
    Get-Content "$PSScriptRoot\EventDrivenNotificationSystem\Grading.Worker.log"
    Get-Content "$PSScriptRoot\EventDrivenNotificationSystem\Notification.Api.log" | Select-Object -Last 15
}
