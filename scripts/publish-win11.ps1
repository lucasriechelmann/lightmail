<#
.SYNOPSIS
    Builds and packages a self-contained, ReadyToRun Windows 11 x64 release of LightMail.
#>
param(
    [string]$Version = "1.1.0"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$outDir = Join-Path $repoRoot "dist\LightMail-win-x64"
$zipPath = Join-Path $repoRoot "dist\LightMail-$Version-win-x64.zip"

Write-Host "Publishing LightMail $Version (win-x64, Self-Contained, ReadyToRun)..." -ForegroundColor Cyan
dotnet publish (Join-Path $repoRoot "src\LightMail.App\LightMail.App.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishReadyToRun=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $outDir

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Compress-Archive -Path "$outDir\*" -DestinationPath $zipPath

Write-Host "Done! Portable Windows 11 package created at: $zipPath" -ForegroundColor Green
