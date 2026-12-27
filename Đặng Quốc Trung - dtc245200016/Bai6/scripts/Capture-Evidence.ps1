[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [string]$Title,

    [Parameter(Mandatory)]
    [string[]]$LogPath,

    [Parameter(Mandatory)]
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

Add-Type -AssemblyName System.Drawing
if (-not ('EvidenceWindow' -as [type])) {
Add-Type @'
using System;
using System.Runtime.InteropServices;
using System.Text;

public static class EvidenceWindow
{
    public delegate bool EnumWindowsProc(IntPtr hWnd, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr hWnd, IntPtr hdcBlt, uint flags);

    [DllImport("user32.dll")]
    public static extern bool ShowWindow(IntPtr hWnd, int command);

    [DllImport("user32.dll")]
    public static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    public static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    public static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int maxCount);

    [DllImport("user32.dll")]
    public static extern bool IsWindowVisible(IntPtr hWnd);

    public static IntPtr FindVisibleWindow(string titleFragment)
    {
        IntPtr found = IntPtr.Zero;
        EnumWindows((hWnd, lParam) =>
        {
            if (!IsWindowVisible(hWnd)) return true;
            var title = new StringBuilder(1024);
            GetWindowText(hWnd, title, title.Capacity);
            if (title.ToString().IndexOf(titleFragment, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                found = hWnd;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }
}
'@
}

$resolvedLogs = foreach ($path in $LogPath) {
    (Resolve-Path -LiteralPath $path).Path
}

$outputDirectory = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}
$absoluteOutput = [IO.Path]::GetFullPath($OutputPath)

$escapedTitle = $Title.Replace("'", "''")
$pathLiterals = ($resolvedLogs | ForEach-Object { "'" + $_.Replace("'", "''") + "'" }) -join ', '
$displayCommand = @"
`$Host.UI.RawUI.WindowTitle = '$escapedTitle'
mode con cols=150 lines=42 | Out-Null
Clear-Host
Write-Host '====================================================================' -ForegroundColor Cyan
Write-Host '$escapedTitle' -ForegroundColor Yellow
Write-Host 'Ket qua chay that - $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')' -ForegroundColor Green
Write-Host '====================================================================' -ForegroundColor Cyan
Get-Content -LiteralPath @($pathLiterals)
Write-Host '====================================================================' -ForegroundColor Cyan
Start-Sleep -Seconds 120
"@
$encodedCommand = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($displayCommand))

$startParameters = @{
    FilePath = 'powershell.exe'
    ArgumentList = @('-NoLogo', '-NoProfile', '-EncodedCommand', $encodedCommand)
    PassThru = $true
}
$process = Start-Process @startParameters

try {
    $handle = [IntPtr]::Zero
    for ($attempt = 0; $attempt -lt 40; $attempt++) {
        Start-Sleep -Milliseconds 250
        $process.Refresh()
        $handle = $process.MainWindowHandle
        if ($handle -eq [IntPtr]::Zero) {
            $handle = [EvidenceWindow]::FindVisibleWindow($Title)
        }
        if ($handle -ne [IntPtr]::Zero) { break }
    }
    if ($handle -eq [IntPtr]::Zero) {
        throw "Khong tim thay cua so PowerShell cho: $Title"
    }

    [EvidenceWindow]::ShowWindow($handle, 3) | Out-Null
    [EvidenceWindow]::SetForegroundWindow($handle) | Out-Null
    Start-Sleep -Milliseconds 800

    $rect = [EvidenceWindow+RECT]::new()
    if (-not [EvidenceWindow]::GetWindowRect($handle, [ref]$rect)) {
        throw "Khong doc duoc kich thuoc cua so: $Title"
    }
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -lt 100 -or $height -lt 100) {
        throw "Kich thuoc cua so khong hop le: ${width}x${height}"
    }

    $bitmap = [System.Drawing.Bitmap]::new($width, $height)
    $graphics = [System.Drawing.Graphics]::FromImage($bitmap)
    try {
        $hdc = $graphics.GetHdc()
        try {
            $printed = [EvidenceWindow]::PrintWindow($handle, $hdc, 2)
        }
        finally {
            $graphics.ReleaseHdc($hdc)
        }

        if (-not $printed) {
            $graphics.CopyFromScreen($rect.Left, $rect.Top, 0, 0, $bitmap.Size)
        }
        $bitmap.Save($absoluteOutput, [System.Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }
}
finally {
    if (-not $process.HasExited) {
        Stop-Process -Id $process.Id -Force
        Wait-Process -Id $process.Id -ErrorAction SilentlyContinue
    }
}

$image = [System.Drawing.Image]::FromFile($absoluteOutput)
try {
    if ($image.Width -lt 100 -or $image.Height -lt 100) {
        throw "Anh co kich thuoc khong hop le: $($image.Width)x$($image.Height)"
    }
    Write-Output "Captured $absoluteOutput ($($image.Width)x$($image.Height))"
}
finally {
    $image.Dispose()
}
