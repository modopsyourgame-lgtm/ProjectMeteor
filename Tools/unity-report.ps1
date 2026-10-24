<#
  Summarize a unity-run.ps1 result set (ASCII only on purpose).

  Usage:
    powershell -NoProfile -File Tools\unity-report.ps1 -Tag <name> [-Metrics] [-Errors]

  Prints, for TestResults\<Tag>_{build,edit,play}:
    - test totals / failures (with the first lines of each failure message)
    - per-class pass counts
    - compile "error CS" / "warning CS" counts  (-Errors also prints the first lines)
    - -Metrics: every "[METRIC] ..." line the tests logged (Metric.Log in Meteor.Tests.Common)
#>
param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [switch]$Metrics,
    [switch]$Errors
)

$project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$dir = Join-Path $project "TestResults"

function Show-Tests($mode) {
    $xmlPath = Join-Path $dir ($Tag + "_" + $mode + "_results.xml")
    if (-not (Test-Path -LiteralPath $xmlPath)) { "[$mode] no result xml (not run, or compile failed)"; return }
    [xml]$x = Get-Content -LiteralPath $xmlPath -Encoding UTF8
    $r = $x.'test-run'
    "[{0}] total={1} passed={2} failed={3} skipped={4} inconclusive={5} duration={6:N2}s" -f $mode, $r.total, $r.passed, $r.failed, $r.skipped, $r.inconclusive, [double]$r.duration
    foreach ($f in $x.SelectNodes("//test-case[@result='Failed']")) {
        "  FAIL: " + $f.fullname
        if ($f.failure.message) { "        " + (($f.failure.message.'#cdata-section' -split "`n" | Select-Object -First 5) -join " | ") }
    }
    $x.SelectNodes("//test-case") | Group-Object { ($_.fullname -split '\.')[-2] } | ForEach-Object {
        $pass = @($_.Group | Where-Object { $_.result -eq 'Passed' }).Count
        "    {0,-34} {1}/{2}" -f $_.Name, $pass, $_.Count
    }
}

Show-Tests "edit"
Show-Tests "play"

foreach ($mode in "build", "edit", "play", "compile") {
    $log = Join-Path $dir ($Tag + "_" + $mode + ".log")
    if (-not (Test-Path -LiteralPath $log)) { continue }
    $err = @(Select-String -LiteralPath $log -Pattern "error CS" -Encoding UTF8)
    $warn = @(Select-String -LiteralPath $log -Pattern "warning CS" -Encoding UTF8)
    "[{0}] compile: error CS={1}, warning CS={2}" -f $mode, $err.Count, $warn.Count
    if ($Errors -or $err.Count -gt 0) {
        ($err + $warn) | Select-Object -First 25 | ForEach-Object { "    " + $_.Line.Trim() }
    }
}

if ($Metrics) {
    "=== METRICS ==="
    foreach ($mode in "edit", "play") {
        $log = Join-Path $dir ($Tag + "_" + $mode + ".log")
        if (Test-Path -LiteralPath $log) {
            Select-String -LiteralPath $log -Pattern "^\[METRIC\]" -Encoding UTF8 | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique
        }
    }
}
