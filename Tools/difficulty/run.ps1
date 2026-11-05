# 9차 7단계 난이도 후보 실행기 (ASCII only on purpose: PowerShell 5.1 mis-decodes BOM-less UTF-8 literals).
#
#   powershell -NoProfile -File Tools\difficulty\run.ps1 -Tag <name> -Modes none,one,basic -Seeds 0,1,2,3,4 -TweakFile Tools\difficulty\candidates\c3.txt
#
# Runs the three difficulty tests (none = no defense, one = one turret, basic = default defense) for the given seed offsets through Tools\unity-run.ps1.
# -TweakFile / -Tweak put METEOR_TWEAK into the environment of that one run ("path=value;path=value", see Tests\Common\ConfigTweaks.cs) - the asset is never touched.
# Without -Tweak/-TweakFile nothing is overridden (baseline). Output: TestResults\<Tag>_play.log and _play_results.xml.
# Only ONE Unity instance may work on this project at a time; the run stops if Unity already has the project open.
param(
    [Parameter(Mandatory = $true)][string]$Tag,
    [string]$Modes = "none,one,basic",
    [string]$Seeds = "0,1,2,3,4",
    [string]$Tweak = "",
    [string]$TweakFile = "",
    [switch]$NoGraphics
)
$project = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$names = @{
    none  = "ProjectMeteor.Tests.Phase6DifficultyDiagnosticPlayTests.DiagnosticOnly_DefaultWorldActualInputNearestHarvest_RecordsEveryActorAndShip"
    one   = "ProjectMeteor.Tests.Phase5GameFlowPlayTests.MinimalDefense_ActualT1OneTurretAndWires_ThenHarvestOnlyUntilThirtyMinutesOrGameOver"
    basic = "ProjectMeteor.Tests.Phase5GameFlowPlayTests.DefaultStart_InputGatherBuildWireDefend_ThirtyGameMinutes_NoFunds"
}
if ($TweakFile) { $Tweak = (Get-Content -LiteralPath $TweakFile -Raw -Encoding UTF8).Trim() }
$list = @()
foreach ($m in ($Modes -split ",")) { $key = $m.Trim(); if (-not $names.ContainsKey($key)) { throw "unknown mode $key" }; $list += $names[$key] }
$env:METEOR_SEEDS = $Seeds
if ($Tweak) { $env:METEOR_TWEAK = $Tweak } else { Remove-Item Env:METEOR_TWEAK -ErrorAction SilentlyContinue }
"{0} start tag={1} modes={2} seeds={3} tweak={4}" -f (Get-Date -Format HH:mm:ss), $Tag, $Modes, $Seeds, $Tweak
$extra = @(); if ($NoGraphics) { $extra += "-NoGraphics" }
& powershell -NoProfile -File (Join-Path $project "Tools\unity-run.ps1") -Mode play -Tag $Tag -Filter ($list -join ";") @extra
"{0} unity finished tag={1}" -f (Get-Date -Format HH:mm:ss), $Tag
