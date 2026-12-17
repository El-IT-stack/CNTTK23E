param([Parameter(Mandatory=$true)][string]$Api,[Parameter(Mandatory=$true)][int]$Port)
$Host.UI.RawUI.WindowTitle = "Bai4 - Server $Port"
dotnet run --no-build --no-launch-profile --project $Api --urls "http://127.0.0.1:$Port"
