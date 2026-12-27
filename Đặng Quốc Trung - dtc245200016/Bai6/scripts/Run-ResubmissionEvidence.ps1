[CmdletBinding()]
param(
    [ValidateSet('All', 'CD1', 'PT2')]
    [string]$Mode = 'All'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Net.Http

$root = Split-Path -Parent $PSScriptRoot
$imageRoot = Join-Path $root 'anh'
$runRoot = Join-Path ([IO.Path]::GetTempPath()) 'bai6-resubmission-evidence'
$dockerCandidates = @(
    'C:\Program Files\Docker\Docker\resources\bin\docker.exe',
    'C:\Users\TRUNG\AppData\Local\Programs\DockerDesktop\resources\bin\docker.exe'
)
$docker = $dockerCandidates | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
if (-not $docker) {
    throw 'Khong tim thay Docker CLI.'
}
$apiExe = Join-Path $root 'AsyncQueueSubmissionSystem\src\Submission.Api\bin\Debug\net10.0\Submission.Api.exe'
$workerExe = Join-Path $root 'AsyncQueueSubmissionSystem\src\Grading.Worker\bin\Debug\net10.0\Grading.Worker.exe'
$taskWorkerExe = Join-Path $root 'TaskQueueDemo\src\TaskProcessor\bin\Debug\net10.0\TaskProcessor.exe'
$senderExe = Join-Path $root 'TaskQueueDemo\src\MessageSender\bin\Debug\net10.0\MessageSender.exe'
$commit = (& git -C $root rev-parse --short HEAD).Trim()
$basicAuth = [Convert]::ToBase64String([Text.Encoding]::ASCII.GetBytes('guest:guest'))
$headers = @{ Authorization = "Basic $basicAuth" }

New-Item -ItemType Directory -Path $imageRoot -Force | Out-Null
New-Item -ItemType Directory -Path $runRoot -Force | Out-Null

function Start-LoggedProcess {
    param(
        [Parameter(Mandatory)][string]$FilePath,
        [Parameter(Mandatory)][string]$Name,
        [hashtable]$Environment = @{}
    )

    $stdout = Join-Path $runRoot "$Name-out.log"
    $stderr = Join-Path $runRoot "$Name-err.log"
    Remove-Item -LiteralPath $stdout, $stderr -Force -ErrorAction SilentlyContinue
    $previous = @{}
    foreach ($entry in $Environment.GetEnumerator()) {
        $previous[$entry.Key] = [Environment]::GetEnvironmentVariable($entry.Key, 'Process')
        [Environment]::SetEnvironmentVariable($entry.Key, [string]$entry.Value, 'Process')
    }
    try {
        $process = Start-Process -FilePath $FilePath -WorkingDirectory (Split-Path -Parent $FilePath) `
            -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    }
    finally {
        foreach ($entry in $Environment.GetEnumerator()) {
            [Environment]::SetEnvironmentVariable($entry.Key, $previous[$entry.Key], 'Process')
        }
    }
    [pscustomobject]@{ Process = $process; Out = $stdout; Err = $stderr }
}

function Stop-LoggedProcess {
    param([AllowNull()][object]$Handle)
    if ($null -ne $Handle -and -not $Handle.Process.HasExited) {
        Stop-Process -Id $Handle.Process.Id -Force
        Wait-Process -Id $Handle.Process.Id -ErrorAction SilentlyContinue
    }
}

function Wait-Http {
    param([string]$Uri, [int]$Seconds = 30)
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        try {
            $response = Invoke-WebRequest -Uri $Uri -TimeoutSec 2 -UseBasicParsing
            if ([int]$response.StatusCode -lt 500) { return }
        }
        catch { Start-Sleep -Milliseconds 250 }
    }
    throw "Timeout cho $Uri"
}

function Get-QueueState {
    param([Parameter(Mandatory)][string]$Queue)
    $escaped = [Uri]::EscapeDataString($Queue)
    $queueData = Invoke-RestMethod -Uri "http://127.0.0.1:15672/api/queues/%2F/$escaped" -Headers $headers
    [pscustomobject]@{
        Ready = [int]$queueData.messages_ready
        Unacked = [int]$queueData.messages_unacknowledged
        Total = [int]$queueData.messages
    }
}

function Wait-QueueState {
    param([string]$Queue, [int]$Ready, [int]$Unacked, [int]$Seconds = 30)
    $deadline = [DateTime]::UtcNow.AddSeconds($Seconds)
    do {
        try {
            $state = Get-QueueState -Queue $Queue
            if ($state.Ready -eq $Ready -and $state.Unacked -eq $Unacked) { return $state }
        }
        catch { }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Queue $Queue khong dat Ready=$Ready, Unacked=$Unacked."
}

function Purge-Queue {
    param([string]$Queue)
    try {
        $escaped = [Uri]::EscapeDataString($Queue)
        Invoke-RestMethod -Method Delete -Uri "http://127.0.0.1:15672/api/queues/%2F/$escaped/contents" -Headers $headers | Out-Null
    }
    catch { }
}

function Invoke-Submission {
    param([hashtable]$Body)
    $json = $Body | ConvertTo-Json -Compress
    $client = [System.Net.Http.HttpClient]::new()
    $client.Timeout = [TimeSpan]::FromSeconds(15)
    $content = [System.Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
    try {
        $response = $client.PostAsync('http://localhost:5000/api/submissions', $content).GetAwaiter().GetResult()
        $responseBody = if ($null -eq $response.Content) {
            '<empty body>'
        }
        else {
            $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        }
        [pscustomobject]@{ Status = [int]$response.StatusCode; Body = $responseBody; Json = $json }
    }
    finally {
        $content.Dispose()
        $client.Dispose()
    }
}

function Read-Log {
    param([string]$Path)
    if (Test-Path -LiteralPath $Path) {
        $logContent = Get-Content -LiteralPath $Path -Raw -ErrorAction SilentlyContinue
        if (-not [string]::IsNullOrWhiteSpace($logContent)) { return $logContent }
    }
    return '<khong co dong log nao>'
}

function Write-EvidenceLog {
    param([string]$Name, [string[]]$Lines)
    $path = Join-Path $runRoot "$Name-evidence.log"
    $prefix = @(
        'MSSV: dtc245200016',
        "COMMIT KIEM THU: $commit",
        "THU MUC BAI LAM: $root",
        '------------------------------------------------------------',
        "PS $root> Get-Location",
        $root,
        "PS $root> git rev-parse --short HEAD",
        $commit,
        "THOI GIAN THUC TE: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
    )
    Set-Content -LiteralPath $path -Value ($prefix + $Lines) -Encoding UTF8
    $path
}

function Capture-Evidence {
    param([string]$Name, [string]$Title, [string[]]$Lines)
    $log = Write-EvidenceLog -Name $Name -Lines $Lines
    $output = Join-Path $imageRoot "$Name.png"
    if ($Name -eq 'PT2') {
        & (Join-Path $PSScriptRoot 'Capture-Evidence.ps1') -Title $Title -LogPath $log -OutputPath $output
    }
    else {
        $debugPorts = @{
            CD1 = 9333; CD2 = 9334; PT1 = 9335; PT3a = 9336;
            PT3b = 9337; PT4a = 9338; PT4b = 9339
        }
        & (Join-Path $PSScriptRoot 'Capture-CombinedRabbitMqEvidence.ps1') `
            -Title $Title -LogPath $log -OutputPath $output -DebugPort $debugPorts[$Name]
    }
}

function Start-RabbitMq {
    $running = & $docker ps --filter 'name=^/edusubmit-rabbitmq$' --format '{{.Names}}'
    if (-not $running) {
        $removeDeadline = [DateTime]::UtcNow.AddSeconds(180)
        do {
            $existing = & $docker ps -a --filter 'name=^/edusubmit-rabbitmq$' --format '{{.Names}}'
            if (-not $existing) { break }
            Start-Sleep -Seconds 2
        } while ([DateTime]::UtcNow -lt $removeDeadline)
        if ($existing) { throw 'Container RabbitMQ cu chua xoa xong.' }

        $dockerRun = Start-Process -FilePath $docker -ArgumentList @(
            'run', '-d', '--name', 'edusubmit-rabbitmq', '--rm',
            '-p', '127.0.0.1:5672:5672', '-p', '127.0.0.1:15672:15672',
            'rabbitmq:3-management'
        ) -WindowStyle Hidden -Wait -PassThru
        if ($dockerRun.ExitCode -ne 0) { throw 'Khong tao duoc container RabbitMQ.' }
        Start-Sleep -Seconds 15
    }
    $pingExitCode = 1
    $deadline = [DateTime]::UtcNow.AddSeconds(90)
    do {
        $previousErrorAction = $ErrorActionPreference
        $ErrorActionPreference = 'Continue'
        & $docker exec edusubmit-rabbitmq rabbitmq-diagnostics -q ping 2>$null | Out-Null
        $pingExitCode = $LASTEXITCODE
        $ErrorActionPreference = $previousErrorAction
        if ($pingExitCode -eq 0) { break }
        Start-Sleep -Seconds 1
    } while ([DateTime]::UtcNow -lt $deadline)
    if ($pingExitCode -ne 0) { throw 'RabbitMQ khong san sang.' }
    $managementDeadline = [DateTime]::UtcNow.AddSeconds(30)
    do {
        try {
            $overview = Invoke-RestMethod -Uri 'http://127.0.0.1:15672/api/overview' `
                -Headers $headers -TimeoutSec 3
            if ($overview.rabbitmq_version) { return }
        }
        catch { Start-Sleep -Milliseconds 500 }
    } while ([DateTime]::UtcNow -lt $managementDeadline)
    throw 'RabbitMQ Management API khong san sang.'
}

function Invoke-Pt2Evidence {
    $pt2Api = $null
    try {
        $pt2Api = Start-LoggedProcess -FilePath $apiExe -Name 'pt2-api'
        Wait-Http -Uri 'http://localhost:5000/'
        & $docker stop edusubmit-rabbitmq | Out-Null
        Start-Sleep -Seconds 2
        $pt2Response = Invoke-Submission -Body @{ assignmentId=63; studentId='PT2-SV'; answerText='RabbitMQ dang tat.' }
        Start-Sleep -Seconds 1
        $pt2Log = (Read-Log $pt2Api.Err) + [Environment]::NewLine + (Read-Log $pt2Api.Out)
        foreach ($expectedText in @(
            'BrokerUnreachableException',
            'Connection failed, host 127.0.0.1:5672',
            'SocketException (10061)'
        )) {
            if ($pt2Log -notmatch [regex]::Escape($expectedText)) {
                throw "PT2 log thieu: $expectedText"
            }
        }
        Capture-Evidence -Name 'PT2' -Title 'PT2 - tat RabbitMQ va POST nhan HTTP 500' -Lines @(
            'THAO TAC: docker stop edusubmit-rabbitmq',
            "PS> POST /api/submissions $($pt2Response.Json)",
            "KET QUA: HTTP $($pt2Response.Status) $($pt2Response.Body)",
            'KET QUA LOG THUC TE: BrokerUnreachableException',
            'CHI TIET: Connection failed, host 127.0.0.1:5672',
            'SocketException (10061): target machine actively refused it.'
        )
    }
    finally {
        Stop-LoggedProcess $pt2Api
    }
    Start-RabbitMq
}

$api = $null
$worker = $null
$worker2 = $null
$taskWorker = $null

try {
    Start-RabbitMq
    if ($Mode -eq 'PT2') {
        Invoke-Pt2Evidence
        return
    }

    # CD1: MessageSender + TaskProcessor.
    Purge-Queue -Queue 'demo.task.queue'
    $senderOutput = & $senderExe 3 'CD1-chay-dung' 1 2>&1 | Out-String
    $taskBefore = Wait-QueueState -Queue 'demo.task.queue' -Ready 3 -Unacked 0
    $taskWorker = Start-LoggedProcess -FilePath $taskWorkerExe -Name 'cd1-task-worker'
    $taskFinal = Wait-QueueState -Queue 'demo.task.queue' -Ready 0 -Unacked 0
    Start-Sleep -Seconds 3
    Stop-LoggedProcess $taskWorker
    Capture-Evidence -Name 'CD1' -Title 'CD1 - MessageSender va TaskProcessor chay dung' -Lines @(
        'PS> MessageSender.exe 3 CD1-chay-dung 1',
        $senderOutput.TrimEnd(),
        'PS> TaskProcessor.exe',
        (Read-Log $taskWorker.Out).TrimEnd(),
        "TRUOC KHI BAT WORKER: Ready=$($taskBefore.Ready), Unacked=$($taskBefore.Unacked), Total=$($taskBefore.Total)",
        "RabbitMQ demo.task.queue: Ready=$($taskFinal.Ready), Unacked=$($taskFinal.Unacked), Total=$($taskFinal.Total)"
    )
    $taskWorker = $null
    if ($Mode -eq 'CD1') { return }

    # CD2: Submission.Api + Grading.Worker.
    Purge-Queue -Queue 'edusubmit.grading.jobs'
    $api = Start-LoggedProcess -FilePath $apiExe -Name 'cd2-api'
    $worker = Start-LoggedProcess -FilePath $workerExe -Name 'cd2-worker' -Environment @{ WORKER_NAME='CD2-W1'; GRADING_DELAY_SECONDS='1' }
    Wait-Http -Uri 'http://localhost:5000/'
    $cd2Response = Invoke-Submission -Body @{ assignmentId=61; studentId='CD2-SV'; answerText='Bai hop le de chung minh API va Grading Worker chay dung.' }
    $cd2Final = Wait-QueueState -Queue 'edusubmit.grading.jobs' -Ready 0 -Unacked 0
    Start-Sleep -Seconds 1
    Capture-Evidence -Name 'CD2' -Title 'CD2 - Submission.Api va Grading.Worker chay dung' -Lines @(
        "PS> POST /api/submissions $($cd2Response.Json)",
        "HTTP $($cd2Response.Status) $($cd2Response.Body)",
        'PS> Grading.Worker.exe',
        (Read-Log $worker.Out).TrimEnd(),
        "RabbitMQ edusubmit.grading.jobs: Ready=$($cd2Final.Ready), Unacked=$($cd2Final.Unacked), Total=$($cd2Final.Total)"
    )
    Stop-LoggedProcess $worker; $worker = $null
    Stop-LoggedProcess $api; $api = $null

    # PT1: missing answerText -> 202, worker holds Unacked=1.
    Purge-Queue -Queue 'edusubmit.grading.jobs'
    $api = Start-LoggedProcess -FilePath $apiExe -Name 'pt1-api'
    $worker = Start-LoggedProcess -FilePath $workerExe -Name 'pt1-worker' -Environment @{ WORKER_NAME='PT1-W1'; GRADING_DELAY_SECONDS='1' }
    Wait-Http -Uri 'http://localhost:5000/'
    $pt1Response = Invoke-Submission -Body @{ assignmentId=62; studentId='PT1-SV' }
    $pt1State = Wait-QueueState -Queue 'edusubmit.grading.jobs' -Ready 0 -Unacked 1
    Capture-Evidence -Name 'PT1' -Title 'PT1 - thieu answerText van 202 va Unacked 1' -Lines @(
        'THAO TAC: POST thieu answerText',
        "JSON: $($pt1Response.Json)",
        "KET QUA API: HTTP $($pt1Response.Status) $($pt1Response.Body)",
        (Read-Log $worker.Err).TrimEnd(),
        "KET QUA RABBITMQ: Ready=$($pt1State.Ready), Unacked=$($pt1State.Unacked), Total=$($pt1State.Total)"
    )
    Stop-LoggedProcess $worker; $worker = $null
    Stop-LoggedProcess $api; $api = $null
    Start-Sleep -Seconds 1
    Purge-Queue -Queue 'edusubmit.grading.jobs'

    # PT2: broker stopped -> HTTP 500 and BrokerUnreachableException.
    Invoke-Pt2Evidence

    # PT3a/PT3b: kill worker before ACK and redeliver.
    Purge-Queue -Queue 'edusubmit.grading.jobs'
    $api = Start-LoggedProcess -FilePath $apiExe -Name 'pt3-api'
    $worker = Start-LoggedProcess -FilePath $workerExe -Name 'pt3-worker1' -Environment @{ WORKER_NAME='PT3-W1'; GRADING_DELAY_SECONDS='30' }
    Wait-Http -Uri 'http://localhost:5000/'
    $pt3Response = Invoke-Submission -Body @{ assignmentId=64; studentId='PT3-SV'; answerText='Dung worker truoc ACK de RabbitMQ giao lai.' }
    $pt3Before = Wait-QueueState -Queue 'edusubmit.grading.jobs' -Ready 0 -Unacked 1
    Capture-Evidence -Name 'PT3a' -Title 'PT3a - truoc kill: Unacked 1' -Lines @(
        "THAO TAC: POST $($pt3Response.Json)",
        "HTTP $($pt3Response.Status) $($pt3Response.Body)",
        (Read-Log $worker.Out).TrimEnd(),
        "TRUOC KILL PID=$($worker.Process.Id): Ready=$($pt3Before.Ready), Unacked=$($pt3Before.Unacked)"
    )
    $killedPid = $worker.Process.Id
    Stop-LoggedProcess $worker; $worker = $null
    $pt3Ready = Wait-QueueState -Queue 'edusubmit.grading.jobs' -Ready 1 -Unacked 0
    $worker2 = Start-LoggedProcess -FilePath $workerExe -Name 'pt3-worker2' -Environment @{ WORKER_NAME='PT3-W2'; GRADING_DELAY_SECONDS='1' }
    $pt3Final = Wait-QueueState -Queue 'edusubmit.grading.jobs' -Ready 0 -Unacked 0
    Start-Sleep -Seconds 1
    Capture-Evidence -Name 'PT3b' -Title 'PT3b - kill worker va GIAO LAI' -Lines @(
        "THAO TAC: Stop-Process -Id $killedPid -Force",
        "SAU KILL: Ready=$($pt3Ready.Ready), Unacked=$($pt3Ready.Unacked)",
        'THAO TAC: khoi dong PT3-W2',
        (Read-Log $worker2.Out).TrimEnd(),
        "KET THUC: Ready=$($pt3Final.Ready), Unacked=$($pt3Final.Unacked)"
    )
    Stop-LoggedProcess $worker2; $worker2 = $null
    Stop-LoggedProcess $api; $api = $null

    # PT4a/PT4b: worker off -> Ready=3, restart -> Ready=0.
    Purge-Queue -Queue 'edusubmit.grading.jobs'
    $api = Start-LoggedProcess -FilePath $apiExe -Name 'pt4-api'
    Wait-Http -Uri 'http://localhost:5000/'
    $pt4Responses = for ($index = 1; $index -le 3; $index++) {
        Invoke-Submission -Body @{ assignmentId=(70 + $index); studentId="PT4-SV$index"; answerText="Bai PT4 so $index duoc gui khi worker dang tat." }
    }
    $pt4Before = Wait-QueueState -Queue 'edusubmit.grading.jobs' -Ready 3 -Unacked 0
    Capture-Evidence -Name 'PT4a' -Title 'PT4a - tat worker, nop 3 bai, Ready 3' -Lines @(
        'THAO TAC: Grading.Worker dang tat; POST lien tiep 3 bai',
        ($pt4Responses | ForEach-Object { "HTTP $($_.Status) $($_.Body)" }),
        "KET QUA: Ready=$($pt4Before.Ready), Unacked=$($pt4Before.Unacked), Total=$($pt4Before.Total)"
    )
    $worker = Start-LoggedProcess -FilePath $workerExe -Name 'pt4-worker' -Environment @{ WORKER_NAME='PT4-W1'; GRADING_DELAY_SECONDS='1' }
    $pt4Final = Wait-QueueState -Queue 'edusubmit.grading.jobs' -Ready 0 -Unacked 0 -Seconds 30
    Start-Sleep -Seconds 1
    Capture-Evidence -Name 'PT4b' -Title 'PT4b - bat lai worker, Ready ve 0' -Lines @(
        'THAO TAC: khoi dong Grading.Worker',
        (Read-Log $worker.Out).TrimEnd(),
        "KET QUA: Ready=$($pt4Final.Ready), Unacked=$($pt4Final.Unacked), Total=$($pt4Final.Total)"
    )
    Stop-LoggedProcess $worker; $worker = $null
    Stop-LoggedProcess $api; $api = $null

    Write-Output "Hoan thanh bo anh voi commit code $commit"
}
finally {
    Stop-LoggedProcess $worker2
    Stop-LoggedProcess $worker
    Stop-LoggedProcess $api
    Stop-LoggedProcess $taskWorker
}
