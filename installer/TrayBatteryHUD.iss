[Setup]
AppId={{8D4F6C2B-9A3E-4E1C-9B27-3F1D6B8E4A10}
AppName=TrayBatteryHUD
AppVersion=1.0.3
AppVerName=TrayBatteryHUD 1.0.3
AppPublisher=PoInT8137
AppPublisherURL=https://github.com/PoInT8137/TrayBatteryHUD
DefaultDirName={localappdata}\Programs\TrayBatteryHUD
DefaultGroupName=TrayBatteryHUD
PrivilegesRequired=lowest
OutputDir=..\release
OutputBaseFilename=TrayBatteryHUD-Setup-1.0.3
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
DisableProgramGroupPage=yes
AppMutex=TrayBatteryHUD_SingleInstance_Mutex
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
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "TrayBatteryHUD"; ValueData: """{app}\TrayBatteryHUD.exe"""; Flags: uninsdeletevalue; Tasks: autostart

[Run]
Filename: "{app}\TrayBatteryHUD.exe"; Description: "Запустить TrayBatteryHUD"; Flags: nowait postinstall skipifsilent
