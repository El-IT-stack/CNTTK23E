[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$OutputEncoding = [System.Text.Encoding]::UTF8

$projectRoot = $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($projectRoot)) {
    $projectRoot = (Get-Location).Path
}

$screenshotsDir = Join-Path $projectRoot "screenshots"

if (-not (Test-Path -LiteralPath $screenshotsDir)) {
    New-Item -ItemType Directory -Path $screenshotsDir -Force | Out-Null
    Write-Host "[TẠO THƯ MỤC] Đã tạo thư mục: $screenshotsDir" -ForegroundColor Green
}

$evidenceItems = @(
    [PSCustomObject]@{
        Label    = "01"
        FileName = "01-rabbitmq-running.png"
        Title    = "RabbitMQ chạy trên Docker"
        Location = "PowerShell hoặc Docker Desktop + Trình duyệt (http://localhost:15672)"
        Content  = "Hiển thị container 'edusubmit-rabbitmq' được khởi chạy và đang hoạt động trên Docker."
        Hint     = "docker run -d --name edusubmit-rabbitmq --rm -p 5672:5672 -p 15672:15672 rabbitmq:3-management"
    },
    [PSCustomObject]@{
        Label    = "02"
        FileName = "02-solution-structure.png"
        Title    = "Cấu trúc Solution gồm 3 project"
        Location = "PowerShell hoặc VS Code (Explorer)"
        Content  = "Hiển thị Solution 'TaskQueueDemo.slnx' và 3 project: Messaging.Contracts, MessageSender, TaskProcessor."
        Hint     = "Khởi tạo solution TaskQueueDemo.slnx và 3 project trong src/ hoặc mở cây thư mục VS Code"
    },
    [PSCustomObject]@{
        Label    = "03"
        FileName = "03-task-message.png"
        Title    = "Nội dung TaskMessage.cs"
        Location = "VS Code / Trình soạn thảo mã nguồn"
        Content  = "Hiển thị toàn bộ mã nguồn file src/Messaging.Contracts/TaskMessage.cs (QueueNames.TaskQueue = `"demo.task.queue`" và record TaskMessage)."
        Hint     = "Mở file src/Messaging.Contracts/TaskMessage.cs"
    },
    [PSCustomObject]@{
        Label    = "04"
        FileName = "04-build-success.png"
        Title    = "Kết quả Build thành công"
        Location = "PowerShell (tại C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo)"
        Content  = "Hiển thị lệnh 'dotnet build TaskQueueDemo.slnx' biên dịch thành công cả 3 project."
        Hint     = "dotnet build TaskQueueDemo.slnx"
    },
    [PSCustomObject]@{
        Label    = "05"
        FileName = "05-message-sender.png"
        Title    = "MessageSender gửi thông điệp"
        Location = "PowerShell (tại C:\Dự_án\EduSubmit_dtc245200198\Nguyễn Khánh Ly - dtc245200198\Bai6\TaskQueueDemo)"
        Content  = "Hiển thị lệnh chạy MessageSender và các dòng log đã gửi TASK-0001..TASK-0005 vào queue 'demo.task.queue'."
        Hint     = "dotnet run --project src/MessageSender -- 5 `"Cham bai`""
    },
    [PSCustomObject]@{
        Label    = "06"
        FileName = "06-queue-ready.png"
        Title    = "Queue có thông điệp Ready"
        Location = "RabbitMQ Management (http://localhost:15672 -> tab Queues and Streams)"
        Content  = "Hiển thị hàng đợi 'demo.task.queue' ở trạng thái running với thông điệp trong cột Ready (và Unacked nếu Worker đang xử lý)."
        Hint     = "Mở http://localhost:15672/#/queues sau khi gửi thông điệp"
    },
    [PSCustomObject]@{
        Label    = "07"
        FileName = "07-worker-service.png"
        Title    = "Mã nguồn Worker Service"
        Location = "VS Code / Trình soạn thảo mã nguồn"
        Content  = "Hiển thị mã nguồn cấu hình kết nối và Worker Service trong src/TaskProcessor/Program.cs."
        Hint     = "Mở src/TaskProcessor/Program.cs"
    },
    [PSCustomObject]@{
        Label    = "08"
        FileName = "08-consumer-running.png"
        Title    = "Consumer nhận thông điệp"
        Location = "VS Code / PowerShell"
        Content  = "Hiển thị lớp QueueWorker : BackgroundService và luồng gửi/nhận thông điệp từ hàng đợi."
        Hint     = "Mở src/TaskProcessor/QueueWorker.cs kèm terminal chạy ứng dụng"
    },
    [PSCustomObject]@{
        Label    = "09.1"
        FileName = "09.1-ack-nack.png"
        Title    = "Mã nguồn xử lý NACK (JSON lỗi)"
        Location = "VS Code / Trình soạn thảo mã nguồn"
        Content  = "Hiển thị đoạn mã catch (JsonException) và gọi BasicNackAsync(..., requeue: false) trong src/TaskProcessor/QueueWorker.cs."
        Hint     = "Mở src/TaskProcessor/QueueWorker.cs (dòng 69-88)"
    },
    [PSCustomObject]@{
        Label    = "09.2"
        FileName = "09.2-ack-nack.png"
        Title    = "Mã nguồn xử lý ACK sau khi hoàn thành"
        Location = "VS Code / Trình soạn thảo mã nguồn"
        Content  = "Hiển thị đoạn mã Task.Delay, BasicAckAsync(ea.DeliveryTag, multiple: false) và log ACK trong src/TaskProcessor/QueueWorker.cs."
        Hint     = "Mở src/TaskProcessor/QueueWorker.cs (dòng 95-114)"
    },
    [PSCustomObject]@{
        Label    = "10"
        FileName = "10-prefetch.png"
        Title    = "Cấu hình PrefetchCount"
        Location = "VS Code / Trình soạn thảo mã nguồn"
        Content  = "Hiển thị đọc cấu hình Worker:PrefetchCount và gọi channel.BasicQosAsync(...) trong src/TaskProcessor/QueueWorker.cs."
        Hint     = "Mở src/TaskProcessor/QueueWorker.cs (dòng 41-50)"
    },
    [PSCustomObject]@{
        Label    = "11"
        FileName = "11-worker-completed.png"
        Title    = "Worker xử lý công việc"
        Location = "PowerShell (cửa sổ chạy TaskProcessor và MessageSender)"
        Content  = "Hiển thị log TaskProcessor nhận và xử lý công việc kèm xác nhận ACK ('[W1] Nhan ...' và '[W1] Xong ... -> ACK')."
        Hint     = "Chạy song song TaskProcessor và MessageSender"
    },
    [PSCustomObject]@{
        Label    = "12"
        FileName = "12-queue-empty.png"
        Title    = "Queue đã xử lý hết thông điệp"
        Location = "RabbitMQ Management (http://localhost:15672 -> tab Queues and Streams)"
        Content  = "Hiển thị hàng đợi 'demo.task.queue' với Ready = 0, Unacked = 0, Total = 0 sau khi Worker xử lý xong toàn bộ thông điệp."
        Hint     = "Làm mới trang http://localhost:15672/#/queues sau khi Worker hoàn tất"
    }
)

$existingList = @()
$missingList = @()
$emptyFiles = @()

foreach ($item in $evidenceItems) {
    $filePath = Join-Path $screenshotsDir $item.FileName
    if (Test-Path -LiteralPath $filePath -PathType Leaf) {
        $fileInfo = Get-Item -LiteralPath $filePath
        if ($fileInfo.Length -gt 0) {
            $existingList += [PSCustomObject]@{
                Item     = $item
                FileInfo = $fileInfo
            }
        }
        else {
            $emptyFiles += $filePath
            $missingList += $item
        }
    }
    else {
        $missingList += $item
    }
}

Write-Host ""
Write-Host "================================================================================" -ForegroundColor Cyan
Write-Host " KIỂM TRA ẢNH MINH CHỨNG - BÀI 6: TASKQUEUEDEMO" -ForegroundColor Cyan
Write-Host " Thư mục ảnh: $screenshotsDir" -ForegroundColor Gray
Write-Host "================================================================================" -ForegroundColor Cyan
Write-Host (" Tổng số ảnh yêu cầu : {0}" -f $evidenceItems.Count)
Write-Host (" Đã có ảnh hợp lệ    : {0}" -f $existingList.Count) -ForegroundColor Green
Write-Host (" Còn thiếu           : {0}" -f $missingList.Count) -ForegroundColor Yellow

if ($emptyFiles.Count -gt 0) {
    Write-Host ""
    Write-Host "[CẢNH BÁO] Phát hiện file ảnh 0 byte (không hợp lệ, cần chụp lại):" -ForegroundColor Red
    foreach ($ef in $emptyFiles) {
        Write-Host "  - $ef" -ForegroundColor Red
    }
}

Write-Host ""
Write-Host "--- [1] DANH SÁCH ẢNH ĐÃ CÓ ($($existingList.Count)/$($evidenceItems.Count)) ---" -ForegroundColor Green
if ($existingList.Count -eq 0) {
    Write-Host "  (Chưa có ảnh minh chứng nào trong thư mục screenshots/)" -ForegroundColor DarkGray
}
else {
    foreach ($entry in $existingList) {
        $sizeKb = [Math]::Round($entry.FileInfo.Length / 1KB, 2)
        $tag = ("[{0}]" -f $entry.Item.Label)
        Write-Host ("  [ĐÃ CÓ] {0,-6} {1,-26} | {2} ({3} KB)" -f $tag, $entry.Item.FileName, $entry.Item.Title, $sizeKb) -ForegroundColor Green
    }
}

Write-Host ""
Write-Host "--- [2] DANH SÁCH ẢNH CÒN THIẾU ($($missingList.Count)/$($evidenceItems.Count)) ---" -ForegroundColor Yellow
if ($missingList.Count -eq 0) {
    Write-Host "  Tất cả $($evidenceItems.Count) ảnh minh chứng đã đầy đủ!" -ForegroundColor Green
}
else {
    foreach ($item in $missingList) {
        $targetPath = Join-Path $screenshotsDir $item.FileName
        Write-Host ""
        Write-Host ("  [{0}] {1} - {2}" -f $item.Label, $item.FileName, $item.Title) -ForegroundColor Yellow
        Write-Host ("       Vị trí chụp   : {0}" -f $item.Location)
        Write-Host ("       Nội dung chụp : {0}" -f $item.Content)
        Write-Host ("       Gợi ý thao tác: {0}" -f $item.Hint)
        Write-Host ("       Lưu tại       : {0}" -f $targetPath) -ForegroundColor Gray
    }
}

Write-Host ""
Write-Host "================================================================================" -ForegroundColor Cyan
Write-Host " HƯỚNG DẪN CHỤP ẢNH MÀN HÌNH BẰNG WINDOWS + SHIFT + S" -ForegroundColor Cyan
Write-Host "================================================================================" -ForegroundColor Cyan
Write-Host "  1. Mở cửa sổ cần chụp (PowerShell, VS Code, hoặc trình duyệt RabbitMQ UI)."
Write-Host "  2. Nhấn tổ hợp phím: Windows + Shift + S."
Write-Host "  3. Chọn vùng cần chụp (Rectangular / Window) sao cho rõ chữ, rõ thông số."
Write-Host "  4. Nhấn vào thông báo Snipping Tool (hoặc mở ứng dụng Snipping Tool) -> Ctrl + S."
Write-Host "  5. Lưu đúng định dạng .png và đúng tên file vào thư mục:"
Write-Host "     $screenshotsDir" -ForegroundColor White
Write-Host "  6. Lưu ý: Script này KHÔNG tạo ảnh giả và KHÔNG ghi đè các ảnh đã có."
Write-Host "  7. Sau khi chụp xong, chạy lại .\CaptureEvidence.ps1 để kiểm tra tiến độ."
Write-Host ""
