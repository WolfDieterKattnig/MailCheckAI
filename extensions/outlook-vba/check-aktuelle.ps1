# MailCheckAI – PowerShell-Variante (Office 2019 / klassisches Outlook)
#
# Prüft die aktuell geöffnete Mail oder die markierten Mails über die
# Outlook-COM-Schnittstelle – ohne VBA und ohne Makro-Richtlinien.
#
#Aufruf:  powershell -ExecutionPolicy Bypass -File check-aktuelle.ps1

$AppPfad = "C:\Program Files\MailCheckAI\MailCheckAI.exe"

$ol = $null
try {
    $ol = [System.Runtime.InteropServices.Marshal]::GetActiveObject("Outlook.Application")
} catch {
    Write-Host "Outlook ist nicht (COM) erreichbar. Bitte Outlook öffnen und erneut versuchen." -ForegroundColor Red
    exit 1
}

$pfade = @()

# 1) Offenes Inspector-Fenster
$insp = $ol.ActiveInspector
if ($insp -and $insp.CurrentItem -and $insp.CurrentItem.Class -eq 43) {
    $tmp = Join-Path $env:TEMP ("MailCheckAI_" + (Get-Date -Format "yyyyMMdd_HHmmss_fff") + ".msg")
    $insp.CurrentItem.SaveAs($tmp, 3)  # 3 = olMSG
    $pfade += $tmp
}

# 2) Sonst markierte Mails (max. 10)
if ($pfade.Count -eq 0) {
    $sel = $ol.ActiveExplorer.Selection
    $i = 0
    foreach ($item in $sel) {
        if ($i -ge 10) { break }
        if ($item.Class -eq 43) {
            $tmp = Join-Path $env:TEMP ("MailCheckAI_" + (Get-Date -Format "yyyyMMdd_HHmmss_fff") + "_" + $i + ".msg")
            $item.SaveAs($tmp, 3)
            $pfade += $tmp
            $i++
        }
    }
}

if ($pfade.Count -eq 0) {
    Write-Host "Keine Mail zum Prüfen gefunden (Mail öffnen oder markieren)." -ForegroundColor Yellow
    exit 0
}

if (-not (Test-Path $AppPfad)) {
    Write-Host "MailCheckAI nicht gefunden unter: $AppPfad" -ForegroundColor Red
    exit 1
}

Start-Process -FilePath $AppPfad -ArgumentList ($pfade | ForEach-Object { '"' + $_ + '"' })
Write-Host ("Übergeben: " + $pfade.Count + " Mail(s) an MailCheckAI.") -ForegroundColor Green