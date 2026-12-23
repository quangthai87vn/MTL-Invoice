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
Uninstallable=not ExtractOnly
CreateUninstallRegKey=not ExtractOnly
OutputBaseFilename=MTL.Invoice.Collector-{#AppVersion}-win-x64-Setup

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\MTL Invoice Collector"; Filename: "{app}\MTL.Invoice.Collector.exe"; WorkingDir: "{app}"; Check: not ExtractOnly
Name: "{group}\MTL Invoice Collector - Huong dan"; Filename: "{app}\VAN-HANH.html"; Check: not ExtractOnly

[Code]
function ExtractOnly: Boolean;
begin
  Result := ExpandConstant('{param:EXTRACTONLY|0}') = '1';
end;
