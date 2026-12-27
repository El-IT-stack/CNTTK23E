param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('CD1', 'CD2', 'PT1', 'PT2', 'PT3a', 'PT3b', 'PT4a', 'PT4b')]
    [string] $Name
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type -AssemblyName System.Windows.Forms

$repoTop = (& git rev-parse --show-toplevel 2>$null).Trim()
if (-not $repoTop) {
    throw 'Hay chay script ben trong clone fork CNTTK23E co thu muc .git.'
}

$shortCommit = (& git rev-parse --short HEAD 2>$null).Trim()
if (-not $shortCommit) {
    throw 'Khong doc duoc commit hash. Hay kiem tra git.'
}

$relativePath = 'Hoàng Thị Kiều Anh - dtc245200107/Bai6'
$proofFolder = Join-Path $PSScriptRoot 'anh'
New-Item -ItemType Directory -Path $proofFolder -Force | Out-Null
$outputPath = Join-Path $proofFolder ($Name + '.png')

Write-Host ''
Write-Host "MINH CHUNG: $Name" -ForegroundColor Cyan
Write-Host "Thu muc: $relativePath"
Write-Host "Commit:  $shortCommit  (git rev-parse --short HEAD)"
Write-Host 'Hay sap xep man hinh de thay ro thao tac va ket qua theo README.' -ForegroundColor Yellow
[void](Read-Host 'Nhan Enter de chup toan man hinh')
Start-Sleep -Milliseconds 1200

$bounds = [System.Windows.Forms.SystemInformation]::VirtualScreen
$shot = New-Object System.Drawing.Bitmap($bounds.Width, $bounds.Height)
$graphics = [System.Drawing.Graphics]::FromImage($shot)
try {
    $graphics.CopyFromScreen($bounds.Left, $bounds.Top, 0, 0, $shot.Size)

    $footerHeight = 56
    $footer = New-Object System.Drawing.Rectangle(0, ($shot.Height - $footerHeight), $shot.Width, $footerHeight)
    $graphics.FillRectangle([System.Drawing.Brushes]::MidnightBlue, $footer)
    $font = New-Object System.Drawing.Font('Consolas', 15, [System.Drawing.FontStyle]::Bold)
    $brush = [System.Drawing.Brushes]::White
    $label = "$Name | $relativePath | commit $shortCommit"
    $graphics.DrawString($label, $font, $brush, 14, ($shot.Height - 43))

    $scale = 1.0
    do {
        if (Test-Path -LiteralPath $outputPath) { Remove-Item -LiteralPath $outputPath -Force }
        if ($scale -ge 0.999) {
            $shot.Save($outputPath, [System.Drawing.Imaging.ImageFormat]::Png)
        }
        else {
            $newWidth = [Math]::Max(1100, [int]($shot.Width * $scale))
            $newHeight = [int]($shot.Height * ($newWidth / [double]$shot.Width))
            $resized = New-Object System.Drawing.Bitmap($newWidth, $newHeight)
            $resizeGraphics = [System.Drawing.Graphics]::FromImage($resized)
            try {
                $resizeGraphics.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
                $resizeGraphics.DrawImage($shot, 0, 0, $newWidth, $newHeight)
                $resized.Save($outputPath, [System.Drawing.Imaging.ImageFormat]::Png)
            }
            finally {
                $resizeGraphics.Dispose()
                $resized.Dispose()
            }
        }

        $scale -= 0.08
        if ((Get-Item -LiteralPath $outputPath).Length -le 1MB) { break }
    } while ($scale -ge 0.60)

    $saved = Get-Item -LiteralPath $outputPath
    if ($saved.Length -gt 1MB) {
        Remove-Item -LiteralPath $outputPath -Force
        throw 'Anh PNG vuot 1 MB ngay ca sau khi thu nho. Hay dung Snipping Tool luu JPG duoi 1 MB va giu nguyen ten ca (CD1.jpg, PT1.jpg...).'
    }

    Write-Host "Da luu anh that: $($saved.FullName) ($([Math]::Round($saved.Length / 1KB)) KB)" -ForegroundColor Green
}
finally {
    $graphics.Dispose()
    $shot.Dispose()
}
