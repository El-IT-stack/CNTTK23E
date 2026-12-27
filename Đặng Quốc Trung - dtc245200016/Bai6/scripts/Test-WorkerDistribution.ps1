[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$root = Split-Path -Parent $PSScriptRoot
$apiExe = Join-Path $root 'AsyncQueueSubmissionSystem\src\Submission.Api\bin\Debug\net10.0\Submission.Api.exe'
$workerExe = Join-Path $root 'AsyncQueueSubmissionSystem\src\Grading.Worker\bin\Debug\net10.0\Grading.Worker.exe'
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) 'bai6-worker-distribution'
$credential = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes('guest:guest'))
$headers = @{ Authorization = "Basic $credential" }
$queueUri = 'http://127.0.0.1:15672/api/queues/%2F/edusubmit.grading.jobs'
$processes = [Collections.Generic.List[object]]::new()

New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null

function Start-LoggedProcess {
    param(
        [string]$FilePath,
        [string]$Name,
        [hashtable]$Environment = @{}
    )

    $outPath = Join-Path $tempRoot "$Name-out.log"
    $errPath = Join-Path $tempRoot "$Name-err.log"
    Remove-Item -LiteralPath $outPath,$errPath -Force -ErrorAction SilentlyContinue

    $saved = @{}
    foreach ($key in $Environment.Keys) {
        $saved[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, [string]$Environment[$key], 'Process')
    }
    try {
        $process = Start-Process -FilePath $FilePath -WorkingDirectory (Split-Path -Parent $FilePath) `
            -WindowStyle Hidden -RedirectStandardOutput $outPath -RedirectStandardError $errPath -PassThru
    }
    finally {
        foreach ($key in $Environment.Keys) {
            [Environment]::SetEnvironmentVariable($key, $saved[$key], 'Process')
        }
    }

    $item = [pscustomobject]@{ Process=$process; Out=$outPath; Err=$errPath; Name=$Name }
    $processes.Add($item) | Out-Null
    return $item
}

function Stop-LoggedProcess {
    param([AllowNull()]$Item)
    if ($null -ne $Item -and -not $Item.Process.HasExited) {
        Stop-Process -Id $Item.Process.Id -Force
        Wait-Process -Id $Item.Process.Id -ErrorAction SilentlyContinue
    }
}

function Wait-Api {
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        try {
            $response = Invoke-WebRequest -Uri 'http://localhost:5000/' -UseBasicParsing -TimeoutSec 2
            if ([int]$response.StatusCode -eq 200) { return }
        }
        catch { }
        Start-Sleep -Milliseconds 250
    }
    throw 'Submission.Api khong san sang.'
}

function Wait-Queue {
    param([int]$Ready, [int]$Unacked, [int]$Seconds = 40)
    for ($attempt = 0; $attempt -lt ($Seconds * 4); $attempt++) {
        try {
            $queue = Invoke-RestMethod -Uri $queueUri -Headers $headers -TimeoutSec 3
            if ([int]$queue.messages_ready -eq $Ready -and
                [int]$queue.messages_unacknowledged -eq $Unacked) {
                return $queue
            }
        }
        catch { }
        Start-Sleep -Milliseconds 250
    }
    throw "Queue khong dat Ready=$Ready, Unacked=$Unacked sau ${Seconds}s."
}

function Purge-Queue {
    Invoke-RestMethod -Method Delete -Uri "$queueUri/contents" -Headers $headers -TimeoutSec 5 | Out-Null
}

function Ensure-Queue {
    $body = @{ durable=$true; auto_delete=$false; arguments=@{} } | ConvertTo-Json -Compress
    Invoke-RestMethod -Method Put -Uri $queueUri -Headers $headers -ContentType 'application/json' `
        -Body $body -TimeoutSec 5 | Out-Null
}

function Send-Jobs {
    param([int]$Count, [string]$Prefix, [int]$AssignmentStart)
    for ($index = 1; $index -le $Count; $index++) {
        $body = @{
            assignmentId = $AssignmentStart + $index
            studentId = "$Prefix-$index"
            answerText = "Bai $Prefix so $index co noi dung hop le de worker xu ly."
            priority = (($index - 1) % 3) + 1
        } | ConvertTo-Json -Compress
        $response = Invoke-WebRequest -Method Post -Uri 'http://localhost:5000/api/submissions' `
            -ContentType 'application/json' -Body $body -UseBasicParsing -TimeoutSec 10
        if ([int]$response.StatusCode -ne 202) {
            throw "POST $Prefix-$index khong tra 202."
        }
    }
}

function Read-Ids {
    param([string]$Path, [string]$Pattern)
    $text = if (Test-Path -LiteralPath $Path) { Get-Content -LiteralPath $Path -Raw } else { '' }
    if ($null -eq $text) { $text = '' }
    return [regex]::Matches($text, $Pattern) | ForEach-Object { [int]$_.Groups[1].Value }
}

function Wait-Processed {
    param(
        [object[]]$Items,
        [string[]]$Patterns,
        [int]$Expected,
        [int]$Seconds = 40
    )
    for ($attempt = 0; $attempt -lt ($Seconds * 4); $attempt++) {
        $count = 0
        for ($index = 0; $index -lt $Items.Count; $index++) {
            $count += @(Read-Ids -Path $Items[$index].Out -Pattern $Patterns[$index]).Count
        }
        if ($count -eq $Expected) { return }
        Start-Sleep -Milliseconds 250
    }
    throw "Worker chi xu ly duoc $count/$Expected message sau ${Seconds}s."
}

$api = $null
try {
    $api = Start-LoggedProcess -FilePath $apiExe -Name 'api'
    Wait-Api

    # BT2: ba Grading.Worker chia muoi bai tren cung mot queue.
    Ensure-Queue
    Purge-Queue
    $bt2Workers = @(
        Start-LoggedProcess -FilePath $workerExe -Name 'bt2-w1' -Environment @{ WORKER_NAME='W1'; WORKER_ROLE='grading'; GRADING_DELAY_SECONDS='1'; PREFETCH_COUNT='1' }
        Start-LoggedProcess -FilePath $workerExe -Name 'bt2-w2' -Environment @{ WORKER_NAME='W2'; WORKER_ROLE='grading'; GRADING_DELAY_SECONDS='1'; PREFETCH_COUNT='1' }
        Start-LoggedProcess -FilePath $workerExe -Name 'bt2-w3' -Environment @{ WORKER_NAME='W3'; WORKER_ROLE='grading'; GRADING_DELAY_SECONDS='1'; PREFETCH_COUNT='1' }
    )
    Wait-Queue -Ready 0 -Unacked 0 | Out-Null
    Send-Jobs -Count 10 -Prefix 'BT2' -AssignmentStart 200
    Wait-Processed -Items $bt2Workers -Patterns @(
        'Da cham submission (\d+)',
        'Da cham submission (\d+)',
        'Da cham submission (\d+)'
    ) -Expected 10
    $bt2Final = Wait-Queue -Ready 0 -Unacked 0
    Start-Sleep -Seconds 1

    $bt2Rows = foreach ($worker in $bt2Workers) {
        $ids = @(Read-Ids -Path $worker.Out -Pattern 'Da cham submission (\d+)')
        [pscustomobject]@{ Worker=$worker.Name.ToUpperInvariant().Replace('BT2-',''); Count=$ids.Count; Ids=($ids -join ', ') }
    }
    $bt2Ids = @($bt2Rows | ForEach-Object { if ($_.Ids) { $_.Ids -split ', ' } })
    if ($bt2Ids.Count -ne 10 -or @($bt2Ids | Select-Object -Unique).Count -ne 10) {
        throw 'BT2 khong dat: 10 bai phai duoc xu ly dung mot lan.'
    }
    $bt2Workers | ForEach-Object { Stop-LoggedProcess $_ }

    # BT4: Grading.Worker va Notification.Worker logical cung doc mot queue.
    Purge-Queue
    $grading = Start-LoggedProcess -FilePath $workerExe -Name 'bt4-grading' -Environment @{ WORKER_NAME='GRADING'; WORKER_ROLE='grading'; GRADING_DELAY_SECONDS='1'; PREFETCH_COUNT='1' }
    $notification = Start-LoggedProcess -FilePath $workerExe -Name 'bt4-notification' -Environment @{ WORKER_NAME='NOTIFICATION'; WORKER_ROLE='notification'; PREFETCH_COUNT='1' }
    Start-Sleep -Seconds 1
    Send-Jobs -Count 4 -Prefix 'BT4' -AssignmentStart 400
    Wait-Processed -Items @($grading,$notification) -Patterns @(
        'Da cham submission (\d+)',
        'ACK submission (\d+)'
    ) -Expected 4
    $bt4Final = Wait-Queue -Ready 0 -Unacked 0
    Start-Sleep -Seconds 1

    $gradedIds = @(Read-Ids -Path $grading.Out -Pattern 'Da cham submission (\d+)')
    $notifiedIds = @(Read-Ids -Path $notification.Out -Pattern 'ACK submission (\d+)')
    $bt4Ids = @($gradedIds + $notifiedIds)
    if ($gradedIds.Count -lt 1 -or $notifiedIds.Count -lt 1 -or
        $bt4Ids.Count -ne 4 -or @($bt4Ids | Select-Object -Unique).Count -ne 4) {
        throw 'BT4 khong dat: hai consumer phai chia bon message, khong trung lap.'
    }

    Write-Output 'BT2_RESULT=PASS'
    $bt2Rows | Format-Table -AutoSize | Out-String | Write-Output
    Write-Output "BT2_QUEUE=Ready:$($bt2Final.messages_ready),Unacked:$($bt2Final.messages_unacknowledged)"
    Write-Output 'BT4_RESULT=PASS'
    Write-Output "Grading.Worker: $($gradedIds.Count) bai [$($gradedIds -join ', ')]"
    Write-Output "Notification.Worker: $($notifiedIds.Count) bai [$($notifiedIds -join ', ')]"
    Write-Output "BT4_QUEUE=Ready:$($bt4Final.messages_ready),Unacked:$($bt4Final.messages_unacknowledged)"
    Write-Output 'COMPETING_CONSUMERS=Moi message chi den mot consumer; khong co ID trung.'
}
finally {
    foreach ($item in $processes) { Stop-LoggedProcess $item }
}
