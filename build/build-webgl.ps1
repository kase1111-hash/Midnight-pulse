# ============================================================================
# Nightflow - WebGL build (Windows)
# Generates a Unity project from src/ and builds the browser version.
#
#   .\build\build-webgl.ps1 [-Development] [-Output <folder>] [-UnityPath <Unity.exe>]
# ============================================================================

param(
    [string]$UnityPath = $env:UNITY_PATH,
    [string]$Output,
    [switch]$Development
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $PSScriptRoot
$Project = Join-Path $Root ".webgl-project"
$Dist = Join-Path $Root "dist"
if (-not $Output) { $Output = Join-Path $Dist "webgl" }

if (-not $UnityPath) {
    $UnityPath = Get-ChildItem "$env:ProgramFiles\Unity\Hub\Editor\2022.3.*\Editor\Unity.exe" -ErrorAction SilentlyContinue |
        Sort-Object FullName | Select-Object -Last 1 -ExpandProperty FullName
}
if (-not $UnityPath -or -not (Test-Path $UnityPath)) {
    Write-Host "Unity 2022.3 with WebGL Build Support was not found. Pass -UnityPath <path to Unity.exe>." -ForegroundColor Red
    exit 1
}

# Refresh the sources but keep Library, so later builds are incremental, and
# Unity's .meta files: they hold the IDs that link generated assets to scripts
$Sources = Join-Path $Project "Assets\Nightflow"
$Templates = Join-Path $Project "Assets\WebGLTemplates"
$Packages = Join-Path $Project "Packages"
New-Item -ItemType Directory -Force -Path $Sources, $Templates, $Packages, $Dist, $Output | Out-Null
Get-ChildItem $Sources, $Templates -Recurse -File |
    Where-Object { $_.Extension -ne ".meta" } | Remove-Item -Force
Copy-Item -Recurse -Force (Join-Path $Root "src\*") $Sources
Copy-Item -Recurse -Force (Join-Path $PSScriptRoot "webgl\WebGLTemplates\*") $Templates
Copy-Item -Force (Join-Path $PSScriptRoot "webgl\Packages\manifest.json") $Packages

$Version = (Get-Content (Join-Path $Root "VERSION") -First 1).Trim()
$Log = Join-Path $Dist "unity-webgl.log"
Write-Host "Unity: $UnityPath"
Write-Host "Log:   $Log"

$buildArgs = @(
    "-batchmode", "-nographics", "-quit",
    "-projectPath", "`"$Project`"", "-buildTarget", "WebGL",
    "-executeMethod", "Nightflow.Editor.NightflowWebGLBuild.Build",
    "-nightflowOutput", "`"$Output`"", "-nightflowVersion", $Version,
    "-logFile", "`"$Log`""
)
if ($Development) { $buildArgs += "-nightflowDevelopment" }

$process = Start-Process -FilePath $UnityPath -ArgumentList $buildArgs -Wait -PassThru -NoNewWindow
if ($process.ExitCode -ne 0) {
    Write-Host "Build failed (exit code $($process.ExitCode)). First errors in ${Log}:" -ForegroundColor Red
    Select-String -Path $Log -Pattern 'error [A-Z]+[0-9]+:|error:|Exception:|\[NightflowWebGLBuild\]|No valid Unity Editor license' -ErrorAction SilentlyContinue |
        ForEach-Object { $_.Line } | Sort-Object -Unique | Select-Object -First 30 | ForEach-Object { Write-Host $_ }
    exit $process.ExitCode
}

Write-Host "Built: $Output" -ForegroundColor Green
Write-Host "Play:  py -m http.server 8080 -d `"$Output`"   then open http://localhost:8080"
