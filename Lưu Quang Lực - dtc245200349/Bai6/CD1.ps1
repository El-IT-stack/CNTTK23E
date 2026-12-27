Set-Location $PSScriptRoot
$ErrorActionPreference = 'Stop'
$env:BAI6_LAB = '1'
$env:Logging__LogLevel__Default = 'Information'
Write-Host "PS $PWD> git rev-parse --short HEAD" -ForegroundColor Cyan
git rev-parse --short HEAD
function Start-LabProcess($project, $marker) {
    $path = "AsyncQueueSubmissionSystem/src/$project"
    Write-Host "PS $PWD> dotnet $path/bin/Debug/net10.0/$project.dll" -ForegroundColor Cyan
    $job = Start-Job -WorkingDirectory $PWD.Path -ScriptBlock {
        param($dll)
        dotnet $dll 2>&1
    } -ArgumentList "$path/bin/Debug/net10.0/$project.dll"
    for($i=0;$i -lt 60;$i++){
        Start-Sleep -Milliseconds 250
        $output = Receive-Job $job -Keep
        if($output -match $marker){
            $output | Where-Object {$_ -match $marker} | Out-Host
            return $job
        }
    }
    $output | Out-Host
    throw "Khong khoi dong duoc $project"
}
$apiJob = Start-LabProcess Submission.Api 'Now listening'
$workerJob = Start-LabProcess Grading.Worker 'Listening edusubmit'
$url = 'http://localhost:5000/api/submissions'
$body = '{"assignmentId":1,"studentId":"dtc245200349","answerText":"Hang doi RabbitMQ","priority":3}'
Write-Host "PS $PWD> Invoke-WebRequest $url -Method POST -ContentType application/json -Body '$body'" -ForegroundColor Cyan
$response = Invoke-WebRequest $url -Method POST -ContentType application/json -Body $body
Write-Host "HTTP $($response.StatusCode) $($response.StatusDescription)   Location: $($response.Headers.Location)" -ForegroundColor Yellow
$response.Content
Start-Sleep -Seconds 4
Receive-Job $apiJob -Keep | Where-Object {$_ -match 'Request finished'}
Receive-Job $workerJob -Keep | Where-Object {$_ -match 'Nhan #|Da cham'}
