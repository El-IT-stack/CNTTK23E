param(
    [ValidateSet('All', 'Calc', 'Edu', 'Tail', 'Test', 'Direct', 'CalcServer')]
    [string]$Section = 'All'
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$outputDir = Join-Path $root 'anh'
$tempDir = Join-Path $root 'tmp-capture-bai5'
$script:activeWindows = @()

New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
New-Item -ItemType Directory -Force -Path $tempDir | Out-Null

Add-Type -AssemblyName System.Drawing
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;

public static class Bai5WindowCaptureNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);
}
"@

function Start-RealPowerShellWindow {
    param(
        [string]$Title,
        [string]$Command,
        [int]$Columns = 132,
        [int]$Lines = 40
    )

    $stateFile = Join-Path $tempDir (([Guid]::NewGuid().ToString('N')) + '.state')
    $bootstrap = @'
Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class Bai5NativeConsole {
    [DllImport("kernel32.dll")]
    public static extern IntPtr GetConsoleWindow();
}
"@
$Host.UI.RawUI.WindowTitle = "__TITLE__"
mode con: cols=__COLUMNS__ lines=__LINES__
Set-Location -LiteralPath "__ROOT__"
("{0}|{1}" -f $PID, [Bai5NativeConsole]::GetConsoleWindow().ToInt64()) | Set-Content -LiteralPath "__STATE__"
Clear-Host
'@

    $bootstrap = $bootstrap.Replace('__TITLE__', $Title.Replace('"', "'"))
    $bootstrap = $bootstrap.Replace('__COLUMNS__', [string]$Columns)
    $bootstrap = $bootstrap.Replace('__LINES__', [string]$Lines)
    $bootstrap = $bootstrap.Replace('__ROOT__', $root.Replace('"', '""'))
    $bootstrap = $bootstrap.Replace('__STATE__', $stateFile.Replace('"', '""'))
    $scriptText = $bootstrap + "`r`n" + $Command + "`r`nWrite-Host ''`r`nWrite-Host '[Lenh da chay xong]' -ForegroundColor DarkGray"
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($scriptText))

    $hostProcess = Start-Process "$env:SystemRoot\System32\conhost.exe" `
        -ArgumentList 'powershell.exe', '-NoLogo', '-NoProfile', '-NoExit', '-EncodedCommand', $encoded `
        -WindowStyle Normal -PassThru

    $deadline = [DateTime]::UtcNow.AddSeconds(15)
    while (-not (Test-Path -LiteralPath $stateFile)) {
        if ([DateTime]::UtcNow -ge $deadline) {
            Stop-Process -Id $hostProcess.Id -ErrorAction SilentlyContinue
            throw "Khong lay duoc handle cua cua so: $Title"
        }
        Start-Sleep -Milliseconds 100
    }

    $parts = (Get-Content -LiteralPath $stateFile -Raw).Trim().Split('|')
    $window = [pscustomobject]@{
        Title = $Title
        HostPid = $hostProcess.Id
        ConsolePid = [int]$parts[0]
        Handle = [IntPtr][long]$parts[1]
        StateFile = $stateFile
    }
    $script:activeWindows += $window
    return $window
}

function Save-RealWindowPng {
    param(
        $Window,
        [string]$FileName
    )

    $rect = New-Object Bai5WindowCaptureNative+RECT
    if (-not [Bai5WindowCaptureNative]::GetWindowRect($Window.Handle, [ref]$rect)) {
        throw "Khong doc duoc kich thuoc cua so: $($Window.Title)"
    }

    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    $bitmap = New-Object System.Drawing.Bitmap $width, $height
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    $hdc = $graphics.GetHdc()
    try {
        if (-not [Bai5WindowCaptureNative]::PrintWindow($Window.Handle, $hdc, 2)) {
            throw "PrintWindow that bai: $($Window.Title)"
        }
    }
    finally {
        $graphics.ReleaseHdc($hdc)
        $graphics.Dispose()
    }

    $path = Join-Path $outputDir $FileName
    $bitmap.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    $bitmap.Dispose()
    Write-Host "Da chup $FileName ($width x $height)" -ForegroundColor Green
}

function Stop-RealPowerShellWindow {
    param($Window)

    if ($null -eq $Window) {
        return
    }

    & taskkill.exe /PID $Window.ConsolePid /T /F 2>$null | Out-Null
    Stop-Process -Id $Window.HostPid -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $Window.StateFile -Force -ErrorAction SilentlyContinue
    $script:activeWindows = @($script:activeWindows | Where-Object { $_.ConsolePid -ne $Window.ConsolePid })
}

function Capture-CompletedCommand {
    param(
        [string]$Title,
        [string]$Command,
        [string]$FileName,
        [int]$WaitSeconds = 5,
        [int]$Lines = 40
    )

    $window = Start-RealPowerShellWindow -Title $Title -Command $Command -Lines $Lines
    try {
        Start-Sleep -Seconds $WaitSeconds
        Save-RealWindowPng -Window $window -FileName $FileName
    }
    finally {
        Stop-RealPowerShellWindow $window
    }
}

try {
    if ($Section -in @('All', 'Calc')) {
    Capture-CompletedCommand `
        -Title 'Bai5 - CalcGrpc build' `
        -Command 'Write-Host "LENH THAT: dotnet build CalcGrpc/CalcGrpc.slnx --tl:off" -ForegroundColor Cyan; dotnet build "CalcGrpc/CalcGrpc.slnx" --tl:off' `
        -FileName 'calc-build.png' -WaitSeconds 5

    $calcServer = Start-RealPowerShellWindow `
        -Title 'Bai5 - CalcGrpcService 5200' `
        -Command 'Write-Host "MAY CHU THAT - http://localhost:5200" -ForegroundColor Cyan; dotnet run --project "CalcGrpc/src/CalcGrpcService/CalcGrpcService.csproj" --no-build'
    Start-Sleep -Seconds 3

    Capture-CompletedCommand `
        -Title 'Bai5 - Calc unary va loi' `
        -Command 'Write-Host "CLIENT THAT - BON PHEP TINH VA MA LOI" -ForegroundColor Cyan; dotnet run --project "CalcGrpc/src/CalcGrpcClient/CalcGrpcClient.csproj" --no-build -- http://localhost:5200 | Select-String -Pattern "Add\(","Subtract\(","Multiply\(","Divide\(","deadline qua","Add bi huy","Bang 10"' `
        -FileName 'calc-unary-errors.png' -WaitSeconds 6

    Start-Sleep -Seconds 1
    Save-RealWindowPng -Window $calcServer -FileName 'calc-server.png'

    Capture-CompletedCommand `
        -Title 'Bai5 - Calc streaming bang 7' `
        -Command 'Write-Host "SERVER STREAMING THAT - BANG 7" -ForegroundColor Cyan; dotnet run --project "CalcGrpc/src/CalcGrpcClient/CalcGrpcClient.csproj" --no-build -- http://localhost:5200 | Select-String -Pattern "Server streaming","7 x"' `
        -FileName 'calc-streaming.png' -WaitSeconds 6

    Capture-CompletedCommand `
        -Title 'Bai5 - Calc stream deadline' `
        -Command 'Write-Host "STREAMING DEADLINE THAT - 700 MS" -ForegroundColor Cyan; dotnet run --project "CalcGrpc/src/CalcGrpcClient/CalcGrpcClient.csproj" --no-build -- http://localhost:5200 | Select-String -Pattern "Luong co deadline","9 x","DeadlineExceeded sau"' `
        -FileName 'calc-stream-deadline.png' -WaitSeconds 6

    Capture-CompletedCommand `
        -Title 'Bai5 - Calc Sqrt' `
        -Command 'Write-Host "SQRT THAT" -ForegroundColor Cyan; dotnet run --project "CalcGrpc/src/CalcGrpcClient/CalcGrpcClient.csproj" --no-build -- http://localhost:5200 | Select-String -Pattern "Sqrt\("' `
        -FileName 'calc-sqrt.png' -WaitSeconds 6

    Stop-RealPowerShellWindow $calcServer
    }

    if ($Section -in @('All', 'Edu')) {
    Capture-CompletedCommand `
        -Title 'Bai5 - EduSubmit build' `
        -Command 'Write-Host "LENH THAT: dotnet build GrpcSubmissionSystem" -ForegroundColor Cyan; dotnet build "GrpcSubmissionSystem/GrpcSubmissionSystem.slnx" --tl:off' `
        -FileName 'edu-build.png' -WaitSeconds 6

    $gradingServer = Start-RealPowerShellWindow `
        -Title 'Bai5 - Grading gRPC 5101' `
        -Command 'Write-Host "GRADING SERVER THAT - http://localhost:5101" -ForegroundColor Cyan; dotnet run --project "GrpcSubmissionSystem/src/Grading.GrpcService/Grading.GrpcService.csproj" --no-build'
    Start-Sleep -Seconds 2
    $apiServer = Start-RealPowerShellWindow `
        -Title 'Bai5 - Submission API 5000' `
        -Command 'Write-Host "REST API THAT - http://localhost:5000" -ForegroundColor Cyan; dotnet run --project "GrpcSubmissionSystem/src/Submission.GrpcApi/Submission.GrpcApi.csproj" --no-build'
    Start-Sleep -Seconds 3

    Capture-CompletedCommand `
        -Title 'Bai5 - REST goi gRPC' `
        -Command '$body = ''{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}''; Write-Host "POST THAT: /api/submissions" -ForegroundColor Cyan; Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType "application/json" -Body $body | Format-List' `
        -FileName 'edu-rest-grpc.png' -WaitSeconds 4

    Start-Sleep -Seconds 1
    Save-RealWindowPng -Window $gradingServer -FileName 'edu-grading-server.png'
    Save-RealWindowPng -Window $apiServer -FileName 'edu-submission-api.png'

    Capture-CompletedCommand `
        -Title 'Bai5 - gRPC truc tiep, byte va history' `
        -Command 'Write-Host "CLIENT gRPC THAT - BYTE + BT1" -ForegroundColor Cyan; dotnet run --project "GrpcSubmissionSystem/src/Submission.GrpcClient/Submission.GrpcClient.csproj" --no-build -- http://localhost:5101' `
        -FileName 'edu-direct-grpc.png' -WaitSeconds 5 -Lines 42

    $requestsCommand = @'
Write-Host "CHAY THAT CAC CA TRONG requests.http" -ForegroundColor Cyan
$ok = '{"assignmentId":1,"studentId":"REQ01","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
$short = '{"assignmentId":1,"studentId":"REQ02","answerText":"ok"}'
$missing = '{"assignmentId":1,"studentId":"REQ03"}'
$r1 = Invoke-RestMethod -Method Get -Uri http://localhost:5000/
$r2 = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $ok
$r3 = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $short
$r4 = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $missing
$s400 = curl.exe -s -o NUL -w "%{http_code}" -X POST http://localhost:5000/api/submissions -H "Content-Type: application/json" --data-raw "{bad json"
$s415 = curl.exe -s -o NUL -w "%{http_code}" -X POST http://localhost:5000/api/submissions --data-raw "{}"
$s405 = curl.exe -s -o NUL -w "%{http_code}" http://localhost:5000/api/submissions
Write-Host "1 GET /                    : 200 - $r1"
Write-Host "2 POST hop le              : 200 - score $($r2.score), $($r2.grader)"
Write-Host "3 POST cau ngan            : 200 - score $($r3.score)"
Write-Host "4 POST thieu answerText    : 200 - score $($r4.score), khong 500"
Write-Host "5 POST JSON hong           : $s400"
Write-Host "6 POST thieu Content-Type  : $s415"
Write-Host "7 GET /api/submissions     : $s405"
'@
    Capture-CompletedCommand `
        -Title 'Bai5 - requests.http' `
        -Command $requestsCommand `
        -FileName 'edu-requests-http.png' -WaitSeconds 5

    Stop-RealPowerShellWindow $gradingServer
    Start-Sleep -Milliseconds 500

    $error503Command = @'
Write-Host "GRADING DA TAT - GUI REST THAT" -ForegroundColor Cyan
$body = '{"assignmentId":4,"studentId":"SV007","answerText":"Kiem tra dich vu cham bai khong san sang."}'
try {
    Invoke-WebRequest -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $body -UseBasicParsing -ErrorAction Stop
}
catch {
    Write-Host ("HTTP status: " + [int]$_.Exception.Response.StatusCode) -ForegroundColor Yellow
    $reader = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream())
    Write-Host ($reader.ReadToEnd())
}
'@
    Capture-CompletedCommand `
        -Title 'Bai5 - Grading tat tra 503' `
        -Command $error503Command `
        -FileName 'edu-error-503.png' -WaitSeconds 5

    Stop-RealPowerShellWindow $apiServer

    Capture-CompletedCommand `
        -Title 'Bai5 - Kiem thu bo sung' `
        -Command 'Write-Host "BO KIEM THU THAT" -ForegroundColor Cyan; powershell -NoProfile -ExecutionPolicy Bypass -File ".\KiemThuBoSung.ps1"' `
        -FileName 'bai5-kiem-thu.png' -WaitSeconds 18 -Lines 44
    }

    if ($Section -eq 'Tail') {
        $gradingServer = Start-RealPowerShellWindow `
            -Title 'Bai5 - Grading gRPC 5101' `
            -Command 'Write-Host "GRADING SERVER THAT - http://localhost:5101" -ForegroundColor Cyan; dotnet run --project "GrpcSubmissionSystem/src/Grading.GrpcService/Grading.GrpcService.csproj" --no-build'
        Start-Sleep -Seconds 2
        $apiServer = Start-RealPowerShellWindow `
            -Title 'Bai5 - Submission API 5000' `
            -Command 'Write-Host "REST API THAT - http://localhost:5000" -ForegroundColor Cyan; dotnet run --project "GrpcSubmissionSystem/src/Submission.GrpcApi/Submission.GrpcApi.csproj" --no-build'
        Start-Sleep -Seconds 3

        $tailRequestsCommand = @'
Write-Host "CHAY THAT CAC CA TRONG requests.http" -ForegroundColor Cyan
$ok = '{"assignmentId":1,"studentId":"REQ01","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
$short = '{"assignmentId":1,"studentId":"REQ02","answerText":"ok"}'
$missing = '{"assignmentId":1,"studentId":"REQ03"}'
$r1 = Invoke-RestMethod -Method Get -Uri http://localhost:5000/
$r2 = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $ok
$r3 = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $short
$r4 = Invoke-RestMethod -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $missing
$s400 = curl.exe -s -o NUL -w "%{http_code}" -X POST http://localhost:5000/api/submissions -H "Content-Type: application/json" --data-raw "{bad json"
$s415 = curl.exe -s -o NUL -w "%{http_code}" -X POST http://localhost:5000/api/submissions --data-raw "{}"
$s405 = curl.exe -s -o NUL -w "%{http_code}" http://localhost:5000/api/submissions
Write-Host "1 GET /                    : 200 - $r1"
Write-Host "2 POST hop le              : 200 - score $($r2.score), $($r2.grader)"
Write-Host "3 POST cau ngan            : 200 - score $($r3.score)"
Write-Host "4 POST thieu answerText    : 200 - score $($r4.score), khong 500"
Write-Host "5 POST JSON hong           : $s400"
Write-Host "6 POST thieu Content-Type  : $s415"
Write-Host "7 GET /api/submissions     : $s405"
'@
        Capture-CompletedCommand `
            -Title 'Bai5 - requests.http' `
            -Command $tailRequestsCommand `
            -FileName 'edu-requests-http.png' -WaitSeconds 5

        Stop-RealPowerShellWindow $gradingServer
        Start-Sleep -Milliseconds 500

        $tail503Command = @'
Write-Host "GRADING DA TAT - GUI REST THAT" -ForegroundColor Cyan
$body = '{"assignmentId":4,"studentId":"SV007","answerText":"Kiem tra dich vu cham bai khong san sang."}'
try {
    Invoke-WebRequest -Method Post -Uri http://localhost:5000/api/submissions -ContentType 'application/json' -Body $body -UseBasicParsing -ErrorAction Stop
}
catch {
    Write-Host ("HTTP status: " + [int]$_.Exception.Response.StatusCode) -ForegroundColor Yellow
    $reader = New-Object System.IO.StreamReader($_.Exception.Response.GetResponseStream())
    Write-Host ($reader.ReadToEnd())
}
'@
        Capture-CompletedCommand `
            -Title 'Bai5 - Grading tat tra 503' `
            -Command $tail503Command `
            -FileName 'edu-error-503.png' -WaitSeconds 5

        Stop-RealPowerShellWindow $apiServer

        Capture-CompletedCommand `
            -Title 'Bai5 - Kiem thu bo sung' `
            -Command 'Write-Host "BO KIEM THU THAT" -ForegroundColor Cyan; powershell -NoProfile -ExecutionPolicy Bypass -File ".\KiemThuBoSung.ps1"' `
            -FileName 'bai5-kiem-thu.png' -WaitSeconds 18 -Lines 44
    }

    if ($Section -eq 'Test') {
        Capture-CompletedCommand `
            -Title 'Bai5 - Kiem thu bo sung' `
            -Command 'Write-Host "BO KIEM THU THAT" -ForegroundColor Cyan; powershell -NoProfile -ExecutionPolicy Bypass -File ".\KiemThuBoSung.ps1"' `
            -FileName 'bai5-kiem-thu.png' -WaitSeconds 18 -Lines 44
    }

    if ($Section -eq 'Direct') {
        $freshGradingServer = Start-RealPowerShellWindow `
            -Title 'Bai5 - Grading gRPC 5101' `
            -Command 'Write-Host "GRADING SERVER THAT - http://localhost:5101" -ForegroundColor Cyan; dotnet run --project "GrpcSubmissionSystem/src/Grading.GrpcService/Grading.GrpcService.csproj" --no-build'
        Start-Sleep -Seconds 3
        Capture-CompletedCommand `
            -Title 'Bai5 - gRPC truc tiep, byte va history' `
            -Command 'Write-Host "CLIENT gRPC THAT - BYTE + BT1" -ForegroundColor Cyan; dotnet run --project "GrpcSubmissionSystem/src/Submission.GrpcClient/Submission.GrpcClient.csproj" --no-build -- http://localhost:5101' `
            -FileName 'edu-direct-grpc.png' -WaitSeconds 5 -Lines 42
    }

    if ($Section -eq 'CalcServer') {
        $cleanCalcServer = Start-RealPowerShellWindow `
            -Title 'Bai5 - CalcGrpcService 5200' `
            -Command 'Write-Host "MAY CHU THAT - http://localhost:5200" -ForegroundColor Cyan; dotnet run --project "CalcGrpc/src/CalcGrpcService/CalcGrpcService.csproj" --no-build 2>&1 | Select-String -Pattern "Now listening","\[Server\] da gui"'
        Start-Sleep -Seconds 3
        & dotnet run --project (Join-Path $root 'CalcGrpc\src\CalcGrpcClient\CalcGrpcClient.csproj') --no-build -- http://localhost:5200 2>&1 | Out-Null
        Start-Sleep -Seconds 1
        Save-RealWindowPng -Window $cleanCalcServer -FileName 'calc-server.png'
    }
}
catch {
    Write-Host ("CAPTURE ERROR: " + $_.Exception.Message) -ForegroundColor Red
    Write-Host $_.ScriptStackTrace -ForegroundColor DarkRed
    throw
}
finally {
    foreach ($window in @($script:activeWindows)) {
        Stop-RealPowerShellWindow $window
    }
    Get-ChildItem -LiteralPath $tempDir -File -ErrorAction SilentlyContinue | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName -Force -ErrorAction SilentlyContinue
    }
    Remove-Item -LiteralPath $tempDir -Force -ErrorAction SilentlyContinue
}

Write-Host "Hoan thanh anh minh chung tai: $outputDir" -ForegroundColor Green
