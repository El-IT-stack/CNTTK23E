[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Net.Http

$root = Split-Path -Parent $PSScriptRoot
$apiExe = Join-Path $root 'AsyncQueueSubmissionSystem\src\Submission.Api\bin\Debug\net10.0\Submission.Api.exe'
$workerExe = Join-Path $root 'AsyncQueueSubmissionSystem\src\Grading.Worker\bin\Debug\net10.0\Grading.Worker.exe'
$docker = @(
    'C:\Program Files\Docker\Docker\resources\bin\docker.exe',
    'C:\Users\TRUNG\AppData\Local\Programs\DockerDesktop\resources\bin\docker.exe'
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1
$tempRoot = Join-Path ([IO.Path]::GetTempPath()) 'bai6-request-checks'
$apiOut = Join-Path $tempRoot 'api-out.log'
$apiErr = Join-Path $tempRoot 'api-err.log'
$workerOut = Join-Path $tempRoot 'worker-out.log'
$workerErr = Join-Path $tempRoot 'worker-err.log'
$api = $null
$worker = $null
$client = [Net.Http.HttpClient]::new()
$client.Timeout = [TimeSpan]::FromSeconds(15)
$passed = 0
New-Item -ItemType Directory -Path $tempRoot -Force | Out-Null
Remove-Item -LiteralPath $apiOut,$apiErr,$workerOut,$workerErr -Force -ErrorAction SilentlyContinue

function Send-Request {
    param([string]$Method, [string]$Path, [AllowNull()][string]$Body)
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), "http://localhost:5000$Path")
    if ($Method -notin @('GET','HEAD') -and $null -ne $Body) {
        $request.Content = [Net.Http.StringContent]::new($Body, [Text.Encoding]::UTF8, 'application/json')
    }
    try {
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        $text = if ($null -eq $response.Content) { '' } else { $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() }
        [pscustomobject]@{ Status=[int]$response.StatusCode; Body=$text }
    }
    finally { $request.Dispose() }
}

function Assert-Request {
    param([int]$Number, [string]$Name, [string]$Method, [string]$Path, [AllowNull()][string]$Body, [int]$Expected)
    $result = Send-Request -Method $Method -Path $Path -Body $Body
    if ($result.Status -ne $Expected) { throw "#$Number $Name expected $Expected, got $($result.Status): $($result.Body)" }
    $script:passed++
    Write-Host ("PASS {0,2}/16 - {1} -> HTTP {2}" -f $Number,$Name,$result.Status)
    $result
}

function Wait-Api {
    for ($attempt=0; $attempt -lt 40; $attempt++) {
        try {
            $probe = Invoke-WebRequest -Uri 'http://localhost:5000/' -UseBasicParsing -TimeoutSec 2
            if([int]$probe.StatusCode -eq 200){return}
        }
        catch { }
        Start-Sleep -Milliseconds 250
    }
    throw 'API khong san sang.'
}

function Wait-Rabbit {
    for ($attempt=0; $attempt -lt 90; $attempt++) {
        $old=$ErrorActionPreference; $ErrorActionPreference='Continue'
        & $docker exec edusubmit-rabbitmq rabbitmq-diagnostics -q ping 2>$null | Out-Null
        $ok=$LASTEXITCODE -eq 0; $ErrorActionPreference=$old
        if($ok){return $true}
        Start-Sleep -Seconds 1
    }
    return $false
}

function Require-Rabbit {
    $running = & $docker ps --filter 'name=^/edusubmit-rabbitmq$' --format '{{.Names}}'
    if (-not $running -or -not (Wait-Rabbit)) {
        throw 'RabbitMQ chua san sang. Hay khoi dong container truoc khi chay bo test.'
    }
}

try {
    Require-Rabbit
    $api = Start-Process -FilePath $apiExe -WorkingDirectory (Split-Path -Parent $apiExe) -WindowStyle Hidden `
        -RedirectStandardOutput $apiOut -RedirectStandardError $apiErr -PassThru
    $previousDelay=$env:GRADING_DELAY_SECONDS; $env:GRADING_DELAY_SECONDS='1'
    $worker = Start-Process -FilePath $workerExe -WorkingDirectory (Split-Path -Parent $workerExe) -WindowStyle Hidden `
        -RedirectStandardOutput $workerOut -RedirectStandardError $workerErr -PassThru
    $env:GRADING_DELAY_SECONDS=$previousDelay
    Wait-Api

    Assert-Request 1 'API health' GET '/' $null 200 | Out-Null
    $created = Assert-Request 2 'Nop bai hop le' POST '/api/submissions' '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong proto de tao client stub va server stub."}' 202
    $createdId = [int](($created.Body | ConvertFrom-Json).submissionId)
    Assert-Request 3 'Lay trang thai' GET "/api/submissions/$createdId" $null 200 | Out-Null
    Assert-Request 4 'ID khong ton tai' GET '/api/submissions/999999' $null 404 | Out-Null
    Assert-Request 6 'JSON hong' POST '/api/submissions' '{"assignmentId":3,"studentId":"SV003"' 400 | Out-Null
    Assert-Request 8 'Priority 3' POST '/api/submissions' '{"assignmentId":5,"studentId":"SV005","answerText":"Bai nop khan","priority":3}' 202 | Out-Null
    Assert-Request 9 'Priority 9' POST '/api/submissions' '{"assignmentId":6,"studentId":"SV006","answerText":"Priority sai","priority":9}' 400 | Out-Null
    Assert-Request 10 'Priority mac dinh' POST '/api/submissions' '{"assignmentId":7,"studentId":"SV007","answerText":"Khong truyen priority"}' 202 | Out-Null
    Assert-Request 11 'Priority 2' POST '/api/submissions' '{"assignmentId":8,"studentId":"SV008","answerText":"Priority hai","priority":2}' 202 | Out-Null
    Assert-Request 12 'Thieu studentId' POST '/api/submissions' '{"assignmentId":9,"answerText":"Thieu ma sinh vien"}' 400 | Out-Null
    Assert-Request 13 'Nguong diem 3' POST '/api/submissions' '{"assignmentId":10,"studentId":"SCORE03","answerText":"duoi 12"}' 202 | Out-Null
    Assert-Request 14 'Nguong diem 6' POST '/api/submissions' '{"assignmentId":11,"studentId":"SCORE06","answerText":"Muoi hai ky tu"}' 202 | Out-Null
    Assert-Request 15 'Nguong diem 8' POST '/api/submissions' '{"assignmentId":12,"studentId":"SCORE08","answerText":"Cau tra loi nay dai hon bon muoi ky tu nhung van chua den tam muoi."}' 202 | Out-Null
    Assert-Request 16 'Nguong diem 10' POST '/api/submissions' '{"assignmentId":13,"studentId":"SCORE10","answerText":"Cau tra loi duoc viet day du voi hon tam muoi ky tu de kiem tra chinh xac nguong diem muoi cua Grading Worker."}' 202 | Out-Null
    Start-Sleep -Seconds 10
    $workerLog = Get-Content -LiteralPath $workerOut -Raw
    foreach($score in @(3,6,8,10)){ if($workerLog -notmatch "score=$score") { throw "Worker log thieu score=$score" } }

    Assert-Request 5 'PT1 thieu answerText' POST '/api/submissions' '{"assignmentId":2,"studentId":"SV002"}' 202 | Out-Null
    Start-Sleep -Seconds 2

    & $docker stop edusubmit-rabbitmq | Out-Null
    Start-Sleep -Seconds 2
    Assert-Request 7 'RabbitMQ tat' POST '/api/submissions' '{"assignmentId":4,"studentId":"SV004","answerText":"Broker dang tat"}' 500 | Out-Null

    if($passed -ne 16){throw "Chi PASS $passed/16"}
    Write-Output 'REST_RESULT=16/16 PASS'
    Write-Output 'RABBITMQ_STOPPED=Expected by test #7; restart container before the next suite.'
}
finally {
    if($worker -and -not $worker.HasExited){Stop-Process -Id $worker.Id -Force; Wait-Process -Id $worker.Id -ErrorAction SilentlyContinue}
    if($api -and -not $api.HasExited){Stop-Process -Id $api.Id -Force; Wait-Process -Id $api.Id -ErrorAction SilentlyContinue}
    $client.Dispose()
}
