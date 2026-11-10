<#
  ProjectMeteor player smoke test (ASCII only on purpose, like unity-run.ps1: PowerShell 5.1 mis-decodes BOM-less UTF-8 literals).

  Builds a real Windows64 player (release and/or development), runs it headless (-batchmode -nographics) for about a minute and
  checks its log. The editor tests cannot see what Shader.Find, shader/asset stripping or #if DEVELOPMENT_BUILD do in a player; this can.

  Usage (from the project root):
    powershell -NoProfile -File Tools\unity-smoke.ps1 [-Variant release|dev|both] [-Tag <name>] [-Seconds 70] [-SpeedIndex 3] [-SkipBuild]

  Per variant the files go to TestResults\smoke\<Tag>_<variant>\ : build.log, player.log, report.txt, player\ (the built exe).
  Checks (every one must pass):
    alive      the player is still running when the time is up (no crash, no quit)
    boot       [BOOT] line: build=release|development, devToolsCompiled / devToolsAvailable False (release) or True (dev), builtinFont=True
    hud        [HUD] built map=ok inventory=ok gameOver=ok   (HudView.BuildUi ran to the end)
    heartbeat  at least 6 [SMOKE] lines and the last real >= 60 s
    errors     every [SMOKE] line has errors=0 exceptions=0, and the log has no *Exception line
    speed      the same command line goes to both variants: release must stay at multiplier 1 (applied=False, game time ~ real time),
               dev must apply the requested multiplier (applied=True, game time clearly faster than real time) - the positive control
    sandbox    [SMOKE] sandbox line (9th phase F7 panel): release has no panel and refuses everything (ui=False opened=False spawned=0 cleared=0);
               dev builds the panel, opens and closes it, spawns one spider ahead of the player and clears it (ui=True opened=True spawned=1 cleared=1)
    satellite  [SMOKE] satellite line (9th phase 3rd stage): both variants must have the satellite prefab in the catalog and the system built, the launch cost equal to the spaceship build cost, the map openable and a bad coordinate rejected
               (prefab=True system=True max=3 cost=True map=True coordinates=True)
    combataudio [SMOKE] combataudio line (9th phase 4th stage): both variants must have the combat audio player built, every sound slot's clip carried by the build (clips equals slots),
               the voice pool sized by the config, one request near the listener started on a real voice and the effects volume setting wired in (system=True clips=N slots=N pool=True played=True volume=True)
  Exit code: 0 = every requested variant passed, 1 = a check failed, 2 = could not run (Unity busy, build failed, ...).

  The player build rewrites some tracked files (Meteor_URP.asset, DefaultVolumeProfile.asset,
  UniversalRenderPipelineGlobalSettings.asset, ProjectSettings.asset). Look at git status afterwards and restore them
  (git checkout -- <file>) when the diff is only auto-serialization.
#>
param(
    [ValidateSet("release", "dev", "both")][string]$Variant = "both",
    [string]$Tag = "smoke",
    [int]$Seconds = 70,
    [int]$SpeedIndex = 3,
    [switch]$SkipBuild
)

$ErrorActionPreference = "Stop"
$project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$verLine = Select-String -Path (Join-Path $project "ProjectSettings\ProjectVersion.txt") -Pattern "^m_EditorVersion:\s*(\S+)"
$version = $verLine.Matches[0].Groups[1].Value
$unity = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
if (-not (Test-Path -LiteralPath $unity)) { throw "Unity not found: $unity" }
$root = Join-Path $project "TestResults\smoke"
$inv = [Globalization.CultureInfo]::InvariantCulture

function Assert-UnityIdle {
    $busy = Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction Stop |
        Where-Object { $_.CommandLine -and $_.CommandLine -like ("*" + $project + "*") }
    if ($busy) { throw "This project is already open in Unity. Close it before the smoke test." }
}

function Build-Player([string]$name, [string]$dir) {
    $playerDir = Join-Path $dir "player"
    if (Test-Path -LiteralPath $playerDir) { Remove-Item -LiteralPath $playerDir -Recurse -Force }
    New-Item -ItemType Directory -Force $playerDir | Out-Null
    $buildLog = Join-Path $dir "build.log"
    $unityArgs = @("-batchmode", "-quit", "-projectPath", $project, "-logFile", $buildLog,
        "-executeMethod", "ProjectMeteor.EditorTools.BatchTools.BuildSmokePlayer", "-smokeOut", $playerDir)
    if ($name -eq "dev") { $unityArgs += "-smokeDevelopment" }
    $p = Start-Process -FilePath $unity -ArgumentList $unityArgs -WindowStyle Hidden -PassThru
    $p.WaitForExit()
    return $p.ExitCode
}

function Invoke-Player([string]$exe, [string]$logPath, [int]$secs) {
    Get-Process -Name "ProjectMeteorSmoke" -ErrorAction SilentlyContinue | Stop-Process -Force
    Remove-Item -LiteralPath $logPath -Force -ErrorAction SilentlyContinue
    $playerArgs = @("-batchmode", "-nographics", "-logFile", $logPath, "-meteorSmoke", "-meteorSmokeSpeedIndex", "$SpeedIndex")
    $p = Start-Process -FilePath $exe -ArgumentList $playerArgs -WindowStyle Hidden -PassThru
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $exited = $false
    while ($sw.Elapsed.TotalSeconds -lt $secs) {
        if ($p.HasExited) { $exited = $true; break }
        Start-Sleep -Milliseconds 500
    }
    $exitCode = $null
    if ($exited) { $p.WaitForExit(); $exitCode = $p.ExitCode } else { Stop-Process -Id $p.Id -Force; $p.WaitForExit() }
    return [pscustomobject]@{ Exited = $exited; ExitCode = $exitCode; Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1) }
}

function Add-Check($list, [string]$id, [bool]$ok, [string]$detail) {
    [void]$list.Add([pscustomobject]@{ Id = $id; Ok = $ok; Detail = $detail })
}

function Test-PlayerLog([string]$name, [string]$logPath, $run) {
    $checks = New-Object System.Collections.ArrayList
    $lines = @()
    if (Test-Path -LiteralPath $logPath) { $lines = @(Get-Content -LiteralPath $logPath -Encoding UTF8) }

    Add-Check $checks "alive" (-not $run.Exited) ("ran {0}s{1}" -f $run.Seconds, $(if ($run.Exited) { ", exited early with code " + $run.ExitCode } else { ", still running when stopped" }))

    $boot = $lines | Where-Object { $_ -match '^\[BOOT\] ' } | Select-Object -First 1
    $expectBuild = if ($name -eq "dev") { "development" } else { "release" }
    $expectDev = if ($name -eq "dev") { "True" } else { "False" }
    $bootOk = [bool]$boot -and ($boot -match ("build=" + $expectBuild + "\b")) -and ($boot -match ("devToolsCompiled=" + $expectDev + "\b")) -and ($boot -match ("devToolsAvailable=" + $expectDev + "\b")) -and ($boot -match "builtinFont=True\b")
    Add-Check $checks "boot" $bootOk $(if ($boot) { $boot } else { "no [BOOT] line" })

    $hud = $lines | Where-Object { $_ -match '^\[HUD\] built ' } | Select-Object -First 1
    $hudOk = [bool]$hud -and ($hud -match 'map=ok') -and ($hud -match 'inventory=ok') -and ($hud -match 'gameOver=ok')
    Add-Check $checks "hud" $hudOk $(if ($hud) { $hud } else { "no [HUD] built line" })

    $beats = New-Object System.Collections.ArrayList
    foreach ($l in $lines) {
        $m = [regex]::Match($l, '^\[SMOKE\] real=([\d.]+) playTime=([\d.]+) frames=(\d+) mult=(\d+) applied=(True|False) errors=(\d+) exceptions=(\d+)')
        if ($m.Success) {
            [void]$beats.Add([pscustomobject]@{
                Real = [double]::Parse($m.Groups[1].Value, $inv); Play = [double]::Parse($m.Groups[2].Value, $inv)
                Frames = [int]$m.Groups[3].Value; Mult = [int]$m.Groups[4].Value; Applied = $m.Groups[5].Value
                Errors = [int]$m.Groups[6].Value; Exceptions = [int]$m.Groups[7].Value })
        }
    }
    $last = if ($beats.Count -gt 0) { $beats[$beats.Count - 1] } else { $null }
    $beatOk = $beats.Count -ge 6 -and $last.Real -ge 60
    Add-Check $checks "heartbeat" $beatOk $(if ($last) { "{0} lines, last real={1} playTime={2} frames={3}" -f $beats.Count, $last.Real, $last.Play, $last.Frames } else { "no [SMOKE] lines" })

    $maxErr = 0; $maxEx = 0
    foreach ($b in $beats) { if ($b.Errors -gt $maxErr) { $maxErr = $b.Errors }; if ($b.Exceptions -gt $maxEx) { $maxEx = $b.Exceptions } }
    $exLines = @($lines | Where-Object { $_ -cmatch '[A-Za-z]Exception\b' })
    $errOk = $beats.Count -gt 0 -and $maxErr -eq 0 -and $maxEx -eq 0 -and $exLines.Count -eq 0
    $errDetail = "errors={0} exceptions={1} exceptionLines={2}" -f $maxErr, $maxEx, $exLines.Count
    if ($exLines.Count -gt 0) { $errDetail += " first: " + $exLines[0].Trim() }
    Add-Check $checks "errors" $errOk $errDetail

    $speedLine = $lines | Where-Object { $_ -match '^\[SMOKE\] speed ' } | Select-Object -First 1
    $ratio = 0.0
    if ($beats.Count -ge 2) {
        $prev = $beats[$beats.Count - 2]
        $dReal = $last.Real - $prev.Real
        if ($dReal -gt 0) { $ratio = ($last.Play - $prev.Play) / $dReal }
    }
    $speedOk = $false
    if ($last) {
        if ($name -eq "dev") { $speedOk = $last.Applied -eq "True" -and $last.Mult -gt 1 -and $ratio -ge (0.5 * $last.Mult) }
        else { $speedOk = $last.Applied -eq "False" -and $last.Mult -eq 1 -and $ratio -ge 0.5 -and $ratio -le 1.5 }
    }
    Add-Check $checks "speed" $speedOk ("{0}; last interval game/real = {1}" -f $(if ($speedLine) { $speedLine } else { "no [SMOKE] speed line" }), [math]::Round($ratio, 2))

    $sandboxLine = $lines | Where-Object { $_ -match '^\[SMOKE\] sandbox ' } | Select-Object -First 1
    $sandboxOk = $false
    if ($sandboxLine) {
        if ($name -eq "dev") { $sandboxOk = $sandboxLine -match 'ui=True opened=True spawned=1 cleared=1' }
        else { $sandboxOk = $sandboxLine -match 'ui=False opened=False spawned=0 cleared=0' }
    }
    Add-Check $checks "sandbox" $sandboxOk $(if ($sandboxLine) { $sandboxLine } else { "no [SMOKE] sandbox line" })
    $satelliteLine = $lines | Where-Object { $_ -match '^\[SMOKE\] satellite ' } | Select-Object -First 1
    $satelliteOk = $false
    if ($satelliteLine) { $satelliteOk = $satelliteLine -match 'prefab=True system=True max=3 cost=True map=True coordinates=True' }
    Add-Check $checks "satellite" $satelliteOk $(if ($satelliteLine) { $satelliteLine } else { "no [SMOKE] satellite line" })
    $audioLine = $lines | Where-Object { $_ -match '^\[SMOKE\] combataudio ' } | Select-Object -First 1
    $audioOk = $false
    if ($audioLine) { $audioOk = ($audioLine -match 'system=True clips=(\d+) slots=(\d+) pool=True played=True volume=True') -and ($Matches[1] -eq $Matches[2]) }   # every sound slot (CombatAudioConfig.SoundCount) must carry a clip in the build
    Add-Check $checks "combataudio" $audioOk $(if ($audioLine) { $audioLine } else { "no [SMOKE] combataudio line" })
    return $checks
}

$variants = if ($Variant -eq "both") { @("release", "dev") } else { @($Variant) }
$exitCode = 0
$results = @()
try {
    foreach ($v in $variants) {
        $dir = Join-Path $root ($Tag + "_" + $v)
        New-Item -ItemType Directory -Force $dir | Out-Null
        $exe = Join-Path $dir "player\ProjectMeteorSmoke.exe"
        if (-not $SkipBuild) {
            Assert-UnityIdle
            $sw = [Diagnostics.Stopwatch]::StartNew()
            $code = Build-Player $v $dir
            "BUILD {0}: exit={1} elapsed={2}s log={3}" -f $v, $code, [int]$sw.Elapsed.TotalSeconds, (Join-Path $dir "build.log")
            if ($code -ne 0 -or -not (Test-Path -LiteralPath $exe)) { "  build failed"; $exitCode = [Math]::Max($exitCode, 2); continue }
        }
        elseif (-not (Test-Path -LiteralPath $exe)) { "  -SkipBuild but no player at $exe"; $exitCode = [Math]::Max($exitCode, 2); continue }

        $logPath = Join-Path $dir "player.log"
        $run = Invoke-Player $exe $logPath $Seconds
        $checks = Test-PlayerLog $v $logPath $run
        $pass = @($checks | Where-Object { -not $_.Ok }).Count -eq 0
        $report = @("variant=$v tag=$Tag seconds=$Seconds speedIndex=$SpeedIndex result=" + $(if ($pass) { "PASS" } else { "FAIL" }))
        foreach ($c in $checks) { $report += ("  {0,-9} {1}  {2}" -f $c.Id, $(if ($c.Ok) { "ok  " } else { "FAIL" }), $c.Detail) }
        $report | Set-Content -LiteralPath (Join-Path $dir "report.txt") -Encoding UTF8
        $report
        $results += ("{0}={1}" -f $v, $(if ($pass) { "PASS" } else { "FAIL" }))
        if (-not $pass) { $exitCode = [Math]::Max($exitCode, 1) }
    }
}
catch {
    "SMOKE ERROR: " + $_.Exception.Message
    $exitCode = 2
}
"SMOKE RESULT {0} exit={1}" -f ($results -join " "), $exitCode
exit $exitCode
