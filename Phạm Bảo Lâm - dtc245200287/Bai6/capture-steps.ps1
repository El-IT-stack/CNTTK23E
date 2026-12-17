[CmdletBinding()]
param(
    [switch]$SkipDockerStart,
    [switch]$NoScreenshots
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$evidence = Join-Path $root "anh"
New-Item -ItemType Directory -Force -Path $evidence | Out-Null
$script:processes = [System.Collections.Generic.List[object]]::new()
@(
    "buoc1-rabbitmq-ready.txt", "buoc2-build.txt", "runtime-skipped.txt", "capture.txt"
) | ForEach-Object {
    Set-Content -Path (Join-Path $evidence $_) -Value "Run started: $(Get-Date -Format o)" -Encoding utf8
}
@(
    "taskqueue-sender-worker.txt", "edusubmit-api.txt", "edusubmit-api-tests.txt",
    "edusubmit-202-ready.txt", "edusubmit-worker-cham.txt",
    "edusubmit-worker-crash.txt", "edusubmit-giao-lai-bt3.txt",
    "edusubmit-3-worker-bt2.txt", "worker-W1.txt", "worker-W2.txt", "worker-W3.txt"
) | ForEach-Object {
    Remove-Item -LiteralPath (Join-Path $evidence $_) -ErrorAction SilentlyContinue
}

function Write-Evidence {
    param([string]$FileName, [string]$Text)
    $path = Join-Path $evidence $FileName
    Add-Content -Path $path -Value $Text -Encoding utf8
    Write-Host $Text
}

function Capture-Screen {
    param([string]$FileName)
    if ($NoScreenshots) {
        Write-Evidence "capture.txt" "Screenshot skipped by -NoScreenshots: $FileName"
        return
    }

    try {
        Add-Type -AssemblyName System.Drawing
        Add-Type -AssemblyName System.Windows.Forms
        $bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
        $bitmap = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
        $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
        try {
            $graphics.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $bitmap.Size)
            $bitmap.Save((Join-Path $evidence $FileName), [System.Drawing.Imaging.ImageFormat]::Png)
            Write-Evidence "capture.txt" "Screenshot saved: $FileName"
        }
        finally {
            $graphics.Dispose()
            $bitmap.Dispose()
        }
    }
    catch {
        Write-Evidence "capture.txt" "Screenshot not available for ${FileName}: $($_.Exception.Message)"
    }
}

function Test-TcpPort {
    param([int]$Port)
    $client = [System.Net.Sockets.TcpClient]::new()
    try {
        $client.Connect("localhost", $Port)
        return $true
    }
    catch {
        return $false
    }
    finally {
        $client.Dispose()
    }
}

function Get-QueueMetrics {
    param([string]$QueueName)
    $token = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes("guest:guest"))
    $encodedQueue = [Uri]::EscapeDataString($QueueName)
    $uri = "http://localhost:15672/api/queues/%2F/$encodedQueue"
    Invoke-RestMethod -Uri $uri -Headers @{ Authorization = "Basic $token" }
}

function Invoke-DotNet {
    param([string[]]$Arguments, [string]$LogName)
    $output = & dotnet @Arguments 2>&1
    (Out-String -InputObject $output).TrimEnd() |
        Add-Content -Path (Join-Path $evidence $LogName) -Encoding utf8
    $output | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) {
        throw "dotnet $($Arguments -join ' ') failed with exit code $LASTEXITCODE."
    }
}

function Start-ManagedApp {
    param(
        [string]$DllPath,
        [string[]]$Arguments = @(),
        [hashtable]$Environment = @{},
        [string]$LogPrefix
    )

    $startInfo = [System.Diagnostics.ProcessStartInfo]::new("dotnet")
    $startInfo.WorkingDirectory = Split-Path -Parent $DllPath
    $startInfo.UseShellExecute = $false
    $startInfo.RedirectStandardOutput = $true
    $startInfo.RedirectStandardError = $true
    $startInfo.ArgumentList.Add($DllPath)
    foreach ($argument in $Arguments) {
        $startInfo.ArgumentList.Add($argument)
    }
    foreach ($key in $Environment.Keys) {
        $startInfo.Environment[$key] = [string]$Environment[$key]
    }

    $process = [System.Diagnostics.Process]::Start($startInfo)
    $entry = [pscustomobject]@{
        Process = $process
        Prefix = $LogPrefix
        Stdout = $process.StandardOutput.ReadToEndAsync()
        Stderr = $process.StandardError.ReadToEndAsync()
    }
    $script:processes.Add($entry)
    return $entry
}

function Stop-ManagedApp {
    param($Entry, [switch]$Force)
    if (-not $Entry.Process.HasExited) {
        if ($Force) {
            Stop-Process -Id $Entry.Process.Id -Force
        }
        else {
            Stop-Process -Id $Entry.Process.Id
        }
        $Entry.Process.WaitForExit()
    }

    $stdout = $Entry.Stdout.GetAwaiter().GetResult()
    $stderr = $Entry.Stderr.GetAwaiter().GetResult()
    $logPath = Join-Path $evidence "$($Entry.Prefix).txt"
    if ($stdout) { Add-Content -Path $logPath -Value $stdout -Encoding utf8 }
    if ($stderr) { Add-Content -Path $logPath -Value $stderr -Encoding utf8 }
}

function Wait-ForHttp {
    param([string]$Url, [int]$TimeoutSeconds = 30)
    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        try {
            return Invoke-RestMethod -Uri $Url -TimeoutSec 2
        }
        catch {
            Start-Sleep -Milliseconds 500
        }
    }
    throw "Timed out waiting for $Url"
}

function Send-Submission {
    param([string]$Answer, [int]$Priority = 1)
    $body = @{
        assignmentId = 6
        studentId = "dtc245200287"
        answerText = $Answer
        priority = $Priority
    } | ConvertTo-Json -Compress
    Invoke-RestMethod -Method Post -Uri "http://localhost:5000/api/submissions" `
        -ContentType "application/json" -Body $body
}

try {
    $rabbitReady = (Test-TcpPort 5672) -and (Test-TcpPort 15672)
    if (-not $rabbitReady -and -not $SkipDockerStart -and (Get-Command docker -ErrorAction SilentlyContinue)) {
        try {
            & docker info *> $null
            if ($LASTEXITCODE -eq 0) {
                & docker run --name edusubmit-rabbitmq --rm -d -p 5672:5672 -p 15672:15672 rabbitmq:3-management
                if ($LASTEXITCODE -ne 0) {
                    throw "Docker could not start rabbitmq:3-management."
                }
                for ($attempt = 0; $attempt -lt 60; $attempt++) {
                    if ((Test-TcpPort 5672) -and (Test-TcpPort 15672)) {
                        $rabbitReady = $true
                        break
                    }
                    Start-Sleep -Seconds 1
                }
            }
        }
        catch {
            Write-Evidence "buoc1-rabbitmq-ready.txt" "Docker/RabbitMQ start failed: $($_.Exception.Message)"
        }
    }

    if ($rabbitReady) {
        try {
            $management = Invoke-RestMethod -Uri "http://localhost:15672/api/overview" `
                -Headers @{ Authorization = "Basic $([Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes('guest:guest')))" }
            Write-Evidence "buoc1-rabbitmq-ready.txt" "RabbitMQ reachable; version=$($management.rabbitmq_version); AMQP=5672; Management=15672"
        }
        catch {
            Write-Evidence "buoc1-rabbitmq-ready.txt" "AMQP/Management ports are open but Management API check failed: $($_.Exception.Message)"
        }
    }
    else {
        Write-Evidence "buoc1-rabbitmq-ready.txt" "RabbitMQ is unavailable on localhost:5672/15672; runtime checks will be skipped."
    }
    Capture-Screen "buoc1-rabbitmq-ready.png"

    Set-Location $root
    Invoke-DotNet @("build", ".\TaskQueueDemo\TaskQueueDemo.slnx") "buoc2-build.txt"
    Invoke-DotNet @("build", ".\AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx") "buoc2-build.txt"
    Capture-Screen "buoc2-build.png"

    if (-not $rabbitReady) {
        Write-Evidence "runtime-skipped.txt" "Builds completed. Start RabbitMQ and run this script again to execute message/API scenarios."
        return
    }

    $taskQueue = "demo.task.queue"
    $taskWorkerDll = Join-Path $root "TaskQueueDemo\src\TaskProcessor\bin\Debug\net10.0\TaskProcessor.dll"
    $senderDll = Join-Path $root "TaskQueueDemo\src\MessageSender\bin\Debug\net10.0\MessageSender.dll"
    try {
        $taskBaseline = (Get-QueueMetrics $taskQueue).messages_ready
    }
    catch {
        $taskBaseline = 0
    }
    $senderOutput = & dotnet $senderDll --priority 3 2>&1
    $senderOutput | Out-String | Add-Content -Path (Join-Path $evidence "taskqueue-sender-worker.txt") -Encoding utf8
    $taskReady = Get-QueueMetrics $taskQueue
    Add-Content -Path (Join-Path $evidence "taskqueue-sender-worker.txt") `
        -Value "Before worker: Ready=$($taskReady.messages_ready) (new messages=$($taskReady.messages_ready - $taskBaseline)); Unacked=$($taskReady.messages_unacknowledged)" -Encoding utf8
    Capture-Screen "taskqueue-sender-worker.png"

    $taskWorker = Start-ManagedApp $taskWorkerDll -LogPrefix "taskqueue-sender-worker"
    Start-Sleep -Seconds 2
    foreach ($senderArguments in @(@("tam-thoi"), @("hong"))) {
        $senderOutput = & dotnet $senderDll @senderArguments 2>&1
        $senderOutput | Out-String | Add-Content -Path (Join-Path $evidence "taskqueue-sender-worker.txt") -Encoding utf8
    }
    Start-Sleep -Seconds 15
    Stop-ManagedApp $taskWorker
    if (Test-TcpPort 15672) {
        $metrics = Get-QueueMetrics $taskQueue
        Add-Content -Path (Join-Path $evidence "taskqueue-sender-worker.txt") `
            -Value "Final $taskQueue Ready=$($metrics.messages_ready), Unacked=$($metrics.messages_unacknowledged)" -Encoding utf8
    }
    Capture-Screen "taskqueue-sender-worker.png"

    $apiDll = Join-Path $root "AsyncQueueSubmissionSystem\src\Submission.Api\bin\Debug\net10.0\Submission.Api.dll"
    $api = Start-ManagedApp $apiDll -Arguments @("--urls", "http://localhost:5000") -LogPrefix "edusubmit-api"
    try {
        $null = Wait-ForHttp "http://localhost:5000/"
        $first = Send-Submission "First valid answer, long enough to cross the short-answer threshold." 1
        $baseline = (Get-QueueMetrics "edusubmit.grading.jobs").messages_ready
        $second = Send-Submission "Priority three answer." 3
        $afterSubmissions = Get-QueueMetrics "edusubmit.grading.jobs"
        $status = Invoke-RestMethod "http://localhost:5000/api/submissions/$($first.submissionId)"
        $rootResponse = Invoke-RestMethod "http://localhost:5000/"
        $report = @(
            "GET / => $($rootResponse.service)"
            "POST valid => 202, id=$($first.submissionId), status=$($first.status)"
            "POST priority=3 => 202, id=$($second.submissionId)"
            "GET /api/submissions/$($first.submissionId) => $($status.status)"
            "Worker stopped: ready before=$baseline, ready after=$($afterSubmissions.messages_ready)"
        )
        $report | Add-Content -Path (Join-Path $evidence "edusubmit-202-ready.txt") -Encoding utf8
        Capture-Screen "edusubmit-202-ready.png"

        foreach ($testCase in @(
            @{ Name = "priority=9"; Body = '{"assignmentId":6,"studentId":"s1","answerText":"bad priority","priority":9}' },
            @{ Name = "missing answerText"; Body = '{"assignmentId":6,"studentId":"s1"}' },
            @{ Name = "malformed JSON"; Body = '{"assignmentId":6,"studentId":"s1","answerText":' }
        )) {
            try {
                $response = Invoke-WebRequest -Method Post -Uri "http://localhost:5000/api/submissions" `
                    -ContentType "application/json" -Body $testCase.Body -SkipHttpErrorCheck
                $code = [int]$response.StatusCode
            }
            catch {
                $code = [int]$_.Exception.Response.StatusCode
            }
            Add-Content -Path (Join-Path $evidence "edusubmit-api-tests.txt") `
                -Value "$($testCase.Name) => HTTP $code" -Encoding utf8
        }
        try {
            $missing = Invoke-WebRequest -Uri "http://localhost:5000/api/submissions/9999" -SkipHttpErrorCheck
            $missingCode = [int]$missing.StatusCode
        }
        catch {
            $missingCode = [int]$_.Exception.Response.StatusCode
        }
        Add-Content -Path (Join-Path $evidence "edusubmit-api-tests.txt") -Value "GET 9999 => HTTP $missingCode" -Encoding utf8

        $workerDll = Join-Path $root "AsyncQueueSubmissionSystem\src\Grading.Worker\bin\Debug\net10.0\Grading.Worker.dll"
        $gradingWorker = Start-ManagedApp $workerDll `
            -Environment @{ WORKER_NAME = "W1"; GRADING_DELAY_SECONDS = "1" } `
            -LogPrefix "edusubmit-worker-cham"
        Start-Sleep -Seconds 4
        Stop-ManagedApp $gradingWorker
        Capture-Screen "edusubmit-worker-cham.png"

        $workerEntries = @()
        foreach ($name in @("W1", "W2", "W3")) {
            $workerEntries += Start-ManagedApp $workerDll `
                -Environment @{ WORKER_NAME = $name; GRADING_DELAY_SECONDS = "1" } `
                -LogPrefix "worker-$name"
        }
        for ($index = 1; $index -le 10; $index++) {
            $null = Send-Submission "BT2 sample answer number $index; enough content to demonstrate background grading." 1
        }

        Start-Sleep -Seconds 20
        foreach ($entry in $workerEntries) { Stop-ManagedApp $entry }

        $workerLog = foreach ($name in @("W1", "W2", "W3")) {
            $file = Join-Path $evidence "worker-$name.txt"
            if (Test-Path $file) {
                $entries = Get-Content $file
                $graded = ([regex]::Matches(($entries -join "`n"), "Da cham submission")).Count
                Write-Evidence "edusubmit-3-worker-bt2.txt" "$name graded $graded jobs"
                $entries
            }
        }
        $workerLog | Add-Content -Path (Join-Path $evidence "edusubmit-3-worker-bt2.txt") -Encoding utf8
        Capture-Screen "edusubmit-3-worker-bt2.png"

        $crashWorker = Start-ManagedApp $workerDll `
            -Environment @{ WORKER_NAME = "W1"; GRADING_DELAY_SECONDS = "10" } `
            -LogPrefix "edusubmit-worker-crash"
        Start-Sleep -Seconds 2
        $null = Send-Submission "Crash/re-delivery test payload." 1
        $deadline = [DateTime]::UtcNow.AddSeconds(15)
        do {
            Start-Sleep -Milliseconds 250
            $queue = Get-QueueMetrics "edusubmit.grading.jobs"
        } while ($queue.messages_unacknowledged -lt 1 -and [DateTime]::UtcNow -lt $deadline)
        Stop-ManagedApp $crashWorker -Force

        $retryWorker = Start-ManagedApp $workerDll `
            -Environment @{ WORKER_NAME = "W2"; GRADING_DELAY_SECONDS = "0" } `
            -LogPrefix "edusubmit-giao-lai-bt3"
        Start-Sleep -Seconds 4
        Stop-ManagedApp $retryWorker
        Capture-Screen "edusubmit-giao-lai-bt3.png"
    }
    finally {
        Stop-ManagedApp $api
    }
}
finally {
    foreach ($entry in $script:processes) {
        if (-not $entry.Process.HasExited) {
            Stop-ManagedApp $entry -Force
        }
    }
}
