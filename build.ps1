# MailCheckAI Build-Skript
# 1) Self-contained Publish (kein .NET zur Laufzeit noetig)
# 2) Optional: Inno-Setup-Installer bauen (wenn ISCC installiert)
#
# Nutzung:  powershell -ExecutionPolicy Bypass -File build.ps1 [-Installer]

param([switch]$Installer)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$proj = Join-Path $root "src\MailCheckAI\MailCheckAI.csproj"
$dist = Join-Path $root "dist"

Write-Host "=== Publish (self-contained, win-x64, single-file) ===" -ForegroundColor Cyan
dotnet publish $proj -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -o (Join-Path $dist "publish")

if ($LASTEXITCODE -ne 0) { throw "Publish fehlgeschlagen." }

Write-Host ""
Write-Host "=== Fertig: dist\publish\MailCheckAI.exe ===" -ForegroundColor Green

if ($Installer) {
    $iscc = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if (-not $iscc) {
        foreach ($p in @(
            "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
            "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe")) {
            if (Test-Path $p) { $iscc = $p; break }
        }
    }
    if (-not $iscc) {
        Write-Warning "Inno Setup (ISCC.exe) nicht gefunden. Installer uebersprungen."
        Write-Warning "Installation von Inno Setup 6: https://jrsoftware.org/isdownload.php"
        exit 0
    }

    Write-Host "=== Baue Installer ===" -ForegroundColor Cyan
    & $iscc (Join-Path $root "installer\MailCheckAI.iss")
    if ($LASTEXITCODE -ne 0) { throw "Inno Setup fehlgeschlagen." }
    Write-Host "=== Fertig: dist\MailCheckAI-Setup-1.0.0.exe ===" -ForegroundColor Green
}