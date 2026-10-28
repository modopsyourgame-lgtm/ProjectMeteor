<#
  ProjectMeteor Unity batchmode runner (ASCII only on purpose: PowerShell 5.1 mis-decodes BOM-less UTF-8 literals).

  Usage (from the project root):
    powershell -NoProfile -File Tools\unity-run.ps1 -Mode compile|build|edit|play -Tag <name> [-Filter <testFilter>] [-NoGraphics] [-ShotDir <dir>]

  Modes
    compile : -quit -executeMethod BatchTools.Ping            (script compile check only)
    build   : -quit -executeMethod BatchTools.BuildPrototype  (regenerate materials/prefabs/scene; GameConfig asset is kept)
    edit    : -runTests EditMode
    play    : -runTests PlayMode  (needs graphics for VisualSmokePlayTests / screenshots: omit -NoGraphics)

  Output: TestResults\<Tag>_<Mode>.log  (+ <Tag>_<Mode>_results.xml for edit/play). Read them with Tools\unity-report.ps1.
  Only ONE Unity instance may work on this project at a time (and RAM is tight), so this script waits until
  any other Unity.exe that has this project open has exited (max 25 min).
  Exit code = Unity exit code (edit/play: 0 = all passed, 2 = some tests failed).
#>
param(
    [Parameter(Mandatory = $true)][ValidateSet("compile", "build", "edit", "play")][string]$Mode,
    [string]$Tag = "run",
    [string]$Filter = "",
    [switch]$NoGraphics,
    [string]$ShotDir = ""
)

$project = (Resolve-Path (Join-Path $PSScriptRoot "..")).Path
$verLine = Select-String -Path (Join-Path $project "ProjectSettings\ProjectVersion.txt") -Pattern "^m_EditorVersion:\s*(\S+)"
$version = $verLine.Matches[0].Groups[1].Value
$unity = "C:\Program Files\Unity\Hub\Editor\$version\Editor\Unity.exe"
if (-not (Test-Path -LiteralPath $unity)) { throw "Unity not found: $unity" }

$outDir = Join-Path $project "TestResults"
New-Item -ItemType Directory -Force $outDir | Out-Null
$log = Join-Path $outDir ($Tag + "_" + $Mode + ".log")
$xml = Join-Path $outDir ($Tag + "_" + $Mode + "_results.xml")
Remove-Item -LiteralPath $log, $xml -Force -ErrorAction SilentlyContinue

$busy = Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction Stop |
    Where-Object { $_.CommandLine -and $_.CommandLine -like ("*" + $project + "*") }
if ($busy) { throw "This project is already open in Unity. Close it before running batch validation." }

$unityArgs = @("-batchmode", "-projectPath", $project, "-logFile", $log)
if ($NoGraphics) { $unityArgs += "-nographics" }
switch ($Mode) {
    "compile" { $unityArgs += @("-quit", "-executeMethod", "ProjectMeteor.EditorTools.BatchTools.Ping") }
    "build"   { $unityArgs += @("-quit", "-executeMethod", "ProjectMeteor.EditorTools.BatchTools.BuildPrototype") }
    "edit"    { $unityArgs += @("-runTests", "-testPlatform", "EditMode", "-testResults", $xml) }
    "play"    { $unityArgs += @("-runTests", "-testPlatform", "PlayMode", "-testResults", $xml) }
}
if ($Filter) { $unityArgs += @("-testFilter", $Filter) }
if ($ShotDir) { New-Item -ItemType Directory -Force $ShotDir | Out-Null; $env:METEOR_SHOT_DIR = $ShotDir }

$sw = [Diagnostics.Stopwatch]::StartNew()
$p = Start-Process -FilePath $unity -ArgumentList $unityArgs -WindowStyle Hidden -PassThru
# Wait for Unity itself, not compiler/licensing descendants that may outlive it.
$p.WaitForExit()
("MODE={0} EXIT={1} elapsed={2}s log={3} xml={4}" -f $Mode, $p.ExitCode, [int]$sw.Elapsed.TotalSeconds, $log, $xml)
exit $p.ExitCode
