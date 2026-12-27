. "$PSScriptRoot\env.ps1"
$buildArguments = @()
# Máy hiện tại có sẵn các gói này; dùng cache để không phụ thuộc kết nối NuGet.
if ((Test-Path "$env:NUGET_PACKAGES\rabbitmq.client\7.2.2\rabbitmq.client.7.2.2.nupkg") -and
    (Test-Path "$env:NUGET_PACKAGES\microsoft.aspnetcore.signalr.client\10.0.0\microsoft.aspnetcore.signalr.client.10.0.0.nupkg")) {
    $buildArguments = @('--source', $env:NUGET_PACKAGES, '-p:NuGetAudit=false')
}
foreach ($solution in @('PubSubDemo\PubSubDemo.slnx', 'EventDrivenNotificationSystem\EventDrivenNotificationSystem.slnx')) {
    dotnet build $solution @buildArguments
    if ($LASTEXITCODE -ne 0) { throw "Build that bai: $solution" }
}
