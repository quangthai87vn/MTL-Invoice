#ifndef Payload
  #error Build with build.ps1 -Installer to use a verified publish directory.
#endif

[Setup]
AppId={{C84D469B-B91D-47F5-B153-0A68007DF7AE}
AppName=MTL Invoice Collector
AppVersion={#AppVersion}
AppPublisher=MTL Technology
VersionInfoVersion={#AppVersion}.0
DefaultDirName={localappdata}\Programs\MTL Invoice Collector
DefaultGroupName=MTL Invoice Collector
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
DisableProgramGroupPage=yes
DisableDirPage=no
SetupIconFile=Desktop\MTL.ico
UninstallDisplayIcon={app}\MTL.Invoice.Collector.exe
Compression=lzma2/fast
SolidCompression=yes
CloseApplications=no
RestartApplications=no
SetupMutex=Local\MTL-Collector-C84D469B-Setup
Uninstallable=not ExtractOnly
CreateUninstallRegKey=not ExtractOnly
OutputBaseFilename=MTL.Invoice.Collector-{#AppVersion}-win-x64-Setup

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
Root: HKCU; Subkey: "Software\MTL Technology\Invoice Collector"; ValueType: string; ValueName: "InstallLocation"; ValueData: "{app}"; Flags: uninsdeletevalue uninsdeletekeyifempty; Check: not ExtractOnly

[Icons]
Name: "{userdesktop}\MTL Invoice Collector"; Filename: "{app}\MTL.Invoice.Collector.exe"; WorkingDir: "{app}"; Check: not ExtractOnly
Name: "{group}\MTL Invoice Collector"; Filename: "{app}\MTL.Invoice.Collector.exe"; WorkingDir: "{app}"; Check: not ExtractOnly
Name: "{group}\MTL Invoice Collector - Huong dan"; Filename: "{app}\VAN-HANH.html"; Check: not ExtractOnly

[Code]
function ExtractOnly: Boolean;
begin
  Result := ExpandConstant('{param:EXTRACTONLY|0}') = '1';
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  I: Integer;
begin
  Result := '';
  if ExtractOnly then exit;
  if ExpandConstant('{param:MTLUPDATE|0}') = '1' then begin
    { Give the closing desktop process time to release its files. }
    Sleep(1200);
    for I := 1 to 30 do begin
      if not CheckForMutexes('Local\MTL-Collector-C84D469B-InUse') then break;
      Sleep(500);
    end;
  end;
  if CheckForMutexes('Local\MTL-Collector-C84D469B-InUse') then
    Result := 'Close all MTL Invoice Collector windows before installing.';
end;
