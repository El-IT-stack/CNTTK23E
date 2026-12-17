param(
    [switch]$KeepServers
)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$calcProcess = $null
$gradingProcess = $null
$apiProcess = $null
$passed = 0
$total = 0

function Assert-True {
    param(
        [bool]$Condition,
        [string]$Name
    )

    $script:total++
    if (-not $Condition) {
        throw "[FAIL] $Name"
    }

    $script:passed++
    Write-Host "[PASS] $Name" -ForegroundColor Green
}

function Wait-Port {
    param(
        [int]$Port,
        [int]$TimeoutSeconds = 15
    )

    $deadline = [DateTime]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTime]::UtcNow -lt $deadline) {
        $client = New-Object System.Net.Sockets.TcpClient
        try {
            $client.Connect('127.0.0.1', $Port)
            return
        }
        catch {
            Start-Sleep -Milliseconds 200
        }
        finally {
            $client.Dispose()
        }
    }

    throw "Khong mo duoc cong $Port sau $TimeoutSeconds giay."
}

function Get-HttpErrorStatus {
    param(
        [ValidateSet('GET', 'POST')]
        [string]$Method,
        [string]$Uri,
        [string]$Body,
        [string]$ContentType
    )

    try {
        $parameters = @{
            Method = $Method
            Uri = $Uri
            UseBasicParsing = $true
            ErrorAction = 'Stop'
        }
        if ($PSBoundParameters.ContainsKey('Body')) {
            $parameters.Body = $Body
        }
        if ($PSBoundParameters.ContainsKey('ContentType')) {
            $parameters.ContentType = $ContentType
        }

        $response = Invoke-WebRequest @parameters
        return [int]$response.StatusCode
    }
    catch {
        if ($null -eq $_.Exception.Response) {
            throw
        }
        return [int]$_.Exception.Response.StatusCode
    }
}

try {
    Write-Host '=== BUILD ===' -ForegroundColor Cyan
    & dotnet build (Join-Path $root 'CalcGrpc\CalcGrpc.slnx') --tl:off
    Assert-True ($LASTEXITCODE -eq 0) 'CalcGrpc build 0 loi'

    & dotnet build (Join-Path $root 'GrpcSubmissionSystem\GrpcSubmissionSystem.slnx') --tl:off
    Assert-True ($LASTEXITCODE -eq 0) 'GrpcSubmissionSystem build 0 loi'

    $calcExe = Join-Path $root 'CalcGrpc\src\CalcGrpcService\bin\Debug\net10.0\CalcGrpcService.exe'
    $gradingExe = Join-Path $root 'GrpcSubmissionSystem\src\Grading.GrpcService\bin\Debug\net10.0\Grading.GrpcService.exe'
    $apiExe = Join-Path $root 'GrpcSubmissionSystem\src\Submission.GrpcApi\bin\Debug\net10.0\Submission.GrpcApi.exe'

    $calcProcess = Start-Process -FilePath $calcExe -ArgumentList '--urls', 'http://localhost:5200' -WorkingDirectory (Split-Path $calcExe) -WindowStyle Hidden -PassThru
    $gradingProcess = Start-Process -FilePath $gradingExe -ArgumentList '--urls', 'http://localhost:5101' -WorkingDirectory (Split-Path $gradingExe) -WindowStyle Hidden -PassThru
    $apiProcess = Start-Process -FilePath $apiExe -ArgumentList '--urls', 'http://localhost:5000' -WorkingDirectory (Split-Path $apiExe) -WindowStyle Hidden -PassThru

    Wait-Port 5200
    Wait-Port 5101
    Wait-Port 5000

    Write-Host '=== CALCGRPC ===' -ForegroundColor Cyan
    $calcOutput = & dotnet run --project (Join-Path $root 'CalcGrpc\src\CalcGrpcClient\CalcGrpcClient.csproj') --no-build -- http://localhost:5200 2>&1 | Out-String
    Assert-True ($LASTEXITCODE -eq 0) 'CalcGrpcClient chay thanh cong'
    Assert-True ($calcOutput -match 'Add\(10, 20\) = 30') 'Add = 30'
    Assert-True ($calcOutput -match 'Subtract\(10, 3\) = 7') 'Subtract = 7'
    Assert-True ($calcOutput -match 'Multiply\(7, 8\) = 56') 'Multiply = 56'
    Assert-True ($calcOutput -match 'Divide\(100, 4\) = 25') 'Divide = 25'
    Assert-True ($calcOutput -match 'InvalidArgument - Khong the chia cho 0') 'Divide cho 0 -> InvalidArgument'
    Assert-True ($calcOutput -match 'DeadlineExceeded') 'DeadlineExceeded'
    Assert-True ($calcOutput -match 'Add bi huy -> Loi RPC: Cancelled') 'Cancellation -> Cancelled'
    Assert-True (($calcOutput | Select-String '7 x \d+ = ' -AllMatches).Matches.Count -eq 10) 'Streaming bang 7 du 10 dong'
    Assert-True ($calcOutput -match 'DeadlineExceeded sau 4 dong') 'Streaming deadline nhan 4 dong'
    Assert-True ($calcOutput -match 'Sqrt\(16\) = 4') 'Sqrt(16) = 4'
    Assert-True ($calcOutput -match 'Sqrt\(-4\).*InvalidArgument') 'Sqrt(-4) -> InvalidArgument'

    Write-Host '=== EDUSUBMIT ===' -ForegroundColor Cyan
    $eduOutput = & dotnet run --project (Join-Path $root 'GrpcSubmissionSystem\src\Submission.GrpcClient\Submission.GrpcClient.csproj') --no-build -- http://localhost:5101 2>&1 | Out-String
    Assert-True ($LASTEXITCODE -eq 0) 'Submission.GrpcClient chay thanh cong'
    Assert-True ($eduOutput -match 'Score\s+: 8') 'gRPC truc tiep tra 8 diem'
    Assert-True ($eduOutput -match 'JSON 134 byte \| Protobuf\s+79 byte') 'Do request JSON 134 / Protobuf 79 byte'
    Assert-True ($eduOutput -match 'SV001: 2 ban ghi') 'History SV001 co 2 ban ghi'
    Assert-True ($eduOutput -match 'SV002: 1 ban ghi') 'History SV002 co 1 ban ghi'
    Assert-True ($eduOutput -match 'SV999: 0 ban ghi') 'History sinh vien chua nop rong'
    Assert-True ($eduOutput -match 'student_id rong -> Loi RPC: InvalidArgument') 'History student_id rong -> InvalidArgument'

    $sampleBody = '{"assignmentId":1,"studentId":"REST01","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}'
    $sample = Invoke-RestMethod -Method Post -Uri 'http://localhost:5000/api/submissions' -ContentType 'application/json' -Body $sampleBody
    Assert-True ($sample.score -eq 8 -and $sample.grader -eq 'Grading.GrpcService') 'REST -> gRPC tra score 8 va dung grader'

    $shortBody = '{"assignmentId":1,"studentId":"REST02","answerText":"ok"}'
    $short = Invoke-RestMethod -Method Post -Uri 'http://localhost:5000/api/submissions' -ContentType 'application/json' -Body $shortBody
    Assert-True ($short.score -eq 3) 'REST cau tra loi ngan tra 3 diem'

    $missingBody = '{"assignmentId":1,"studentId":"REST03"}'
    $missing = Invoke-RestMethod -Method Post -Uri 'http://localhost:5000/api/submissions' -ContentType 'application/json' -Body $missingBody
    Assert-True ($missing.score -eq 3) 'REST thieu answerText khong 500'

    $badJsonStatus = Get-HttpErrorStatus -Method POST -Uri 'http://localhost:5000/api/submissions' -ContentType 'application/json' -Body '{bad json'
    Assert-True ($badJsonStatus -eq 400) 'JSON hong -> 400'

    $noContentTypeStatus = Get-HttpErrorStatus -Method POST -Uri 'http://localhost:5000/api/submissions' -Body '{"assignmentId":1}'
    Assert-True ($noContentTypeStatus -eq 415) 'Thieu Content-Type -> 415'

    $wrongMethodStatus = Get-HttpErrorStatus -Method GET -Uri 'http://localhost:5000/api/submissions'
    Assert-True ($wrongMethodStatus -eq 405) 'GET /api/submissions -> 405'

    Stop-Process -Id $gradingProcess.Id -ErrorAction SilentlyContinue
    $gradingProcess = $null
    Start-Sleep -Milliseconds 300
    $unavailableStatus = Get-HttpErrorStatus -Method POST -Uri 'http://localhost:5000/api/submissions' -ContentType 'application/json' -Body $sampleBody
    Assert-True ($unavailableStatus -eq 503) 'Grading tat -> REST 503'

    Write-Host ''
    Write-Host "KET QUA: $passed/$total CA PASS" -ForegroundColor Green
    Write-Host 'Day la bo kiem thu bo sung; repository khong co KiemThu/KichBanTest.cs.' -ForegroundColor Yellow
}
finally {
    if (-not $KeepServers) {
        foreach ($process in @($apiProcess, $gradingProcess, $calcProcess)) {
            if ($null -ne $process -and -not $process.HasExited) {
                Stop-Process -Id $process.Id -ErrorAction SilentlyContinue
            }
        }
    }
}
