param(
    [string]$RimWorldDir = "C:\SteamLibrary\steamapps\common\RimWorld",
    [string]$HarmonyDll = "C:\SteamLibrary\steamapps\workshop\content\294100\2009463077\1.7\Assemblies\0Harmony.dll",
    [switch]$SkipDeploy
)

$ErrorActionPreference = "Stop"

$projectFile = Join-Path $PSScriptRoot "Source\CutsceneFramework\CutsceneFramework.csproj"
Write-Host "[1/2] Compiling CutsceneFramework against RimWorld 1.7..." -ForegroundColor Cyan

& dotnet build $projectFile -c Release `
    "-p:RimWorldDir=$RimWorldDir" `
    "-p:HarmonyDll=$HarmonyDll"

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE."
}

if (-not $SkipDeploy) {
    $targetModDir = Join-Path $RimWorldDir "Mods\CutsceneFramework"
    Write-Host "[2/2] Syncing mod files to $targetModDir ..." -ForegroundColor Cyan

    if (Test-Path $targetModDir) {
        Remove-Item -Path (Join-Path $targetModDir "About") -Recurse -Force -ErrorAction SilentlyContinue
        Remove-Item -Path (Join-Path $targetModDir "1.7") -Recurse -Force -ErrorAction SilentlyContinue
    }
    New-Item -ItemType Directory -Path $targetModDir -Force | Out-Null

    Copy-Item -Path (Join-Path $PSScriptRoot "About") -Destination $targetModDir -Recurse -Force
    Copy-Item -Path (Join-Path $PSScriptRoot "1.7") -Destination $targetModDir -Recurse -Force
    if (Test-Path (Join-Path $PSScriptRoot "README.md")) {
        Copy-Item -Path (Join-Path $PSScriptRoot "README.md") -Destination $targetModDir -Force
    }

    Write-Host "Successfully built and deployed CutsceneFramework to RimWorld 1.7 Mods folder!" -ForegroundColor Green
} else {
    Write-Host "[2/2] Skipped deployment (-SkipDeploy specified)." -ForegroundColor Yellow
}
