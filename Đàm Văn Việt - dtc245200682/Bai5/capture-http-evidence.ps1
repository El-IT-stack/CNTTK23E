param([switch]$GradingDown)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Net.Http
$http = [System.Net.Http.HttpClient]::new()
$http.Timeout = [TimeSpan]::FromSeconds(15)
$lines = [System.Collections.Generic.List[string]]::new()

function Show-Line([string]$value) {
    Write-Host $value
    $lines.Add($value)
}

function Show-Request([string]$label, [string]$method, [string]$path, [string]$body, [int]$expected) {
    Show-Line "`n=== $label ==="
    Show-Line "$method http://localhost:5000$path"
    if ($body) { Show-Line $body }
    $request = [System.Net.Http.HttpRequestMessage]::new([System.Net.Http.HttpMethod]::new($method), "http://localhost:5000$path")
    $response = $null
    try {
        if ($body) {
            $request.Content = [System.Net.Http.StringContent]::new($body, [System.Text.Encoding]::UTF8, 'application/json')
        }
        $response = $http.SendAsync($request).GetAwaiter().GetResult()
        $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        Show-Line "HTTP $([int]$response.StatusCode) $($response.ReasonPhrase)"
        Show-Line $content
        if ([int]$response.StatusCode -eq $expected) { Show-Line "PASS: expected HTTP $expected" }
        else { Show-Line "FAIL: expected HTTP $expected" }
    }
    finally {
        if ($null -ne $response) { $response.Dispose() }
        $request.Dispose()
    }
}

try {
    Show-Line "Manual HTTP evidence - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss zzz')"
    if ($GradingDown) {
        Show-Request 'R06 - Grading stopped; API still running' 'POST' '/api/submissions' '{"assignmentId":1,"studentId":"SV001","answerText":"ok"}' 503
    }
    else {
        Show-Request 'R01 - API running' 'GET' '/' '' 200
        Show-Request 'R02 - Valid submission, expect score 8' 'POST' '/api/submissions' '{"assignmentId":1,"studentId":"SV001","answerText":"gRPC dung hop dong .proto de tao client stub va server stub."}' 200
        Show-Request 'R03 - Short answer, expect score 3' 'POST' '/api/submissions' '{"assignmentId":1,"studentId":"SV001","answerText":"ok"}' 200
        Show-Request 'R04 - Missing answerText' 'POST' '/api/submissions' '{"assignmentId":1,"studentId":"SV001"}' 400
        Show-Request 'R05 - Malformed JSON' 'POST' '/api/submissions' '{"assignmentId":1,' 400
        Show-Request 'R13 - BT1 history of SV001' 'GET' '/api/submissions/history/SV001' '' 200
    }
}
finally {
    $http.Dispose()
    $evidenceDir = Join-Path $PSScriptRoot 'evidence'
    New-Item -ItemType Directory -Path $evidenceDir -Force | Out-Null
    $mode = if ($GradingDown) { '503' } else { 'rest' }
    $logPath = Join-Path $evidenceDir "manual-http-$mode-$(Get-Date -Format 'yyyyMMdd-HHmmss').txt"
    $lines | Set-Content -LiteralPath $logPath -Encoding UTF8
    Write-Host "`nSaved log: $logPath"
}
