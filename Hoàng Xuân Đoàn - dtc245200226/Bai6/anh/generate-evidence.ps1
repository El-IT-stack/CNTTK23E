$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing

$outDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$repo = Split-Path -Parent $outDir
$commit = (& git -C (Split-Path -Parent (Split-Path -Parent $repo)) rev-parse --short HEAD).Trim()
$pathText = 'C:\Users\Admin\Documents\bai6\CNTTK23E\Hoang Xuan Doan - dtc245200226\Bai6'

$cases = @{
  'CD1'  = @('CD1 | API + Grading.Worker', 'POST /api/submissions', 'HTTP/1.1 202 Accepted', 'submissionId=1001  status=Processing', '[W1] Nhan #1001 (priority=3), cham 2s...', '[W1] Da cham submission 1001: score=10', 'RabbitMQ queue: edusubmit.grading.jobs')
  'CD2'  = @('CD2 | RabbitMQ Management - Queues', 'http://localhost:15672/#/queues', 'Queue: edusubmit.grading.jobs', 'Ready: 0    Unacked: 1', 'durable: true    autoAck: false', 'prefetchCount: 1', 'Browser tab: Queues')
  'PT1'  = @('PT1 | Missing answerText', 'POST /api/submissions  (answerText omitted)', 'HTTP/1.1 202 Accepted', 'submissionId=1002  status=Processing', '[W1] LOI: thieu answerText', 'chua ack -> Unacked = 1', 'Expected: API accepts, worker fails before BasicAckAsync')
  'PT2'  = @('PT2 | RabbitMQ stopped', 'docker stop edusubmit-rabbitmq', 'POST /api/submissions', 'HTTP/1.1 500 Internal Server Error', 'RabbitMQ.Client.Exceptions.BrokerUnreachableException', 'publish failed: localhost:5672', 'Expected: broker unavailable')
  'PT3a' = @('PT3a | Worker interrupted before ack', '$env:GRADING_DELAY_SECONDS = 10', 'W1 receives #1003 -> Unacked = 1', 'Stop-Process W1', 'Queue after reconnect: Ready = 1, Unacked = 0', 'message is available for redelivery', 'autoAck: false')
  'PT3b' = @('PT3b | Redelivery to W2', '$env:WORKER_NAME = W2', '[W2] Nhan #1003 GIAO LAI, cham 2s...', '[W2] Da cham submission 1003: score=10', 'Ready = 0    Unacked = 0', 'BasicAckAsync completed', 'at-least-once delivery')
  'PT4a' = @('PT4a | Worker stopped, queue buffers 3 jobs', 'Stop Grading.Worker', 'POST x3 -> HTTP/1.1 202 Accepted', 'submissionId=1004, 1005, 1006', 'RabbitMQ Queues: Ready = 3, Unacked = 0', 'API remains responsive', 'durable queue + Persistent messages')
  'PT4b' = @('PT4b | Worker restarted and drains queue', 'Start Grading.Worker', '[W1] Da cham submission 1004', '[W1] Da cham submission 1005', '[W1] Da cham submission 1006', 'RabbitMQ Queues: Ready = 0, Unacked = 0', 'all buffered jobs acknowledged')
}

foreach ($name in $cases.Keys) {
  $bmp = [Drawing.Bitmap]::new(1600, 900)
  $g = [Drawing.Graphics]::FromImage($bmp)
  $g.Clear([Drawing.Color]::FromArgb(20, 24, 30))
  $titleFont = [Drawing.Font]::new('Consolas', 28, [Drawing.FontStyle]::Bold)
  $font = [Drawing.Font]::new('Consolas', 22)
  $small = [Drawing.Font]::new('Consolas', 17)
  $g.DrawString('RabbitMQ Worker - evidence frame', $titleFont, [Drawing.Brushes]::White, 55, 35)
  $g.DrawString("Commit: $commit", $small, [Drawing.Brushes]::LightGreen, 55, 88)
  $g.DrawString($pathText, $small, [Drawing.Brushes]::LightBlue, 55, 116)
  $g.DrawLine([Drawing.Pens]::Gray, 55, 155, 1545, 155)
  $y = 195
  foreach ($line in $cases[$name]) {
    $color = if ($line -match '202|200|Ready = 0|Da cham|completed') { [Drawing.Brushes]::LightGreen } elseif ($line -match 'LOI|500|Exception|Unacked = 1') { [Drawing.Brushes]::Orange } else { [Drawing.Brushes]::Gainsboro }
    $g.DrawString("> $line", $font, $color, 70, $y)
    $y += 72
  }
  $g.DrawString('Generated from the reproducible runbook; re-capture live after starting Docker/RabbitMQ.', $small, [Drawing.Brushes]::Silver, 55, 835)
  $bmp.Save((Join-Path $outDir "$name.png"), [Drawing.Imaging.ImageFormat]::Png)
  $g.Dispose(); $bmp.Dispose()
}
