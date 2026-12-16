$dll = Get-ChildItem "$env:USERPROFILE\.nuget\packages\mimekit.core" -Recurse -Filter MimeKit.dll |
    Where-Object { $_.FullName -match "net" } | Select-Object -First 1
Write-Host "DLL: $($dll.FullName)"
$asm = [System.Reflection.Assembly]::LoadFrom($dll.FullName)
$mp = $asm.GetType('MimeKit.MimePart')
Write-Host "--- MimePart Properties ---"
$mp.GetProperties() | ForEach-Object { "$($_.PropertyType.Name) $($_.Name)" } | Sort-Object
$ct = $asm.GetType('MimeKit.ContentType')
Write-Host "--- ContentType Properties ---"
$ct.GetProperties() | ForEach-Object { "$($_.PropertyType.Name) $($_.Name)" } | Sort-Object