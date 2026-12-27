@echo off
chcp 65001 >nul
echo [1/4] Khoi dong RabbitMQ bang Docker...
docker compose up -d
timeout /t 5 /nobreak >nul

echo [2/4] Khoi dong BidValidationService (gRPC :5001)...
start "BidValidationService" cmd /k "cd /d %~dp0BidValidationService && dotnet run"
timeout /t 3 /nobreak >nul

echo [3/4] Khoi dong AuditWorker...
start "AuditWorker" cmd /k "cd /d %~dp0AuditWorker && dotnet run"
timeout /t 2 /nobreak >nul

echo [4/4] Khoi dong AuctionApi (Web + SignalR :5000)...
start "AuctionApi" cmd /k "cd /d %~dp0AuctionApi && dotnet run"

timeout /t 4 /nobreak >nul
start http://localhost:5000
echo Hoan tat! Trinh duyet dang mo http://localhost:5000
