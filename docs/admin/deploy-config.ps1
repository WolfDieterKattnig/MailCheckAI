# MailCheckAI – Admin Deployment-Skript
# Kopiert die zentrale Konfiguration nach C:\ProgramData\MailCheckAI\config.json
# und setzt passende NTFS-Rechte (Normaluser: lesen, Admins: schreiben).
#
# Nutzung (als Admin):
#   powershell -ExecutionPolicy Bypass -File deploy-config.ps1 -Source config.machine.json

param(
    [string]$Source = (Join-Path $PSScriptRoot "config.machine.json"),
    [string]$Recipient = "",
    [string]$ApiKey = "",
    [string]$SmtpHost = ""
)

$ErrorActionPreference = "Stop"

# Falls Administrator-Kommandos noetig:
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Warning "Ohne Admin-Rechte kann C:\ProgramData nicht garantiert beschrieben werden."
}

$targetDir = "$env:ProgramData\MailCheckAI"
$targetFile = Join-Path $targetDir "config.json"

if (-not (Test-Path $Source)) { throw "Quelldatei nicht gefunden: $Source" }

# Optionale Overrides anwenden
$json = Get-Content $Source -Raw | ConvertFrom-Json
if ($Recipient) { $json.Admin.Recipient = $Recipient }
if ($ApiKey)    { $json.Llm.ApiKey = $ApiKey }
if ($SmtpHost)  { $json.Sender.Smtp.Host = $SmtpHost }

New-Item -ItemType Directory -Force -Path $targetDir | Out-Null
$json | ConvertTo-Json -Depth 10 | Set-Content -Path $targetFile -Encoding UTF8

# Rechte: Admins + SYSTEM volle Zugriff, User nur lesen
icacls $targetDir /inheritance:r /grant "SYSTEM:(OI)(CI)F" "Administrators:(OI)(CI)F" "Users:(OI)(CI)RX" /T | Out-Null
icacls $targetFile /inheritance:r /grant "SYSTEM:F" "Administrators:F" "Users:RX" | Out-Null

Write-Host "Konfiguration deploymentsbereit: $targetFile" -ForegroundColor Green
Write-Host "  Admin-Empfaenger : $($json.Admin.Recipient)"
Write-Host "  KI aktiv         : $($json.Llm.Enabled) / Modell $($json.Llm.Model)"
Write-Host "  Versand          : $($json.Sender.Mode)"
Write-Host ""
Write-Host "Hinweis: API-Key und SMTP-Passwort dort eintragen (oder Deploy-Skript"
Write-Host "mit -ApiKey / -Recipient aufrufen). Die Datei ist für Nutzer schreibgeschuetzt."