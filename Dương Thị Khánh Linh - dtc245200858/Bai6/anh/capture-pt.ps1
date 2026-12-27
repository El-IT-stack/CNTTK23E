[CmdletBinding()]
param(
  [Parameter(Mandatory = $true)]
  [ValidateSet('PT1', 'PT2', 'PT3', 'PT4')]
  [string]$Case
)
$ErrorActionPreference = 'Stop'
$evidence = $PSScriptRoot
$bai6 = Split-Path $evidence -Parent
Set-Location $bai6
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

function Show-Header([string]$label) {
  $repo = (& git rev-parse --show-toplevel 2>$null | Select-Object -First 1)
  $commit = (& git rev-parse --short HEAD 2>$null | Select-Object -First 1)
  Write-Host "=== $label ===" -ForegroundColor Cyan
  Write-Host "Thu muc repo: $repo"
  Write-Host "Commit: $commit"
}
function Get-Queue {
  Invoke-RestMethod -Uri 'http://localhost:15672/api/queues/%2F/edusubmit.grading.jobs' -Credential ([pscredential]::new('guest', (ConvertTo-SecureString 'guest' -AsPlainText -Force)))
}
function Show-Queue {
  $q = Get-Queue
  Write-Host "RabbitMQ edusubmit.grading.jobs: Ready=$($q.messages_ready) Unacked=$($q.messages_unacknowledged) Consumers=$($q.consumers)"
  return $q
}
function Submit([string]$body) {
  try {
    $response = Invoke-WebRequest -Uri 'http://localhost:5000/api/submissions' -Method Post -ContentType 'application/json' -Body $body -UseBasicParsing
    Write-Host "HTTP $([int]$response.StatusCode) $($response.Content)"
    return [int]$response.StatusCode
  } catch {
    $response = $_.Exception.Response
    if (-not $response) { throw }
    $reader = [System.IO.StreamReader]::new($response.GetResponseStream())
    try { $content = $reader.ReadToEnd() } finally { $reader.Dispose() }
    $status = [int]$response.StatusCode
    $summary = ($content -split '\r?\n' | Where-Object { $_.Trim() } | Select-Object -First 1).Trim()
    Write-Host "HTTP $status $summary" -ForegroundColor Yellow
    return $status
  }
}
function Start-Grader([string]$name, [int]$delay, [string]$log) {
  $env:WORKER_NAME = $name
  $env:GRADING_DELAY_SECONDS = [string]$delay
  $env:GRADING_AUTO_ACK = 'false'
  Start-Process dotnet -ArgumentList @('AsyncQueueSubmissionSystem/src/Grading.Worker/bin/Debug/net10.0/Grading.Worker.dll') -WorkingDirectory $bai6 -PassThru -RedirectStandardOutput (Join-Path $evidence $log) -RedirectStandardError (Join-Path $evidence ($log + '.err')) -WindowStyle Hidden
}
function Wait-Queue([scriptblock]$condition, [int]$seconds = 30) {
  for ($i = 0; $i -lt ($seconds * 2); $i++) {
    $q = Get-Queue
    if (& $condition $q) { return $q }
    Start-Sleep -Milliseconds 500
  }
  throw "RabbitMQ queue condition timed out after $seconds seconds"
}
function Stop-ExistingGraders {
  $processes = @(Get-Process -Name 'Grading.Worker' -ErrorAction SilentlyContinue)
  if ($processes.Count -gt 0) {
    Write-Host "Dung $($processes.Count) tien trinh Grading.Worker dang co; API khong bi dung." -ForegroundColor Yellow
    foreach ($process in $processes) {
      Stop-Process -Id $process.Id -Force -ErrorAction SilentlyContinue
    }
  }
  for ($i = 0; $i -lt 20; $i++) {
    $q = Get-Queue
    if ($q.consumers -eq 0) { return $q }
    Start-Sleep -Milliseconds 500
  }
  throw 'Van con grading consumer sau khi dung tien trinh Grading.Worker.'
}
function Restore-Broker {
  $state = docker inspect --format '{{.State.Running}}' edusubmit-rabbitmq 2>$null
  $inspectExit = $LASTEXITCODE
  if ($inspectExit -eq 0) {
    if ("$state".Trim() -ne 'true') {
      $startOutput = docker start edusubmit-rabbitmq 2>&1
      $startExit = $LASTEXITCODE
      if ($startExit -ne 0) { throw "Khong the bat lai container: $($startOutput -join ' ')" }
      Write-Host ($startOutput -join ' ')
    }
  } else {
    $runOutput = docker run --name edusubmit-rabbitmq --rm -d -p 5672:5672 -p 15672:15672 rabbitmq:3-management 2>&1
    $runExit = $LASTEXITCODE
    if ($runExit -ne 0) { throw "Khong the tao lai container: $($runOutput -join ' ')" }
    Write-Host ($runOutput -join ' ')
  }
  for ($i = 0; $i -lt 60; $i++) {
    try {
      $null = Invoke-RestMethod -Uri 'http://localhost:15672/api/overview' -Credential ([pscredential]::new('guest', (ConvertTo-SecureString 'guest' -AsPlainText -Force))) -TimeoutSec 2
      Write-Host 'RabbitMQ broker sẵn sàng.' -ForegroundColor Green
      return
    } catch { }
    Start-Sleep -Seconds 1
  }
  throw 'RabbitMQ container da chay nhung broker chua san sang sau 60 giay.'
}
function Capture([string]$name) {
  Show-Header $name
  $path = Join-Path $evidence ($name + '.png')
  $previousWrite = if (Test-Path $path) { (Get-Item $path).LastWriteTimeUtc } else { [DateTime]::MinValue }
  Write-Host "Anh se luu: $path"
  Read-Host 'Kiem tra ket qua tren man hinh, sau do nhan Enter de chup (khong dung dien thoai)' | Out-Null
  $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
  $source = [System.Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
  $graphics = [System.Drawing.Graphics]::FromImage($source)
  $screenAvailable = $true
  try {
    try { $graphics.CopyFromScreen($bounds.Location, [System.Drawing.Point]::Empty, $bounds.Size) }
    catch { $screenAvailable = $false; Write-Warning 'Desktop capture khong kha dung trong phien nay.' }
  } finally { $graphics.Dispose() }
  if (-not $screenAvailable) {
    $source.Dispose()
    Read-Host "Dung Win+Shift+S de chup man hinh, luu de vao $path, roi nhan Enter" | Out-Null
    if (-not (Test-Path $path) -or (Get-Item $path).LastWriteTimeUtc -le $previousWrite) { throw "Chua co anh moi tai $path." }
    if ((Get-Item $path).Length -gt 1MB) { throw "$name.png vuot 1 MB; hay giam do phan giai va chup lai." }
    Write-Host "Da xac nhan anh $path ($((Get-Item $path).Length) bytes)" -ForegroundColor Green
    return
  }
  try {
    $maxWidth = 1600
    $scale = [Math]::Min(1.0, $maxWidth / [double]$source.Width)
    $width = [int]($source.Width * $scale)
    $height = [int]($source.Height * $scale)
    $scaled = [System.Drawing.Bitmap]::new($width, $height)
    $scaledGraphics = [System.Drawing.Graphics]::FromImage($scaled)
    try {
      $scaledGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
      $scaledGraphics.DrawImage($source, 0, 0, $width, $height)
      $scaled.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
      if ((Get-Item $path).Length -gt 1MB) { throw "$name.png vuot 1 MB; hay giam do phan giai man hinh va chup lai." }
      Write-Host "Da luu $path ($((Get-Item $path).Length) bytes)" -ForegroundColor Green
    } finally { $scaledGraphics.Dispose(); $scaled.Dispose() }
  } finally { $source.Dispose() }
}
function Assert-LocalServices {
  Invoke-RestMethod 'http://localhost:5000/' | Out-Null
  Get-Queue | Out-Null
}

$workers = [System.Collections.Generic.List[System.Diagnostics.Process]]::new()
$brokerStopped = $false
try {
  switch ($Case) {
    'PT1' {
      Assert-LocalServices
      Show-Header 'PT1 - POST thieu answerText'
      $status = Submit '{"assignmentId":1,"studentId":"PT1-SV"}'
      if ($status -ne 400) { throw "PT1 can 400, nhan $status." }
      Capture 'PT1'
    }
    'PT2' {
      Assert-LocalServices
      Show-Header 'PT2 - tat RabbitMQ, POST hop le'
      docker stop edusubmit-rabbitmq | Out-Host
      if ($LASTEXITCODE -ne 0) { throw 'Khong the dung container edusubmit-rabbitmq.' }
      $brokerStopped = $true
      $status = Submit '{"assignmentId":2,"studentId":"PT2-SV","answerText":"Bai nop khi broker dung."}'
      if ($status -ne 500) { throw "PT2 can 500, nhan $status." }
      Capture 'PT2'
      Restore-Broker
      $brokerStopped = $false
      Write-Host 'RabbitMQ da khoi dong lai.' -ForegroundColor Green
    }
    'PT3' {
      Assert-LocalServices
      $q0 = Get-Queue
      if ($q0.messages_ready -ne 0 -or $q0.messages_unacknowledged -ne 0) { throw 'Hay de worker xu ly het bai, queue can Ready=0 va Unacked=0 truoc PT3.' }
      $null = Stop-ExistingGraders
      Show-Header 'PT3a - W1 dang cham, Unacked=1'
      $w1 = Start-Grader 'W1' 30 'PT3-W1.log'; $workers.Add($w1)
      Start-Sleep -Seconds 2
      $status = Submit '{"assignmentId":3,"studentId":"PT3-SV","answerText":"Bai dai de giu worker trong luc cham."}'
      if ($status -ne 202) { throw "PT3 can 202, nhan $status." }
      $q = Wait-Queue { param($x) $x.messages_unacknowledged -eq 1 }
      Write-Host "PT3a: Ready=$($q.messages_ready), Unacked=$($q.messages_unacknowledged); dung W1 truoc ACK."
      Capture 'PT3a'
      Stop-Process -Id $w1.Id -Force
      $q = Wait-Queue { param($x) $x.messages_ready -eq 1 -and $x.messages_unacknowledged -eq 0 }
      Write-Host "Sau khi W1 dung: Ready=$($q.messages_ready), Unacked=$($q.messages_unacknowledged); broker dua message ve Ready."
      $w2 = Start-Grader 'W2' 1 'PT3-W2.log'; $workers.Add($w2)
      $q = Wait-Queue { param($x) $x.messages_ready -eq 0 -and $x.messages_unacknowledged -eq 0 } 40
      $log = Join-Path $evidence 'PT3-W2.log'
      for ($i = 0; $i -lt 20 -and -not (Test-Path $log); $i++) { Start-Sleep -Milliseconds 500 }
      Write-Host 'W2 log:'; Get-Content $log -ErrorAction SilentlyContinue
      if (-not (Select-String -Path $log -Pattern 'GIAO LAI' -Quiet)) { throw 'Log W2 chua co GIAO LAI; khong chup anh PT3b.' }
      Write-Host "PT3b: Ready=$($q.messages_ready), Unacked=$($q.messages_unacknowledged); W2 da nhan GIAO LAI va ACK."
      Capture 'PT3b'
    }
    'PT4' {
      Assert-LocalServices
      $q0 = Get-Queue
      if ($q0.messages_ready -ne 0 -or $q0.messages_unacknowledged -ne 0) { throw 'Hay de worker xu ly het bai; queue grading can Ready=0 va Unacked=0 truoc PT4.' }
      $null = Stop-ExistingGraders
      Show-Header 'PT4a - worker tat, 3 bai Ready'
      1..3 | ForEach-Object {
        $payload = @{ assignmentId = 4; studentId = "PT4-SV$_"; answerText = "Bai nop thu $_ khi worker da tat." } | ConvertTo-Json -Compress
        $status = Submit $payload
        if ($status -ne 202) { throw "PT4 can 202 cho moi bai, nhan $status." }
      }
      $q = Wait-Queue { param($x) $x.messages_ready -eq 3 }
      Write-Host "PT4a: Ready=$($q.messages_ready), Unacked=$($q.messages_unacknowledged), Consumers=$($q.consumers)."
      Capture 'PT4a'
      $w = Start-Grader 'W1' 1 'PT4-W1.log'; $workers.Add($w)
      $q = Wait-Queue { param($x) $x.messages_ready -eq 0 -and $x.messages_unacknowledged -eq 0 } 45
      Write-Host 'Worker log:'; Get-Content (Join-Path $evidence 'PT4-W1.log') -ErrorAction SilentlyContinue
      Write-Host "PT4b: Ready=$($q.messages_ready), Unacked=$($q.messages_unacknowledged); da cham ca 3 bai."
      Capture 'PT4b'
    }
  }
} finally {
  foreach ($worker in $workers) { if ($worker -and -not $worker.HasExited) { Stop-Process -Id $worker.Id -Force -ErrorAction SilentlyContinue } }
  Remove-Item Env:WORKER_NAME, Env:GRADING_DELAY_SECONDS, Env:GRADING_AUTO_ACK -ErrorAction SilentlyContinue
  if ($brokerStopped) { Restore-Broker }
}
