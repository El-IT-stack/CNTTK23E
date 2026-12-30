# Script khởi động đồng bộ 4 dịch vụ An Tâm Care (Native Windows + Laragon)
# Yêu cầu: Đã bật Laragon MySQL (cổng 3306) và RabbitMQ (cổng 5672)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

Write-Host "=== An Tam Care - Khoi dong 4 service ===" -ForegroundColor Cyan

Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project src/Schedule.Grpc"
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project src/Queue.Worker"
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project src/Notification.Api"
Start-Sleep -Seconds 2
Start-Process powershell -ArgumentList "-NoExit", "-Command", "cd '$root'; `$env:ASPNETCORE_ENVIRONMENT='Development'; dotnet run --project src/Booking.Api --urls http://localhost:5225"

Write-Host "Da mo 4 cua so service:" -ForegroundColor Green
Write-Host "  - Web UI & API:     http://localhost:5225"
Write-Host "  - Swagger:          http://localhost:5225/swagger"
Write-Host "  - GraphQL IDE:      http://localhost:5225/graphql"
Write-Host "  - Notification Hub: http://localhost:5202/hubs/queue"
Write-Host "  - Schedule.Grpc:    http://localhost:5201 (Health: http://localhost:5211/health)"
Write-Host "  - Worker Health:    http://localhost:5203/health"
