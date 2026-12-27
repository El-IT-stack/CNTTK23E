[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Title,
    [Parameter(Mandatory)][string]$LogPath,
    [Parameter(Mandatory)][string]$OutputPath,
    [int]$DebugPort = 9333
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
if (-not ('CombinedEvidenceWindow' -as [type])) {
Add-Type @'
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
public static class CombinedEvidenceWindow {
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);
    [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hWnd);
    [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    public static IntPtr Find(string fragment) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, lParam) => {
            if (!IsWindowVisible(hWnd)) return true;
            var title = new StringBuilder(1024);
            GetWindowText(hWnd, title, title.Capacity);
            if (title.ToString().IndexOf(fragment, StringComparison.OrdinalIgnoreCase) >= 0) {
                found = hWnd; return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
    public static IntPtr FindProcess(string processName) {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, lParam) => {
            if (!IsWindowVisible(hWnd)) return true;
            uint processId;
            GetWindowThreadProcessId(hWnd, out processId);
            try {
                if (Process.GetProcessById((int)processId).ProcessName.Equals(processName, StringComparison.OrdinalIgnoreCase)) {
                    found = hWnd; return false;
                }
            } catch { }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@
}

$edgePath = 'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe'
if (-not (Test-Path -LiteralPath $edgePath)) { throw 'Khong tim thay Microsoft Edge.' }
$resolvedLog = (Resolve-Path -LiteralPath $LogPath).Path
$absoluteOutput = [IO.Path]::GetFullPath($OutputPath)
$profilePath = Join-Path ([IO.Path]::GetTempPath()) "bai6-edge-evidence-$DebugPort-$PID"
New-Item -ItemType Directory -Path $profilePath -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path -Parent $absoluteOutput) -Force | Out-Null

$edge = Start-Process -FilePath $edgePath -ArgumentList @(
    '--new-window', '--no-first-run', '--disable-notifications',
    '--disable-session-crashed-bubble', '--hide-crash-restore-bubble',
    "--remote-debugging-port=$DebugPort", "--user-data-dir=$profilePath",
    'http://localhost:15672/'
) -PassThru
$webSocket = $null
$terminal = $null

try {
    $page = $null
    for ($attempt = 0; $attempt -lt 60; $attempt++) {
        Start-Sleep -Milliseconds 250
        try {
            $targets = Invoke-RestMethod -Uri "http://127.0.0.1:$DebugPort/json/list" -TimeoutSec 2
            $page = $targets | Where-Object { $_.type -eq 'page' -and $_.url -match 'localhost:15672' } | Select-Object -First 1
            if ($page) { break }
        }
        catch { }
    }
    if (-not $page) { throw 'Khong ket noi duoc Edge DevTools.' }

    $webSocket = [System.Net.WebSockets.ClientWebSocket]::new()
    $webSocket.ConnectAsync([Uri]$page.webSocketDebuggerUrl, [Threading.CancellationToken]::None).GetAwaiter().GetResult() | Out-Null
    $script:messageId = 0
    function Invoke-Cdp {
        param([string]$Method, [hashtable]$Parameters = @{})
        $script:messageId++
        $requestId = $script:messageId
        $payload = @{ id=$requestId; method=$Method; params=$Parameters } | ConvertTo-Json -Depth 20 -Compress
        $bytes = [Text.Encoding]::UTF8.GetBytes($payload)
        $webSocket.SendAsync([ArraySegment[byte]]::new($bytes), [System.Net.WebSockets.WebSocketMessageType]::Text, $true, [Threading.CancellationToken]::None).GetAwaiter().GetResult() | Out-Null
        while ($true) {
            $stream = [IO.MemoryStream]::new()
            try {
                do {
                    $buffer = [byte[]]::new(65536)
                    $received = $webSocket.ReceiveAsync([ArraySegment[byte]]::new($buffer), [Threading.CancellationToken]::None).GetAwaiter().GetResult()
                    $stream.Write($buffer, 0, $received.Count)
                } while (-not $received.EndOfMessage)
                $message = [Text.Encoding]::UTF8.GetString($stream.ToArray()) | ConvertFrom-Json
                if (($message.PSObject.Properties.Name -contains 'id') -and $message.id -eq $requestId) { return $message.result }
            }
            finally { $stream.Dispose() }
        }
    }

    Invoke-Cdp -Method 'Page.enable' | Out-Null
    Invoke-Cdp -Method 'Runtime.enable' | Out-Null
    Start-Sleep -Seconds 1
    $login = @'
(() => {
  const u=document.querySelector('input[name="username"]');
  const p=document.querySelector('input[name="password"]');
  if (!u || !p) return 'already';
  u.value='guest'; p.value='guest';
  u.dispatchEvent(new Event('input',{bubbles:true}));
  p.dispatchEvent(new Event('input',{bubbles:true}));
  const f=u.closest('form'); if (f.requestSubmit) f.requestSubmit(); else f.submit();
  return 'submitted';
})()
'@
    Invoke-Cdp -Method 'Runtime.evaluate' -Parameters @{ expression=$login; returnByValue=$true } | Out-Null
    Start-Sleep -Seconds 2
    Invoke-Cdp -Method 'Runtime.evaluate' -Parameters @{ expression="location.hash='#/queues'; location.href"; returnByValue=$true } | Out-Null
    Start-Sleep -Seconds 3

    $escapedTitle = $Title.Replace("'", "''")
    $escapedLog = $resolvedLog.Replace("'", "''")
    $terminalCommand = @"
`$Host.UI.RawUI.WindowTitle = '$escapedTitle'
mode con cols=105 lines=45 | Out-Null
Clear-Host
Write-Host '$escapedTitle' -ForegroundColor Yellow
Get-Content -LiteralPath '$escapedLog'
Start-Sleep -Seconds 120
"@
    $encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($terminalCommand))
    $terminal = Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoLogo','-NoProfile','-EncodedCommand',$encoded) -PassThru

    $terminalHandle = [IntPtr]::Zero
    $edgeHandle = [IntPtr]::Zero
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        Start-Sleep -Milliseconds 250
        $terminalHandle = [CombinedEvidenceWindow]::Find($Title)
        $edgeHandle = [CombinedEvidenceWindow]::FindProcess('msedge')
        if ($terminalHandle -ne [IntPtr]::Zero -and $edgeHandle -ne [IntPtr]::Zero) { break }
    }
    if ($terminalHandle -eq [IntPtr]::Zero -or $edgeHandle -eq [IntPtr]::Zero) { throw 'Khong tim thay du hai cua so that.' }

    $bounds = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
    $leftWidth = [int]($bounds.Width * 0.48)
    [CombinedEvidenceWindow]::SetWindowPos($terminalHandle, [IntPtr]::Zero, 0, 0, $leftWidth, $bounds.Height, 0x0040) | Out-Null
    [CombinedEvidenceWindow]::SetWindowPos($edgeHandle, [IntPtr]::Zero, $leftWidth, 0, $bounds.Width-$leftWidth, $bounds.Height, 0x0040) | Out-Null
    [CombinedEvidenceWindow]::SetForegroundWindow($edgeHandle) | Out-Null
    Start-Sleep -Seconds 2

    $bitmap = [Drawing.Bitmap]::new($bounds.Width, $bounds.Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $graphics.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $bounds.Size)
        $bitmap.Save($absoluteOutput, [Drawing.Imaging.ImageFormat]::Png)
    }
    finally { $graphics.Dispose(); $bitmap.Dispose() }
    Write-Output "Captured combined evidence: $absoluteOutput"
}
finally {
    if ($webSocket) { $webSocket.Dispose() }
    if ($terminal -and -not $terminal.HasExited) { Stop-Process -Id $terminal.Id -Force -ErrorAction SilentlyContinue }
    if ($edge -and -not $edge.HasExited) { Stop-Process -Id $edge.Id -Force -ErrorAction SilentlyContinue }
}
