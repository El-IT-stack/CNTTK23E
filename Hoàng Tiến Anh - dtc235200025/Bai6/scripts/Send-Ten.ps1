param([string]$BaseUrl = 'http://localhost:5000')
$ErrorActionPreference = 'Stop'
$results = foreach ($index in 1..10) {
    $body = @{
        assignmentId = 6
        studentId = 'dtc235200025'
        answerText = "Bai thu $index - Hoang Tien Anh - RabbitMQ chia viec cho ba worker."
        priority = 1
    } | ConvertTo-Json
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $response = Invoke-WebRequest -UseBasicParsing -Method Post -Uri "$BaseUrl/api/submissions" -ContentType 'application/json' -Body $body
    $watch.Stop()
    $data = $response.Content | ConvertFrom-Json
    [pscustomobject]@{ SubmissionId = $data.submissionId; StatusCode = [int]$response.StatusCode; ElapsedMs = $watch.ElapsedMilliseconds }
}
$results | Format-Table
