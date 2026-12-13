[Setup]
AppId=io.github.incendiocodm.coalpdf
AppName=CoalPDF
AppVersion={#AppVersion}
AppPublisher=CoalPDF contributors
AppPublisherURL=https://github.com/INCENDIOCODM/CoalPDF-desktop
DefaultDirName={localappdata}\Programs\CoalPDF
DefaultGroupName=CoalPDF
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed={#TargetArch}
ArchitecturesInstallIn64BitMode={#TargetArch}
SetupIconFile=..\src\CoalPDF.Desktop\Assets\CoalPDF.ico
UninstallDisplayIcon={app}\CoalPDF.exe
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
OutputDir={#OutputDir}
OutputBaseFilename={#SetupName}

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\CoalPDF"; Filename: "{app}\CoalPDF.exe"
Name: "{autodesktop}\CoalPDF"; Filename: "{app}\CoalPDF.exe"; Tasks: desktopicon

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Run]
Filename: "{app}\CoalPDF.exe"; Description: "{cm:LaunchProgram,CoalPDF}"; Flags: nowait postinstall skipifsilent
