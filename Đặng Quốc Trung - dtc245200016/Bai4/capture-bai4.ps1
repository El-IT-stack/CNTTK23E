[CmdletBinding()]
param([switch]$InCaptureConsole, [string]$RunReport)

$ErrorActionPreference = 'Stop'
if (-not $InCaptureConsole) {
    $reportPath = Join-Path ([IO.Path]::GetTempPath()) ("bai4-capture-" + [Guid]::NewGuid() + '.txt')
    $launch = @{
        FilePath = "$env:SystemRoot\System32\conhost.exe"
        ArgumentList = 'powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "{0}" -InCaptureConsole -RunReport "{1}"' -f $PSCommandPath, $reportPath
        WorkingDirectory = $PSScriptRoot
        WindowStyle = 'Maximized'
        PassThru = $true
        Wait = $true
    }
    try {
        $capture = Start-Process @launch
        if (-not (Test-Path -LiteralPath $reportPath)) {
            throw "Console exited (code $($capture.ExitCode)) without a capture report."
        }
        $report = Get-Content -LiteralPath $reportPath -Raw
        if ($report -notmatch '^Saved and verified 17 PNGs\.') { throw $report }
        $report.TrimEnd()
    }
    finally {
        if (Test-Path -LiteralPath $reportPath) { Remove-Item -LiteralPath $reportPath }
    }
    return
}

Set-Location -LiteralPath $PSScriptRoot
$outputDir = Join-Path $PSScriptRoot 'anh'
$newline = [Environment]::NewLine
[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false)
Add-Type -AssemblyName System.Drawing, System.Net.Http
Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;

public static class Bai4CaptureWindow {
    [StructLayout(LayoutKind.Sequential)]
    public struct Rect { public int Left, Top, Right, Bottom; }
    [DllImport("kernel32.dll")] public static extern IntPtr GetConsoleWindow();
    [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr window);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr window, out Rect rect);
    [DllImport("user32.dll")]
    public static extern bool PrintWindow(IntPtr window, IntPtr target, uint flags);
}
'@

function Assert-Result($Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Save-Evidence([string]$Name, [string[]]$Lines) {
    $null = [Bai4CaptureWindow]::SetProcessDPIAware()
    $window = [Bai4CaptureWindow]::GetConsoleWindow()
    Assert-Result ($window -ne [IntPtr]::Zero -and [Bai4CaptureWindow]::IsWindowVisible($window)) (
        'A visible Windows console is required. Run from the unlocked desktop.')
    $Host.UI.RawUI.WindowTitle = "Bai 4 | $Name"
    $size = $Host.UI.RawUI.WindowSize
    $usedRows = 2
    foreach ($line in $Lines) {
        $usedRows += [Math]::Max(1, [Math]::Ceiling($line.Length / [double]$size.Width))
    }
    Assert-Result ($usedRows -lt $size.Height) "Output will not fit in the console: $Name"

    Clear-Host
    foreach ($line in $Lines) { Write-Host $line }
    Start-Sleep -Milliseconds 400
    $rect = New-Object Bai4CaptureWindow+Rect
    Assert-Result ([Bai4CaptureWindow]::GetWindowRect($window, [ref]$rect)) 'Cannot read console bounds.'
    $consoleRect = [Drawing.Rectangle]::FromLTRB($rect.Left, $rect.Top, $rect.Right, $rect.Bottom)
    Assert-Result ($consoleRect.Width -gt 500 -and $consoleRect.Height -gt 300) 'Console is too small.'

    $path = Join-Path $outputDir "$Name.png"
    $bitmap = [Drawing.Bitmap]::new($consoleRect.Width, $consoleRect.Height)
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    try {
        $target = $graphics.GetHdc()
        try { $rendered = [Bai4CaptureWindow]::PrintWindow($window, $target, 2) }
        finally { $graphics.ReleaseHdc($target) }
        Assert-Result $rendered 'Cannot capture the console window.'
        $colors = [Collections.Generic.HashSet[int]]::new()
        for ($y = 48; $y -lt [Math]::Min(500, $bitmap.Height); $y += 4) {
            for ($x = 24; $x -lt [Math]::Min(1000, $bitmap.Width); $x += 4) {
                $null = $colors.Add($bitmap.GetPixel($x, $y).ToArgb())
            }
        }
        Assert-Result ($colors.Count -ge 8) "Capture appears blank: $Name"
        $bitmap.Save($path, [Drawing.Imaging.ImageFormat]::Png)
    }
    finally {
        $graphics.Dispose()
        $bitmap.Dispose()
    }

    $image = [Drawing.Image]::FromFile($path)
    try {
        Assert-Result ($image.RawFormat.Guid -eq [Drawing.Imaging.ImageFormat]::Png.Guid -and
            (Get-Item -LiteralPath $path).Length -gt 0) "Invalid PNG: $Name"
    }
    finally { $image.Dispose() }
    $captured.Add("$Name.png")
}

function Read-HttpCases([string]$File) {
    foreach ($block in ((Get-Content -LiteralPath $File -Raw) -split '(?m)^### ')) {
        if ($block -notmatch '(?m)^(GET|POST) \{\{baseUrl\}\}(\S+)\r?$') { continue }
        $method = $Matches[1]
        $path = $Matches[2]
        $parts = $block.Trim() -split '\r?\n\r?\n', 2
        $title = ($parts[0] -split '\r?\n')[0]
        if ($title -notmatch '^(\d+)\. .*?\b(200|400|405|415)\b') {
            throw "Missing case number or expected status: $title"
        }
        [pscustomobject]@{
            Number = [int]$Matches[1]
            Expected = [int]$Matches[2]
            Title = $title
            Method = $method
            Path = $path
            Body = $(if ($parts.Count -eq 2) { $parts[1] })
            JsonType = ($parts[0] -match '(?m)^Content-Type: application/json\r?$')
        }
    }
}

function Send-HttpCase([string]$Base, $Case) {
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Case.Method), "$Base$($Case.Path)")
    try {
        if ($Case.Method -eq 'POST') {
            $request.Content = [Net.Http.ByteArrayContent]::new([Text.Encoding]::UTF8.GetBytes($Case.Body))
            if ($Case.JsonType) {
                $request.Content.Headers.ContentType = [Net.Http.Headers.MediaTypeHeaderValue]::new('application/json')
            }
        }
        $response = $http.SendAsync($request).GetAwaiter().GetResult()
        try {
            $bytes = $response.Content.ReadAsByteArrayAsync().GetAwaiter().GetResult()
            $body = [Text.Encoding]::UTF8.GetString($bytes)
            [pscustomobject]@{
                Case = $Case
                Status = [int]$response.StatusCode
                ByteCount = $bytes.Length
                Body = $body
                Json = $(if ($body) { ConvertFrom-Json -InputObject $body })
            }
        }
        finally { $response.Dispose() }
    }
    finally { $request.Dispose() }
}

function Get-RequestLines([string]$Base, $Result) {
    $case = $Result.Case
    "Request #$($case.Number) from requests.http"
    "$($case.Method) $Base$($case.Path)"
    if ($case.JsonType) { 'Content-Type: application/json' }
    if ($case.Body) { ''; $case.Body -split '\r?\n' }
    ''
    "HTTP $($Result.Status)"
    $display = $Result.Body.Replace('[{', ('[' + $newline + '  {'))
    $display = $display.Replace('},{', ('},' + $newline + '  {')).Replace('}]', ('}' + $newline + ']'))
    $display -split '\r?\n'
}

function Assert-Fields($Result, [string]$Root, [string]$Fields, [int]$Count) {
    Assert-Result ($Result.Json.data.$Root.Count -eq $Count) "Unexpected item count in $Root."
    foreach ($row in $Result.Json.data.$Root) {
        Assert-Result (($row.PSObject.Properties.Name -join ',') -ceq $Fields) "Unexpected fields in $Root."
    }
}

function Invoke-EvidenceSuite($suite) {
    $prefix = $suite.Prefix
    $base = "http://localhost:$($suite.Port)"
    $solution = $suite.Solution
    $build = @(dotnet build $solution --tl:off)
    Assert-Result ($LASTEXITCODE -eq 0) "Build failed: $solution"
    Save-Evidence "$prefix-build" (@("PS> dotnet build $solution --tl:off", '') + $build)

    $apiProject = Join-Path $PSScriptRoot $suite.Api
    $apiName = Split-Path -Leaf $apiProject
    $apiDll = "bin\Debug\net10.0\$apiName.dll"
    $serverLog = Join-Path $scratch "$prefix.stdout"
    $serverError = Join-Path $scratch "$prefix.stderr"
    $cases = @(Read-HttpCases $suite.Requests)
    Assert-Result ($cases.Count -eq $suite.RequestCount) "Unexpected request count in $($suite.Requests)"
    $probe = [Net.Sockets.TcpClient]::new()
    try {
        try { $probe.Connect('localhost', $suite.Port) } catch [Net.Sockets.SocketException] {}
        Assert-Result (-not $probe.Connected) "Port $($suite.Port) already has a listener."
    }
    finally { $probe.Dispose() }

    $launch = @{
        FilePath = 'dotnet.exe'
        ArgumentList = @($apiDll, '--urls', $base)
        WorkingDirectory = $apiProject
        WindowStyle = 'Hidden'
        PassThru = $true
        RedirectStandardOutput = $serverLog
        RedirectStandardError = $serverError
    }
    $server = Start-Process @launch
    try {
        $deadline = [DateTime]::UtcNow.AddSeconds(20)
        $listening = [regex]::Escape("Now listening on: $base")
        do {
            Start-Sleep -Milliseconds 250
            if ($server.HasExited) { throw "API $apiName failed. $(Get-Content -LiteralPath $serverError -Raw -Encoding UTF8)" }
            $serverLines = @(Get-Content -LiteralPath $serverLog -Encoding UTF8)
        } until (($serverLines -join $newline) -match $listening -or [DateTime]::UtcNow -ge $deadline)

        Assert-Result (($serverLines -join $newline) -match $listening) "API startup timed out: $base"
        $root = Send-HttpCase $base $cases[0]
        Assert-Result ($root.Status -eq 200 -and $root.Json.service -eq $suite.Service) "Wrong service at $base"
        Save-Evidence "$prefix-server" (@(
            "PS> Set-Location $($suite.Api)"
            "PS> dotnet $apiDll --urls $base"
            ''
        ) + $serverLines + @('', "GET $base/ -> HTTP $($root.Status)", $root.Body))

        $clientOutput = @(dotnet run --no-build --project $suite.Client -- $base)
        Assert-Result ($LASTEXITCODE -eq 0) "Client failed: $($suite.Client)"
        $clientText = $clientOutput -join $newline
        $statuses = @([regex]::Matches($clientText, '(?m)^HTTP (\d+)') | ForEach-Object { $_.Groups[1].Value })
        $fieldError = "Truong khong ho tro: $($suite.InvalidField)"
        Assert-Result (($statuses -join ',') -eq '200,200,400' -and $clientText.Contains($fieldError)) (
            "Unexpected client result: $prefix")
        $compactOutput = [regex]::Replace($clientText, '(?m)^    \{[\s\S]*?^    \}', {
            param($match)
            '    ' + (ConvertFrom-Json -InputObject $match.Value | ConvertTo-Json -Compress)
        })
        $clientCommand = "PS> dotnet run --no-build --project $($suite.Client) -- $base"
        Save-Evidence "$prefix-client-3query" (@($clientCommand, 'Client stdout (one line per JSON item)', '') +
            ($compactOutput -split '\r?\n'))

        $results = @{}
        foreach ($case in $cases) {
            $result = Send-HttpCase $base $case
            Assert-Result ($result.Status -eq $case.Expected) (
                "$prefix #$($case.Number): expected HTTP $($case.Expected), got $($result.Status).")
            $results[$case.Number] = $result
        }
        Assert-Result ($results[4].Json.errors -contains $fieldError) "Wrong GraphQL error for $prefix."
        if ($prefix -eq 'bookgraph') {
            Assert-Fields $results[2] books 'id,title' 5
            Assert-Fields $results[3] books 'id,title,author,year,genre' 5
            Assert-Fields $results[10] books 'id,title' 5
            Save-Evidence "$prefix-query-compact" (Get-RequestLines $base $results[2])
            Save-Evidence "$prefix-query-full" (Get-RequestLines $base $results[3])
            $caseNumbers = 4..10
        }
        else {
            Assert-Fields $results[2] assignments 'id,title,isOpen' 3
            Assert-Fields $results[3] assignments 'id,title,dueDate,submissionCount' 3
            Assert-Fields $results[9] assignments 'id,title' 3
            Assert-Fields $results[10] assignments 'id' 3
            Assert-Fields $results[15] assignments 'id,title,maxPoints' 3
            $counts = foreach ($assignment in $results[3].Json.data.assignments) {
                $restItem = $results[14].Json | Where-Object id -eq $assignment.id
                Assert-Result ($assignment.submissionCount -eq $restItem.submissions.Count) (
                    "Submission count differs from REST data for assignment $($assignment.id).")
                "Assignment $($assignment.id): GraphQL submissionCount = $($assignment.submissionCount), REST submissions.Count = $($restItem.submissions.Count)"
            }
            Assert-Result (($results[3].Json.data.assignments.submissionCount -join ',') -eq '2,1,0' -and
                ($results[15].Json.data.assignments.maxPoints -join ',') -eq '10,10,20') 'Unexpected Edu fixture values.'
            Save-Evidence "$prefix-query-student" (Get-RequestLines $base $results[2])
            Save-Evidence "$prefix-query-dashboard" (Get-RequestLines $base $results[3])
            Save-Evidence "$prefix-submissioncount" ((Get-RequestLines $base $results[3]) + @(
                '', "GET $base/api/assignments -> HTTP $($results[14].Status)"
            ) + $counts)
            Save-Evidence "$prefix-maxpoints" (Get-RequestLines $base $results[15])

            $byteOutput = [regex]::Match($clientText, '(?m)^=== So sanh byte REST va GraphQL ===[\s\S]*$').Value
            $restBytes = $results[14].ByteCount
            $graphqlBytes = $results[2].ByteCount
            $reduction = ((1 - $graphqlBytes / [double]$restBytes) * 100).ToString('F2')
            Assert-Result ($byteOutput.Contains("REST: $restBytes bytes") -and
                $byteOutput.Contains("GraphQL: $graphqlBytes bytes") -and
                $byteOutput.Contains("Ty le giam: $reduction%")) 'Client byte totals differ from HTTP bodies.'
            Save-Evidence "$prefix-so-sanh-byte" (@(
                $clientCommand, '', "GET $base/api/assignments", "POST $base/graphql",
                'query { assignments { id title isOpen } }', ''
            ) + ($byteOutput -split '\r?\n'))
            $caseNumbers = 6..13
        }
        Save-Evidence "$prefix-query-invalid" (Get-RequestLines $base $results[4])

        $summary = foreach ($number in $caseNumbers) {
            $result = $results[$number]
            $detail = if ($result.Json.errors) { $result.Json.errors -join ', ' }
            elseif ($result.Json.data) {
                $rows = $result.Json.data.PSObject.Properties.Value
                'Response fields: ' + (($rows | Select-Object -First 1).PSObject.Properties.Name -join ', ')
            }
            else { 'Empty response body' }
            '#{0} | expected {1} | HTTP {2} | {3}' -f $number, $result.Case.Expected, $result.Status, $result.Case.Title
            "   $detail"
        }
        Save-Evidence "$prefix-pha-thu" (@(
            "HTTP cases $($caseNumbers[0]) to $($caseNumbers[-1]) from $($suite.Requests)", "Base URL: $base", ''
        ) + $summary + @('', "$($cases.Count)/$($cases.Count) HTTP cases matched expected status."))
    }
    finally {
        if (-not $server.HasExited) {
            $server.Kill()
            $server.WaitForExit()
        }
        $server.Dispose()
    }
}

$suites = @(
    @{
        Prefix = 'bookgraph'; Port = 5200; Service = 'BookGraphqlApi'; RequestCount = 10
        Solution = 'BookGraphql/BookGraphql.slnx'; Requests = 'BookGraphql/requests.http'
        Api = 'BookGraphql/src/BookGraphql.Api'; Client = 'BookGraphql/src/BookGraphql.Client'
        InvalidField = 'price'
    },
    @{
        Prefix = 'edugraph'; Port = 5000; Service = 'EduSubmitGraphqlApi'; RequestCount = 15
        Solution = 'GraphqlSubmissionSystem/GraphqlSubmissionSystem.slnx'
        Requests = 'GraphqlSubmissionSystem/requests.http'
        Api = 'GraphqlSubmissionSystem/src/Submission.GraphqlApi'
        Client = 'GraphqlSubmissionSystem/src/Submission.GraphqlClient'
        InvalidField = 'score'
    }
)

$null = New-Item -ItemType Directory -Path $outputDir -Force
$scratch = Join-Path ([IO.Path]::GetTempPath()) ("bai4-" + [Guid]::NewGuid())
$null = New-Item -ItemType Directory -Path $scratch
$http = [Net.Http.HttpClient]::new()
$http.Timeout = [TimeSpan]::FromSeconds(5)
$captured = [Collections.Generic.List[string]]::new()
$exitCode = 0
try {
    foreach ($suite in $suites) { Invoke-EvidenceSuite $suite }
    Assert-Result ($captured.Count -eq 17) "Expected 17 captures, got $($captured.Count)."
    Write-Host 'Saved and verified 17 PNGs.'
    if ($RunReport) { [IO.File]::WriteAllLines($RunReport, (@('Saved and verified 17 PNGs.') + $captured.ToArray())) }
}
catch {
    $exitCode = 1
    $message = $_ | Out-String
    Write-Host $message -ForegroundColor Red
    if ($RunReport) { [IO.File]::WriteAllText($RunReport, $message) }
}
finally {
    $http.Dispose()
    foreach ($suite in $suites) {
        foreach ($extension in 'stdout', 'stderr') {
            $logFile = Join-Path $scratch "$($suite.Prefix).$extension"
            if (Test-Path -LiteralPath $logFile) { Remove-Item -LiteralPath $logFile }
        }
    }
    Remove-Item -LiteralPath $scratch
}
exit $exitCode
