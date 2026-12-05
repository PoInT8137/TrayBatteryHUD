#define MyAppVersion "1.2.1"

[Setup]
AppId={{8D4F6C2B-9A3E-4E1C-9B27-3F1D6B8E4A10}
AppName=TrayBatteryHUD
AppVersion={#MyAppVersion}
AppVerName=TrayBatteryHUD {#MyAppVersion}
AppPublisher=PoInT8137
AppPublisherURL=https://github.com/PoInT8137/TrayBatteryHUD
DefaultDirName={localappdata}\Programs\TrayBatteryHUD
DefaultGroupName=TrayBatteryHUD
PrivilegesRequired=lowest
OutputDir=..\release
OutputBaseFilename=TrayBatteryHUD-Setup-{#MyAppVersion}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern dark
WizardImageFile=assets\wizard-side.bmp
WizardSmallImageFile=assets\wizard-top.bmp
SetupIconFile=..\src\TrayBatteryHUD\Assets\app.ico
DisableProgramGroupPage=yes
DisableWelcomePage=no
AppMutex=TrayBatteryHUD_SingleInstance_Mutex
CloseApplications=force
CloseApplicationsFilter=*.exe
UninstallDisplayIcon={app}\TrayBatteryHUD.exe

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "autostart"; Description: "Запускать TrayBatteryHUD автоматически при входе в Windows"; GroupDescription: "Дополнительно:"; Flags: checkedonce
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; GroupDescription: "Дополнительно:"; Flags: unchecked

[Files]
Source: "..\publish\TrayBatteryHUD.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\TrayBatteryHUD"; Filename: "{app}\TrayBatteryHUD.exe"
Name: "{group}\Удалить TrayBatteryHUD"; Filename: "{uninstallexe}"
Name: "{autodesktop}\TrayBatteryHUD"; Filename: "{app}\TrayBatteryHUD.exe"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "TrayBatteryHUD"; ValueData: """{app}\TrayBatteryHUD.exe"""; Flags: uninsdeletevalue; Tasks: autostart; Check: not IsUpgrade

[UninstallDelete]
Type: files; Name: "{localappdata}\TrayBatteryHUD\app.log"
Type: files; Name: "{localappdata}\TrayBatteryHUD\app.log.old"
Type: files; Name: "{localappdata}\TrayBatteryHUD\errors.log"
Type: files; Name: "{localappdata}\TrayBatteryHUD\errors.log.old"

[Run]
Filename: "{app}\TrayBatteryHUD.exe"; Description: "Запустить TrayBatteryHUD"; Flags: nowait postinstall

[Code]
function IsUpgrade(): Boolean;
begin
  Result := FileExists(ExpandConstant('{app}\TrayBatteryHUD.exe'));
end;
