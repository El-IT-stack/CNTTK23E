[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$OutputPath,

    [string]$Route = '#/queues',

    [int]$DebugPort = 9223
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$edgePath = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
if (-not (Test-Path -LiteralPath $edgePath)) {
    throw "Khong tim thay Microsoft Edge: $edgePath"
}

$workspace = Split-Path -Parent $PSScriptRoot
$profilePath = Join-Path $workspace 'tmp\edge-rabbitmq-cdp'
New-Item -ItemType Directory -Path $profilePath -Force | Out-Null
$absoluteOutput = [IO.Path]::GetFullPath($OutputPath)
New-Item -ItemType Directory -Path (Split-Path -Parent $absoluteOutput) -Force | Out-Null

$edgeArguments = @(
    '--headless=new',
    '--disable-gpu',
    '--hide-scrollbars',
    '--window-size=1600,1000',
    "--remote-debugging-port=$DebugPort",
    "--user-data-dir=`"$profilePath`"",
    'http://localhost:15672/'
)
$edgeStart = @{
    FilePath = $edgePath
    ArgumentList = $edgeArguments
    WindowStyle = 'Hidden'
    PassThru = $true
}
$edge = Start-Process @edgeStart

$webSocket = $null
try {
    $page = $null
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        Start-Sleep -Milliseconds 250
        try {
            $targets = Invoke-RestMethod -Uri "http://127.0.0.1:$DebugPort/json/list" -TimeoutSec 2
            $page = $targets | Where-Object { $_.type -eq 'page' } | Select-Object -First 1
            if ($page) { break }
        }
        catch {
            # Edge is still starting.
        }
    }
    if (-not $page) { throw 'Khong ket noi duoc Edge DevTools.' }

    $webSocket = [System.Net.WebSockets.ClientWebSocket]::new()
    $webSocket.ConnectAsync(
        [Uri]$page.webSocketDebuggerUrl,
        [Threading.CancellationToken]::None).GetAwaiter().GetResult() | Out-Null
    $script:cdpMessageId = 0

    function Invoke-Cdp {
        param(
            [Parameter(Mandatory)][string]$Method,
            [hashtable]$Parameters = @{}
        )

        $script:cdpMessageId++
        $requestId = $script:cdpMessageId
        $payload = @{ id = $requestId; method = $Method; params = $Parameters } |
            ConvertTo-Json -Depth 20 -Compress
        $bytes = [Text.Encoding]::UTF8.GetBytes($payload)
        $segment = [ArraySegment[byte]]::new($bytes)
        $webSocket.SendAsync(
            $segment,
            [System.Net.WebSockets.WebSocketMessageType]::Text,
            $true,
            [Threading.CancellationToken]::None).GetAwaiter().GetResult() | Out-Null

        while ($true) {
            $stream = [IO.MemoryStream]::new()
            try {
                do {
                    $buffer = [byte[]]::new(65536)
                    $result = $webSocket.ReceiveAsync(
                        [ArraySegment[byte]]::new($buffer),
                        [Threading.CancellationToken]::None).GetAwaiter().GetResult()
                    $stream.Write($buffer, 0, $result.Count)
                } while (-not $result.EndOfMessage)

                $message = [Text.Encoding]::UTF8.GetString($stream.ToArray()) | ConvertFrom-Json
                if (($message.PSObject.Properties.Name -contains 'id') -and
                    $message.id -eq $requestId) {
                    if ($message.PSObject.Properties.Name -contains 'error') {
                        throw "CDP $Method failed: $($message.error.message)"
                    }
                    return $message.result
                }
            }
            finally {
                $stream.Dispose()
            }
        }
    }

    Invoke-Cdp -Method 'Page.enable' | Out-Null
    Invoke-Cdp -Method 'Runtime.enable' | Out-Null
    Start-Sleep -Seconds 1

    $loginScript = @'
(() => {
  const username = document.querySelector('input[name="username"]');
  const password = document.querySelector('input[name="password"]');
  if (!username || !password) return 'login-fields-not-found';
  username.value = 'guest';
  password.value = 'guest';
  username.dispatchEvent(new Event('input', { bubbles: true }));
  password.dispatchEvent(new Event('input', { bubbles: true }));
  const form = username.closest('form');
  if (form && form.requestSubmit) form.requestSubmit();
  else if (form) form.submit();
  return 'login-submitted';
})()
'@
    $loginResult = Invoke-Cdp -Method 'Runtime.evaluate' -Parameters @{
        expression = $loginScript
        returnByValue = $true
        awaitPromise = $true
    }
    if ($loginResult.result.value -ne 'login-submitted') {
        throw "Dang nhap RabbitMQ Management that bai: $($loginResult.result.value)"
    }
    Start-Sleep -Seconds 2

    $routeLiteral = $Route.Replace("'", "\'")
    Invoke-Cdp -Method 'Runtime.evaluate' -Parameters @{
        expression = "location.hash='$routeLiteral'; location.href"
        returnByValue = $true
    } | Out-Null
    Start-Sleep -Seconds 2

    $bodyResult = Invoke-Cdp -Method 'Runtime.evaluate' -Parameters @{
        expression = 'document.body.innerText'
        returnByValue = $true
    }
    $bodyText = [string]$bodyResult.result.value
    if ($bodyText -notmatch 'RabbitMQ|Overview|Queues') {
        throw "Giao dien RabbitMQ Management khong tai dung: $bodyText"
    }

    $screenshot = Invoke-Cdp -Method 'Page.captureScreenshot' -Parameters @{
        format = 'png'
        fromSurface = $true
        captureBeyondViewport = $false
    }
    [IO.File]::WriteAllBytes($absoluteOutput, [Convert]::FromBase64String($screenshot.data))
    Write-Output "Captured RabbitMQ Management: $absoluteOutput"
}
finally {
    if ($webSocket) {
        $webSocket.Dispose()
    }
    if (-not $edge.HasExited) {
        Stop-Process -Id $edge.Id -Force
        Wait-Process -Id $edge.Id -ErrorAction SilentlyContinue
    }
}
