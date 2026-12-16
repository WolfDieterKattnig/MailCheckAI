; MailCheckAI – Inno Setup Skript
; Build: 1) dotnet publish (siehe build.ps1)  2) ISCC MailCheckAI.iss
; Voraussetzung: Inno Setup 6.x (https://jrsoftware.org/isinfo.php)

#define MyAppName "MailCheckAI"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "MailCheckAI"
#define MyAppExeName "MailCheckAI.exe"
#define MyAppURL "https://example.local/mailcheckai"

[Setup]
AppId={{8F4C2A1E-5B3D-4E7A-9C6F-1D2E3F4A5B6C}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=MailCheckAI-Setup-{#MyAppVersion}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
SetupIconFile=..\src\MailCheckAI\Assets\app.ico

[Languages]
Name: "german"; MessagesFile: "compiler:Languages\German.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon} (E-Mails kann man auf das Icon ziehen!)"; GroupDescription: "{cm:AdditionalIcons}"; Flags: checkedonce
Name: "fileassoc"; Description: "Dateiverknüpfung registrieren: .eml/.msg per Doppelklick prüfen (für Outlook 365 ohne Drag & Drop)"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Publish-Ausgabe (self-contained, siehe build.ps1)
Source: "..\dist\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
; Standard-Konfiguration als Vorlage (wird NICHT überschrieben, wenn vorhanden)
Source: "..\docs\admin\config.machine.json"; DestDir: "{commonappdata}\MailCheckAI"; Flags: onlyifdoesntexist uninsneveruninstall

[Registry]
; Dateiverknüpfungen (optional, Task "fileassoc"): gespeicherte Mails per
; Doppelklick direkt in MailCheckAI öffnen – Workaround für Outlook 365.
Root: HKLM; Subkey: "Software\Classes\.eml"; ValueType: string; ValueData: "URL:MailCheckAI.eml"; Flags: uninsdeletekeyifempty; Tasks: fileassoc
Root: HKLM; Subkey: "Software\Classes\.msg"; ValueType: string; ValueData: "URL:MailCheckAI.msg"; Flags: uninsdeletekeyifempty; Tasks: fileassoc
Root: HKLM; Subkey: "Software\Classes\MailCheckAI.eml\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Flags: uninsdeletekey; Tasks: fileassoc
Root: HKLM; Subkey: "Software\Classes\MailCheckAI.msg\shell\open\command"; ValueType: string; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Flags: uninsdeletekey; Tasks: fileassoc

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// Nach der Installation: Hinweis auf Admin-Konfiguration
procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
  begin
    if not FileExists(ExpandConstant('{commonappdata}\MailCheckAI\config.json')) then
      MsgBox('MailCheckAI wurde installiert.' + #13#10#13#10 +
             'WICHTIG für Administratoren:' + #13#10 +
             'Die Konfigurationsvorlage liegt unter:' + #13#10 +
             'C:\ProgramData\MailCheckAI\config.json' + #13#10 + #13#10 +
             'Dort können LLM-API, Mailserver und Admin-Empfaengeradresse' + #13#10 +
             'zentral für alle Nutzer vorbereitet werden.',
             mbInformation, MB_OK);
  end;
end;