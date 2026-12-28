<#
.SYNOPSIS
Turns the .trx files of a test run into one HTML page.

.DESCRIPTION
The page needs no other files and no scripts, so GitHub can show it in the browser.
A test project without results, as after a crash, is shown as failed.

.EXAMPLE
dotnet test --logger trx --results-directory TestResults
./.github/test-report.ps1 -ResultsDir TestResults -Output TestResults/test-report.html
#>
param(
    [Parameter(Mandatory)][string]$ResultsDir,
    [Parameter(Mandatory)][string]$Output
)

$ErrorActionPreference = "Stop"
$root = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path

function ConvertTo-Html([string]$Text) { [Net.WebUtility]::HtmlEncode($Text) }

function Format-Duration([TimeSpan]$Time) {
    $culture = [Globalization.CultureInfo]::InvariantCulture
    if ($Time.TotalMilliseconds -lt 1) { "&lt; 1 ms" }
    elseif ($Time.TotalSeconds -lt 1) { "$([int]$Time.TotalMilliseconds) ms" }
    else { $Time.TotalSeconds.ToString("0.0", $culture) + " s" }
}

function Format-Count([int]$Count, [string]$Noun) { "$Count $Noun$(if ($Count -ne 1) { 's' })" }

$tests = foreach ($file in Get-ChildItem $ResultsDir -Filter *.trx) {
    $run = ([xml](Get-Content -LiteralPath $file.FullName -Raw)).TestRun
    $methods = @{}
    foreach ($test in $run.TestDefinitions.UnitTest) { $methods[$test.id] = $test.TestMethod }
    foreach ($result in $run.Results.UnitTestResult) {
        $method = $methods[$result.testId]
        $class = $method.className
        [pscustomobject]@{
            Project = [IO.Path]::GetFileNameWithoutExtension($method.codeBase)
            Class = $class.Split(".")[-1]
            Name = if ($result.testName.StartsWith("$class.")) { $result.testName.Substring($class.Length + 1) } else { $result.testName }
            State = switch ($result.outcome) { "Passed" { "passed" } "NotExecuted" { "skipped" } default { "failed" } }
            Duration = if ($result.duration) { [TimeSpan]::Parse($result.duration) } else { [TimeSpan]::Zero }
            Message = $result.Output.ErrorInfo.Message
            Trace = $result.Output.ErrorInfo.StackTrace
        }
    }
}
$tests = @($tests)
$failed = @($tests | Where-Object State -eq failed)
$skipped = @($tests | Where-Object State -eq skipped)
$passed = $tests.Count - $failed.Count - $skipped.Count

$projects = foreach ($name in (Get-ChildItem (Join-Path $root "tests") -Filter *.csproj -Recurse).BaseName | Sort-Object) {
    $own = @($tests | Where-Object Project -eq $name)
    [pscustomobject]@{
        Name = $name
        Tests = $own
        Failed = @($own | Where-Object State -eq failed).Count
        Duration = [TimeSpan]::FromTicks(($own | ForEach-Object { $_.Duration.Ticks } | Measure-Object -Sum).Sum)
    }
}
$silent = @($projects | Where-Object { $_.Tests.Count -eq 0 })
$ok = $failed.Count -eq 0 -and $silent.Count -eq 0

$verdict = if ($failed.Count) { "$($failed.Count) of $(Format-Count $tests.Count 'test') failed" }
    elseif ($silent.Count) { "$(Format-Count $silent.Count 'test project') gave no results" }
    else { "All $(Format-Count $passed 'test') passed" }

$repo = if ($env:GITHUB_REPOSITORY) { "$env:GITHUB_SERVER_URL/$env:GITHUB_REPOSITORY" }
$facts = @(
    if ($repo) {
        "<a href=`"$repo/commit/$env:GITHUB_SHA`">$($env:GITHUB_SHA.Substring(0, 7))</a> on $(ConvertTo-Html $env:GITHUB_REF_NAME)"
        "<a href=`"$repo/actions/runs/$env:GITHUB_RUN_ID`">Run $env:GITHUB_RUN_NUMBER</a>"
    }
    [DateTime]::UtcNow.ToString("d MMMM yyyy, HH:mm", [Globalization.CultureInfo]::InvariantCulture) + " UTC"
)

function Get-SourceLink([string]$Trace) {
    if ($Trace -notmatch ' in (?<file>.+?\.cs):line (?<line>\d+)') { return }
    $file = $Matches.file.Replace("$root\", "").Replace("\", "/")
    $label = "$(ConvertTo-Html $file), line $($Matches.line)"
    if ($repo) { "<a class=`"source`" href=`"$repo/blob/$env:GITHUB_SHA/$file#L$($Matches.line)`">$label</a>" }
    else { "<span class=`"source`">$label</span>" }
}

$failures = foreach ($test in $failed) {
    @"
<article class="failure">
<h3>$(ConvertTo-Html $test.Name)</h3>
<p class="where">$($test.Project) &rsaquo; $($test.Class)</p>
<pre>$(ConvertTo-Html $test.Message)</pre>
$(Get-SourceLink $test.Trace)
<details class="trace"><summary>Stack trace</summary><pre>$(ConvertTo-Html ([string]$test.Trace).Replace("$root\", ''))</pre></details>
</article>
"@
}

$slowest = ($projects | Measure-Object { $_.Duration.Ticks } -Maximum).Maximum
$sections = foreach ($project in $projects) {
    $state = if ($project.Failed -or $project.Tests.Count -eq 0) { "failed" } else { "passed" }
    $count = if ($project.Tests.Count -eq 0) { "no results" }
        elseif ($project.Failed) { "$($project.Failed) of $($project.Tests.Count) failed" }
        else { Format-Count $project.Tests.Count "test" }
    $share = if ($slowest) { [int](100 * $project.Duration.Ticks / $slowest) } else { 0 }
    $classes = foreach ($class in $project.Tests | Group-Object Class | Sort-Object Name) {
        $rows = foreach ($test in $class.Group | Sort-Object Name) {
            "<li class=`"$($test.State)`"><span class=`"name`">$(ConvertTo-Html $test.Name)</span><span class=`"time`">$(Format-Duration $test.Duration)</span></li>"
        }
        "<h4>$($class.Name) <span>$($class.Count)</span></h4><ul>$($rows -join "`n")</ul>"
    }
    @"
<details class="project $state">
<summary><span class="name">$($project.Name)</span><span class="count">$count</span><span class="bar"><i style="width:$share%"></i></span><span class="time">$(Format-Duration $project.Duration)</span></summary>
<div class="classes">$($classes -join "`n")</div>
</details>
"@
}

$html = @"
<!DOCTYPE html>
<html lang="en">
<head>
<meta charset="utf-8">
<meta name="viewport" content="width=device-width, initial-scale=1">
<title>Sayeth tests: $verdict</title>
<style>
:root { color-scheme: dark; --base: #0b0e13; --raised: #171c25; --panel: #1f2632; --line: #2a3240; --text: #f1f4f8; --second: #c5ccd8; --muted: #9fa9b9; --amber: #ffc94a; --good: #7dd69b; --bad: #f5a097; }
* { box-sizing: border-box; }
body { margin: 0; background: var(--base); color: var(--second); font: 15px/1.5 "Segoe UI", system-ui, sans-serif; }
main { max-width: 960px; margin: 0 auto; padding: 48px 24px 72px; }
a { color: var(--amber); }
h1, h2, h3, h4, p { margin: 0; }
h1 { color: var(--text); font-size: 34px; font-weight: 650; line-height: 1.2; text-wrap: balance; }
h1::before { content: ""; display: inline-block; width: 16px; height: 16px; margin-right: 14px; border-radius: 50%; background: var(--verdict); vertical-align: 4px; }
h2 { color: var(--text); font-size: 20px; font-weight: 600; margin: 44px 0 14px; }
.product { color: var(--amber); font-weight: 600; margin-bottom: 10px; }
.facts { color: var(--muted); margin-top: 10px; }
.facts span + span::before { content: "\00b7"; margin: 0 8px; }
.split { display: flex; gap: 3px; height: 10px; margin: 28px 0 10px; }
.split i { border-radius: 5px; min-width: 10px; }
.totals { display: flex; flex-wrap: wrap; gap: 6px 24px; }
.totals b { color: var(--text); font-variant-numeric: tabular-nums; }
.failure { background: var(--raised); border: 1px solid var(--line); border-radius: 10px; padding: 18px 20px; margin-bottom: 12px; }
.failure h3 { color: var(--bad); font-size: 16px; font-weight: 600; overflow-wrap: anywhere; }
.where { color: var(--muted); font-size: 14px; }
pre { margin: 14px 0; padding: 14px 16px; background: var(--base); border-radius: 8px; color: var(--text); font: 13px/1.55 "Cascadia Mono", Consolas, monospace; overflow-x: auto; }
.source { font-size: 14px; overflow-wrap: anywhere; }
.trace { margin-top: 10px; font-size: 14px; color: var(--muted); }
summary { cursor: pointer; }
summary:focus-visible, a:focus-visible { outline: 2px solid var(--amber); outline-offset: 2px; border-radius: 6px; }
.project { border-top: 1px solid var(--line); }
.project:last-of-type { border-bottom: 1px solid var(--line); }
.project > summary { display: grid; grid-template-columns: minmax(0, 1fr) 130px 120px 70px; gap: 16px; align-items: center; padding: 13px 8px; list-style: none; }
.project > summary::-webkit-details-marker { display: none; }
.project > summary:hover { background: var(--raised); }
.project > summary .name { color: var(--text); font-weight: 600; overflow-wrap: anywhere; }
.project > summary .name::before { content: ""; display: inline-block; width: 9px; height: 9px; margin-right: 12px; border-radius: 50%; background: var(--good); }
.project.failed > summary .name::before { background: var(--bad); }
.project > summary .name::after { content: "\203a"; display: inline-block; margin-left: 10px; color: var(--muted); }
.project[open] > summary .name::after { transform: rotate(90deg); }
.project.failed > summary .count { color: var(--bad); }
.bar { height: 4px; border-radius: 2px; background: var(--panel); }
.bar i { display: block; height: 100%; min-width: 2px; border-radius: 2px; background: var(--muted); }
.time { color: var(--muted); text-align: right; white-space: nowrap; font-variant-numeric: tabular-nums; }
.classes { padding: 4px 8px 24px 29px; }
h4 { color: var(--text); font-size: 15px; font-weight: 600; margin: 18px 0 6px; }
h4 span { color: var(--muted); font-weight: 400; }
ul { margin: 0; padding: 0; list-style: none; }
li { display: grid; grid-template-columns: 20px minmax(0, 1fr) auto; font-size: 14px; padding: 2px 0; }
li::before { content: "\2713"; color: var(--good); }
li .name { overflow-wrap: anywhere; }
li.failed .name, li.failed::before { color: var(--bad); }
li.failed::before { content: "\2715"; }
li.skipped .name, li.skipped::before { color: var(--muted); }
li.skipped::before { content: "\2013"; }
@media (max-width: 620px) { h1 { font-size: 26px; } .project > summary { grid-template-columns: minmax(0, 1fr) auto; } .project > summary .bar, .project > summary .time { display: none; } }
</style>
</head>
<body style="--verdict: var($(if ($ok) { '--good' } else { '--bad' }))">
<main>
<p class="product">Sayeth tests</p>
<h1>$verdict</h1>
<p class="facts">$(($facts | ForEach-Object { "<span>$_</span>" }) -join '')</p>
<div class="split">$(if ($passed) { "<i style=`"flex:$passed;background:var(--good)`"></i>" })$(if ($failed.Count) { "<i style=`"flex:$($failed.Count);background:var(--bad)`"></i>" })$(if ($skipped.Count) { "<i style=`"flex:$($skipped.Count);background:var(--muted)`"></i>" })</div>
<p class="totals"><span><b>$passed</b> passed</span><span><b>$($failed.Count)</b> failed</span><span><b>$($skipped.Count)</b> skipped</span></p>
$(if ($failures) { "<h2>What failed</h2>`n" + ($failures -join "`n") })
<h2>Test projects</h2>
$($sections -join "`n")
</main>
</body>
</html>
"@

[IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output), $html)
Write-Host "$verdict. Report: $Output"
