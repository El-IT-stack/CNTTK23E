[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$bai6Root = Split-Path -Parent $PSScriptRoot
$taskSolution = Join-Path $bai6Root 'TaskQueueDemo\TaskQueueDemo.slnx'
$eduSolution = Join-Path $bai6Root 'AsyncQueueSubmissionSystem\AsyncQueueSubmissionSystem.slnx'
$apiExe = Join-Path $bai6Root 'AsyncQueueSubmissionSystem\src\Submission.Api\bin\Debug\net10.0\Submission.Api.exe'
$apiWorkingDirectory = Split-Path -Parent $apiExe
$stdoutLog = Join-Path ([IO.Path]::GetTempPath()) "bai6-api-$PID-out.log"
$stderrLog = Join-Path ([IO.Path]::GetTempPath()) "bai6-api-$PID-error.log"
$apiProcess = $null
$previousEnvironment = $env:ASPNETCORE_ENVIRONMENT

function Assert-StatusCode {
    param(
        [System.Net.Http.HttpClient]$Client,
        [string]$Name,
        [string]$Method,
        [string]$Path,
        [AllowNull()][object]$Body,
        [int]$ExpectedStatus
    )

    $request = [System.Net.Http.HttpRequestMessage]::new(
        [System.Net.Http.HttpMethod]::new($Method),
        "http://localhost:5000$Path")
    if ($null -ne $Body) {
        $request.Content = [System.Net.Http.StringContent]::new(
            [string]$Body,
            [System.Text.Encoding]::UTF8,
            'application/json')
    }

    try {
        $response = $Client.SendAsync($request).GetAwaiter().GetResult()
        $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        $actualStatus = [int]$response.StatusCode
        if ($actualStatus -ne $ExpectedStatus) {
            throw "${Name}: expected HTTP $ExpectedStatus, received HTTP $actualStatus. Body: $content"
        }

        Write-Host "PASS - $Name -> HTTP $actualStatus"
        $response.Dispose()
    }
    finally {
        $request.Dispose()
    }
}

try {
    Push-Location $bai6Root

    dotnet build $taskSolution --tl:off
    if ($LASTEXITCODE -ne 0) { throw 'TaskQueueDemo build failed.' }

    dotnet build $eduSolution --tl:off
    if ($LASTEXITCODE -ne 0) { throw 'AsyncQueueSubmissionSystem build failed.' }

    $ErrorActionPreference = 'Continue'
    $invalidPriorityOutput = dotnet run --no-build --project 'TaskQueueDemo\src\MessageSender' -- 3 gap 9 2>&1
    $senderExitCode = $LASTEXITCODE
    $ErrorActionPreference = 'Stop'
    if ($senderExitCode -ne 2 -or $invalidPriorityOutput -notmatch 'Priority chi nhan') {
        throw 'MessageSender did not reject invalid priority as expected.'
    }
    Write-Host 'PASS - MessageSender rejects priority=9 before connecting to RabbitMQ.'

    Add-Type -AssemblyName System.Net.Http
    $env:ASPNETCORE_ENVIRONMENT = 'Production'
    $startParameters = @{
        FilePath = $apiExe
        ArgumentList = @('--urls', 'http://localhost:5000')
        WorkingDirectory = $apiWorkingDirectory
        WindowStyle = 'Hidden'
        RedirectStandardOutput = $stdoutLog
        RedirectStandardError = $stderrLog
        PassThru = $true
    }
    $apiProcess = Start-Process @startParameters

    $client = [System.Net.Http.HttpClient]::new()
    $client.Timeout = [TimeSpan]::FromSeconds(12)
    $started = $false
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        try {
            $probe = $client.GetAsync('http://localhost:5000/').GetAwaiter().GetResult()
            $started = $probe.IsSuccessStatusCode
            $probe.Dispose()
            if ($started) { break }
        }
        catch {
            Start-Sleep -Milliseconds 250
        }
    }
    if (-not $started) { throw 'Submission.Api did not start on port 5000.' }

    Assert-StatusCode $client 'GET root' 'GET' '/' $null 200
    Assert-StatusCode $client 'GET missing submission' 'GET' '/api/submissions/999999' $null 404
    $rabbitPortOpen = Test-NetConnection -ComputerName localhost -Port 5672 -InformationLevel Quiet
    if ($rabbitPortOpen) {
        Assert-StatusCode $client 'PT1 missing answerText' 'POST' '/api/submissions' '{"assignmentId":2,"studentId":"SV002"}' 202
    }
    else {
        Write-Host 'SKIP - PT1 because RabbitMQ port 5672 is closed.'
    }
    Assert-StatusCode $client 'Invalid priority' 'POST' '/api/submissions' '{"assignmentId":3,"studentId":"SV003","answerText":"hop le","priority":9}' 400
    Assert-StatusCode $client 'Malformed JSON' 'POST' '/api/submissions' '{"assignmentId":4,"studentId":"SV004"' 400

    if (-not $rabbitPortOpen) {
        Assert-StatusCode $client 'PT2 broker unavailable' 'POST' '/api/submissions' '{"assignmentId":5,"studentId":"SV005","answerText":"Broker tat thi API phai tra 500."}' 500
    }
    else {
        Write-Host 'SKIP - Broker unavailable test because port 5672 is open.'
    }

    $client.Dispose()
    Write-Host 'Static verification completed successfully.'
}
finally {
    if ($apiProcess -and -not $apiProcess.HasExited) {
        Stop-Process -Id $apiProcess.Id -Force
        Wait-Process -Id $apiProcess.Id -ErrorAction SilentlyContinue
    }

    if ($null -eq $previousEnvironment) {
        Remove-Item Env:ASPNETCORE_ENVIRONMENT -ErrorAction SilentlyContinue
    }
    else {
        $env:ASPNETCORE_ENVIRONMENT = $previousEnvironment
    }

    foreach ($logPath in @($stdoutLog, $stderrLog)) {
        if (Test-Path -LiteralPath $logPath) {
            Remove-Item -LiteralPath $logPath -Force
        }
    }

    Pop-Location
}
