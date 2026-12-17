param([ValidateSet('BookGraphql','EduSubmit')][string]$Lab = 'BookGraphql')
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
if ($Lab -eq 'BookGraphql') {
    $folder = Join-Path $root 'BookGraphql'
    $solution = Join-Path $folder 'BookGraphql.slnx'
    $api = Join-Path $folder 'src\BookGraphql.Api'
    $client = Join-Path $folder 'src\BookGraphql.Client'
    $port = 5200
} else {
    $folder = Join-Path $root 'EduSubmit\GraphqlSubmissionSystem'
    $solution = Join-Path $folder 'GraphqlSubmissionSystem.slnx'
    $api = Join-Path $folder 'src\Submission.GraphqlApi'
    $client = Join-Path $folder 'src\Submission.GraphqlClient'
    $port = 5000
}
Set-Location $root
$probe = New-Object System.Net.Sockets.TcpClient
try { $probe.Connect('127.0.0.1', $port); $inUse = $true } catch { $inUse = $false } finally { $probe.Dispose() }
if ($inUse) { throw "Port $port dang duoc su dung. Hay dung server cu hoac doi cong truoc khi chay." }
dotnet build $solution -m:1 --tl:off
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
# Interactive windows let the student inspect output and stop the server with Ctrl+C.
$serve = Join-Path $PSScriptRoot 'Serve.ps1'
Start-Process powershell.exe -ArgumentList @('-NoExit','-NoProfile','-ExecutionPolicy','Bypass','-File', ('"' + $serve + '"'), '-Api', ('"' + $api + '"'), '-Port', $port)
$ready = $false
for ($i = 0; $i -lt 60; $i++) {
    try {
        $response = Invoke-WebRequest -UseBasicParsing -Uri "http://127.0.0.1:$port/" -TimeoutSec 1
        if ($response.StatusCode -eq 200) { $ready = $true; break }
    } catch { Start-Sleep -Milliseconds 250 }
}
if (-not $ready) { throw 'Server chua san sang. Xem cua so server de biet loi.' }
dotnet run --no-build --project $client -- "http://127.0.0.1:$port" --benchmark
if ($LASTEXITCODE -ne 0) { throw 'Client failed. Xem thong bao tren man hinh.' }
Write-Host '`nDa chay xong client. Server van mo trong cua so rieng.'
