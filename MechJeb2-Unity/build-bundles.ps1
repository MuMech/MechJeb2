<#
.SYNOPSIS
    Builds MechJeb's shader bundles with Unity 2019.4.18f1 in batch mode and copies them into Bundles/.

.DESCRIPTION
    Runs CreateAssetBundles.BuildAll in this Unity project, which builds shaders_win.bundle, shaders_osx.bundle and
    shaders_linux.bundle into Build/Bundles, one per desktop player, each with the shader programs of that player's graphics
    APIs (see Assets/Editor/CreateAssetBundles.cs). Fails when Unity exits with an error, when its log has a compile error,
    or when a bundle is missing. The first run imports the project (Library/) and takes a few minutes.
    The bundles are committed: the CI has no Unity.

.PARAMETER Unity
    Unity.exe of 2019.4.18f1 (KSP 1.12.5's version) with the Mac and Linux Mono build support modules.
    Default: $env:MJ_UNITY, else the Unity Hub location of 2019.4.18f1.

.PARAMETER LogFile
    Unity's log. Default: Build/build.log.

.EXAMPLE
    pwsh -NoProfile -File MechJeb2-Unity/build-bundles.ps1 -Unity 'D:\unity-2019.4.18f1\Editor\Unity.exe'
#>
param(
    [string]$Unity,
    [string]$LogFile
)

$ErrorActionPreference = 'Stop'
$project = $PSScriptRoot
$root = Split-Path -Parent $project
if (-not $Unity) {
    $Unity = if ($env:MJ_UNITY) { $env:MJ_UNITY } else { 'C:\Program Files\Unity\Hub\Editor\2019.4.18f1\Editor\Unity.exe' }
}
if (-not (Test-Path $Unity)) { throw "Unity not found at $Unity (pass -Unity or set MJ_UNITY)" }
$buildDir = Join-Path $project 'Build'
New-Item -ItemType Directory -Force $buildDir | Out-Null
if (-not $LogFile) { $LogFile = Join-Path $buildDir 'build.log' }

$names = 'shaders_win.bundle', 'shaders_osx.bundle', 'shaders_linux.bundle'
$outDir = Join-Path $buildDir 'Bundles'
foreach ($n in $names) { Remove-Item -Force -ErrorAction SilentlyContinue (Join-Path $outDir $n) }

Write-Host "Unity: $Unity"
Write-Host "Project: $project"
$sw = [Diagnostics.Stopwatch]::StartNew()
$unityArgs = @('-batchmode', '-nographics', '-quit', '-projectPath', "`"$project`"", '-executeMethod', 'CreateAssetBundles.BuildAll', '-logFile', "`"$LogFile`"")
$p = Start-Process -FilePath $Unity -ArgumentList $unityArgs -Wait -PassThru -NoNewWindow
$log = Get-Content -Raw $LogFile

$errors = @()
if ($p.ExitCode -ne 0) { $errors += "Unity exited with $($p.ExitCode)" }
$compileErrors = Select-String -Path $LogFile -Pattern 'Shader error in', 'error CS\d+' | ForEach-Object { $_.Line.Trim() } | Select-Object -Unique
if ($compileErrors) { $errors += $compileErrors }
if ($log -notmatch '\[CreateAssetBundles\] DONE') { $errors += 'no DONE line in the log' }
foreach ($n in $names) { if (-not (Test-Path (Join-Path $outDir $n))) { $errors += "missing $n" } }

Select-String -Path $LogFile -Pattern '\[CreateAssetBundles\]' | ForEach-Object { Write-Host $_.Line }
if ($errors) {
    Write-Host "FAILED (log: $LogFile):" -ForegroundColor Red
    $errors | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
    exit 1
}

$dest = Join-Path $root 'Bundles'
New-Item -ItemType Directory -Force $dest | Out-Null
foreach ($n in $names) {
    Copy-Item -Force (Join-Path $outDir $n) $dest
    Write-Host ("copied {0} ({1} bytes)" -f (Join-Path $dest $n), (Get-Item (Join-Path $dest $n)).Length)
}
Write-Host ("built in {0:F0} s" -f $sw.Elapsed.TotalSeconds)
