# Chạy sau khi ba dịch vụ EduSubmit sẵn sàng. Không dừng/khởi động dịch vụ.
. "$PSScriptRoot\env.ps1"
Add-Type -AssemblyName System.Net.Http
$client = New-Object System.Net.Http.HttpClient
$client.Timeout = [TimeSpan]::FromSeconds(20)
function Send-Case([string]$Name, [string]$Method, [string]$Url, [int]$Expected, [string]$Body) {
    $request = New-Object System.Net.Http.HttpRequestMessage
    $request.Method = New-Object System.Net.Http.HttpMethod($Method)
    $request.RequestUri = [Uri]$Url
    if ($null -ne $Body -and $Body.Length -gt 0) {
        $request.Content = New-Object System.Net.Http.StringContent($Body, [Text.Encoding]::UTF8, 'application/json')
    }
    try {
        $response = $client.SendAsync($request).GetAwaiter().GetResult()
        try {
            $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            $actual = [int]$response.StatusCode
            Write-Host "$Name : HTTP $actual (expected $Expected) $content"
            if ($actual -ne $Expected) { throw "$Name FAIL: HTTP $actual" }
            return $content
        } finally { $response.Dispose() }
    } finally { $request.Dispose() }
}
try {
    $null = Send-Case 'Ca 1' GET 'http://localhost:5200/' 200
    $root = Send-Case 'Ca 2' GET 'http://localhost:5300/' 200 | ConvertFrom-Json
    if ($root.student -ne 'dtc235200025') { throw 'Sai MSSV' }
    $answer = 'Su kien la mot su that da xay ra, publisher khong biet ai nhan.'
    $body = @{ assignmentId = 1; studentId = 'dtc235200025'; answerText = $answer } | ConvertTo-Json -Compress
    $accepted = Send-Case 'Ca 3' POST 'http://localhost:5200/api/submissions' 202 $body | ConvertFrom-Json
    if ($accepted.status -ne 'Processing') { throw 'Ca 3 sai status' }
    $id = $accepted.submissionId
    $status = Send-Case 'Ca 4' GET "http://localhost:5200/api/submissions/$id" 200 | ConvertFrom-Json
    if ($status.status -ne 'Processing') { throw 'Ca 4 sai status' }
    # Đợi xử lý 2 giây, thêm thời gian cho hàng đợi còn job của những lần demo trước.
    Start-Sleep -Seconds 5
    $notification = Send-Case 'Ca 5' GET "http://localhost:5300/api/submissions/$id/notifications" 200 | ConvertFrom-Json
    if ($notification.status -ne 'Graded' -or $notification.score -ne 8 -or $notification.studentId -ne 'dtc235200025') { throw 'Ca 5 sai ket qua' }
    $null = Send-Case 'Ca 6' GET 'http://localhost:5300/api/submissions/99999/notifications' 404
    $null = Send-Case 'Ca 7' GET 'http://localhost:5200/api/submissions/99999' 404
    $null = Send-Case 'Ca 8' POST 'http://localhost:5200/api/submissions' 400 '{"assignmentId":1,"studentId":'
    $hub = Send-Case 'Ca 9' POST 'http://localhost:5300/hubs/submissions/negotiate?negotiateVersion=1' 200 | ConvertFrom-Json
    if (-not $hub.connectionId) { throw 'Ca 9 thieu connectionId' }
    Write-Host "PASS 9 ca HTTP. SubmissionId=$id. SignalR push: chay RealtimeClient de kiem tra rieng."
} finally { $client.Dispose() }
