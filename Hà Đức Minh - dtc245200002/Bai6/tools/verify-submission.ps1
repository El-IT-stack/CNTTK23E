param(
    [string]$Root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
)

Set-Location -LiteralPath $Root

$projectCount = (Get-ChildItem src -Recurse -Filter *.csproj -File).Count
$requestCount = (Select-String -Path requests.http -Pattern '^### ' | Measure-Object).Count
$requiredImages = 'CD1.png','CD2.png','PT1.png','PT2.png','PT3a.png','PT3b.png','PT4a.png','PT4b.png'
$trackedBuild = git ls-files | Where-Object { $_ -match '(^|/)(bin|obj)/' }
$missingImages = @()

Write-Host "Project files: $projectCount"
Write-Host "Request cases: $requestCount"
Write-Host "Commit: $(git rev-parse --short HEAD)"

if ($projectCount -lt 4) { throw 'Thiếu project.' }
if ($requestCount -lt 8) { throw 'requests.http phải có ít nhất 8 ca.' }
if ($trackedBuild) { throw "Có bin/obj bị theo dõi: $($trackedBuild -join ', ')" }

foreach ($image in $requiredImages) {
    $path = Join-Path $Root "anh\$image"
    if (-not (Test-Path -LiteralPath $path)) {
        $missingImages += $image
        continue
    }

    $size = (Get-Item -LiteralPath $path).Length
    if ($size -gt 1MB) { throw "$image lớn hơn 1 MB." }
}

if ($missingImages.Count -gt 0) {
    throw "Thiếu ảnh minh chứng: $($missingImages -join ', '). Chưa được tạo PR."
}

Write-Host 'Kiểm tra cấu trúc hoàn tất.'

