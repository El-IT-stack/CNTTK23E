param([ValidateSet('B2','B4')]$Ca='B2')
$ErrorActionPreference='Stop'
Set-Location $PSScriptRoot
if ($Ca -eq 'B2') {
    $apps='EventSubscriber order.*','EventSubscriber user.*','EventSubscriber #','EventPublisher all'
    $dir='PubSubDemo'
} else {
    $apps='Submission.Api','Notification.Api','Grading.Worker','Submission.RealtimeClient'
    $dir='EventDrivenNotificationSystem'
}
dotnet build $dir --tl:off -v:q -p:NuGetAudit=false
if ($LASTEXITCODE) {throw 'Build failed'}
$opts=@('-w','new','-M')
for($i=0;$i -lt 4;$i++) {
    if($i -eq 0){$opts+='new-tab'}
    elseif($i -eq 1){$opts+=@(';','split-pane','-V')}
    elseif($i -eq 2){$opts+=@(';','split-pane','-H')}
    else{$opts+=@(';','move-focus','left',';','split-pane','-H')}
    $opts+=@('--title',"$Ca-$i",'--suppressApplicationTitle','-d',$PSScriptRoot,'pwsh.exe','-NoLogo','-NoProfile','-NoExit','-File','.\CuaSo.ps1')
    $opts+=$apps[$i].Split(' ')
}
wt.exe @opts
