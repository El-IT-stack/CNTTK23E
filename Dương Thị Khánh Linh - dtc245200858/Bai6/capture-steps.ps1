[CmdletBinding()]
param([switch]$CaptureDesktop)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$evidence = Join-Path $root 'anh'
New-Item -ItemType Directory -Force $evidence | Out-Null
function Save-Step([string]$name, [scriptblock]$action) {
  $path = Join-Path $evidence ($name + '.txt')
  "[$(Get-Date -Format o)] $name" | Set-Content $path
  try { & $action *>&1 | Tee-Object -FilePath $path -Append }
  catch { $_ | Tee-Object -FilePath $path -Append; throw }
}
function Start-LoggedProcess([string]$name, [string[]]$arguments) {
  Start-Process dotnet -ArgumentList $arguments -WorkingDirectory $root -PassThru -RedirectStandardOutput (Join-Path $evidence ($name + '.out.txt')) -RedirectStandardError (Join-Path $evidence ($name + '.err.txt')) -NoNewWindow
}
function Stop-LoggedProcess($process) {
  if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id -Force }
}
function Invoke-Submission([string]$json) {
  Add-Type -AssemblyName System.Net.Http
  $client = [System.Net.Http.HttpClient]::new()
  try {
    $content = [System.Net.Http.StringContent]::new($json,[System.Text.Encoding]::UTF8,'application/json')
    $response = $client.PostAsync('http://localhost:5000/api/submissions',$content).GetAwaiter().GetResult()
    "HTTP $([int]$response.StatusCode) $($response.Content.ReadAsStringAsync().GetAwaiter().GetResult())"
  } finally { $client.Dispose() }
}
Save-Step 'buoc1-rabbitmq-ready' {
  docker exec edusubmit-rabbitmq rabbitmq-diagnostics -q ping
  $overview = Invoke-RestMethod -Uri 'http://localhost:15672/api/overview' -Credential ([pscredential]::new('guest',(ConvertTo-SecureString 'guest' -AsPlainText -Force)))
  "Management reachable; RabbitMQ $($overview.rabbitmq_version)"
}
Save-Step 'buoc2-build' {
  dotnet build (Join-Path $root 'TaskQueueDemo/TaskQueueDemo.slnx')
  if ($LASTEXITCODE) { throw 'TaskQueueDemo build failed' }
  dotnet build (Join-Path $root 'AsyncQueueSubmissionSystem/AsyncQueueSubmissionSystem.slnx')
  if ($LASTEXITCODE) { throw 'AsyncQueueSubmissionSystem build failed' }
}
$worker = $null; $api = $null; $eduWorkers = [System.Collections.ArrayList]::new(); $taskWorker = $null
try {
  Save-Step 'edusubmit-202-ready' {
    $env:GRADING_DELAY_SECONDS = '1'
    $worker = Start-LoggedProcess 'grading-worker' @('AsyncQueueSubmissionSystem/src/Grading.Worker/bin/Debug/net10.0/Grading.Worker.dll')
    $api = Start-LoggedProcess 'submission-api' @('AsyncQueueSubmissionSystem/src/Submission.Api/bin/Debug/net10.0/Submission.Api.dll')
    $ready = $false
    for ($i=0; $i -lt 30; $i++) { try { Invoke-RestMethod 'http://localhost:5000/' | Out-Null; $ready=$true; break } catch { Start-Sleep -Milliseconds 500 } }
    if (-not $ready) { throw 'Submission.Api did not start on port 5000' }
    'GET /'; Invoke-RestMethod 'http://localhost:5000/'
    'Valid priority=3'; Invoke-Submission '{"assignmentId":2,"studentId":"SV002","answerText":"Tra loi day du cho bai tap","priority":3}'
    'Invalid priority=9'; Invoke-Submission '{"assignmentId":1,"studentId":"SV001","answerText":"Noi dung","priority":9}'
    'Missing answerText'; Invoke-Submission '{"assignmentId":1,"studentId":"SV001"}'
    'Malformed JSON'; Invoke-Submission '{"assignmentId":1,'
    Start-Sleep -Seconds 3
    Stop-LoggedProcess $api; $api=$null
    Stop-LoggedProcess $worker; $worker=$null
  }
  Save-Step 'edusubmit-worker-cham' { Get-Content (Join-Path $evidence 'grading-worker.out.txt') }
  Save-Step 'edusubmit-3-worker-bt2' {
    $api = Start-LoggedProcess 'submission-api-bt2' @('AsyncQueueSubmissionSystem/src/Submission.Api/bin/Debug/net10.0/Submission.Api.dll')
    for ($i=0; $i -lt 30; $i++) { try { Invoke-RestMethod 'http://localhost:5000/' | Out-Null; break } catch { Start-Sleep -Milliseconds 500 } }
    foreach ($name in @('W1','W2','W3')) {
      $env:WORKER_NAME=$name; $env:GRADING_DELAY_SECONDS='1'
      $null = $eduWorkers.Add((Start-LoggedProcess -name ("worker-" + $name) -arguments @('AsyncQueueSubmissionSystem/src/Grading.Worker/bin/Debug/net10.0/Grading.Worker.dll')))
    }
    Start-Sleep -Seconds 2
    1..10 | ForEach-Object {
      $payload = @{ assignmentId=1; studentId=('SV{0:D2}' -f $_); answerText=('Tra loi bai tap so {0}' -f $_) } | ConvertTo-Json -Compress
      Invoke-Submission $payload
    }
    Start-Sleep -Seconds 6
    foreach ($p in $eduWorkers) { Stop-LoggedProcess $p }
    $eduWorkers=@()
    Stop-LoggedProcess $api; $api=$null
    foreach ($name in @('W1','W2','W3')) { "=== $name ==="; Get-Content (Join-Path $evidence ("worker-" + $name + '.out.txt')) }
  }
  Save-Step 'taskqueue-sender-worker' {
    $taskWorker = Start-LoggedProcess 'task-processor' @('TaskQueueDemo/src/TaskProcessor/bin/Debug/net10.0/TaskProcessor.dll')
    dotnet run --no-build --project (Join-Path $root 'TaskQueueDemo/src/MessageSender')
    Start-Sleep -Seconds 2
    'Temporary error redelivery'; dotnet run --no-build --project (Join-Path $root 'TaskQueueDemo/src/MessageSender') -- tam-thoi
    Start-Sleep -Seconds 2
    'Malformed JSON dead-letter behavior'; dotnet run --no-build --project (Join-Path $root 'TaskQueueDemo/src/MessageSender') -- hong
    Start-Sleep -Seconds 2
    Stop-LoggedProcess $taskWorker; $taskWorker=$null
    Get-Content (Join-Path $evidence 'task-processor.out.txt')
  }
  Save-Step 'edusubmit-giao-lai-bt3' { 'Inspect task-processor.out.txt: the temporary failure is nacked with requeue=true on first delivery and then processed after redelivery.' }
} finally {
  Stop-LoggedProcess $api; Stop-LoggedProcess $worker; Stop-LoggedProcess $taskWorker
  foreach ($p in $eduWorkers) { Stop-LoggedProcess $p }
  Remove-Item Env:WORKER_NAME -ErrorAction SilentlyContinue
  Remove-Item Env:GRADING_DELAY_SECONDS -ErrorAction SilentlyContinue
}
if ($CaptureDesktop) {
  Add-Type -AssemblyName System.Drawing
  Add-Type -AssemblyName System.Windows.Forms
  $names=@('buoc1-rabbitmq-ready','buoc2-build','taskqueue-sender-worker','edusubmit-202-ready','edusubmit-worker-cham','edusubmit-3-worker-bt2','edusubmit-giao-lai-bt3')
  foreach ($name in $names) {
    Read-Host "Stage desktop for $name, then press Enter to capture" | Out-Null
    $bounds=[System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $bitmap=[System.Drawing.Bitmap]::new($bounds.Width,$bounds.Height)
    $graphics=[System.Drawing.Graphics]::FromImage($bitmap)
    $graphics.CopyFromScreen($bounds.Location,[System.Drawing.Point]::Empty,$bounds.Size)
    $bitmap.Save((Join-Path $evidence ($name+'.png')),[System.Drawing.Imaging.ImageFormat]::Png)
    $graphics.Dispose(); $bitmap.Dispose()
  }
}

