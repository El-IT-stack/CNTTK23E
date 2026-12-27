[CmdletBinding()]
param(
  [Parameter(Mandatory=$true)]
  [ValidateSet('CD1','CD2')]
  [string]$Name
)
$ErrorActionPreference = 'Stop'
$evidence = $PSScriptRoot
Set-Location (Split-Path $evidence -Parent)
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms
$repo = (& git rev-parse --show-toplevel 2>$null | Select-Object -First 1)
$commit = (& git rev-parse --short HEAD 2>$null | Select-Object -First 1)
Write-Host "=== $Name ===" -ForegroundColor Cyan
Write-Host "Thu muc repo: $repo"
Write-Host "Commit: $commit"
if ($Name -eq 'CD1') {
  Write-Host 'Hien cac terminal Submission.Api, Grading.Worker va worker; dam bao thay request va log.' -ForegroundColor Yellow
} else {
  Write-Host 'Mo http://localhost:15672/#/queues, dang nhap guest/guest; hien Ready va Unacked.' -ForegroundColor Yellow
}
Read-Host 'Sap xep man hinh, sau do nhan Enter de chup (khong dung dien thoai)' | Out-Null
$path = Join-Path $evidence ($Name + '.png')
$previousWrite = if (Test-Path $path) { (Get-Item $path).LastWriteTimeUtc } else { [DateTime]::MinValue }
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
  if ((Get-Item $path).Length -gt 1MB) { throw "$Name.png vuot 1 MB; hay giam do phan giai va chup lai." }
  Write-Host "Da xac nhan anh $path ($((Get-Item $path).Length) bytes)" -ForegroundColor Green
  return
}
try {
  $scale = [Math]::Min(1.0, 1600 / [double]$source.Width)
  $width = [int]($source.Width * $scale); $height = [int]($source.Height * $scale)
  $scaled = [System.Drawing.Bitmap]::new($width, $height)
  $scaledGraphics = [System.Drawing.Graphics]::FromImage($scaled)
  try {
    $scaledGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $scaledGraphics.DrawImage($source, 0, 0, $width, $height)
    $scaled.Save($path, [System.Drawing.Imaging.ImageFormat]::Png)
    if ((Get-Item $path).Length -gt 1MB) { throw "$Name.png vuot 1 MB; hay giam do phan giai man hinh va chup lai." }
    Write-Host "Da luu $path ($((Get-Item $path).Length) bytes)" -ForegroundColor Green
  } finally { $scaledGraphics.Dispose(); $scaled.Dispose() }
} finally { $source.Dispose() }
