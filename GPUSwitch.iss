[Setup]
AppName=GPUSwitch
AppVersion=1.0
DefaultDirName={autopf}\GPUSwitch
DefaultGroupName=GPUSwitch
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
SetupIconFile=icon.ico
UninstallDisplayIcon={app}\GPUSwitch.exe
OutputDir=.
OutputBaseFilename=GPUSwitch-Setup
CloseApplications=yes

[Files]
Source: "GPUSwitch.exe"; DestDir: "{app}"; Flags: ignoreversion

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"

[Icons]
Name: "{group}\GPUSwitch"; Filename: "{app}\GPUSwitch.exe"
Name: "{autodesktop}\GPUSwitch"; Filename: "{app}\GPUSwitch.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\GPUSwitch.exe"; Description: "Open GPUSwitch"; Flags: postinstall nowait skipifsilent shellexec

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im GPUSwitch.exe"; Flags: runhidden; RunOnceId: "Kill"
Filename: "{sys}\schtasks.exe"; Parameters: "/delete /tn GPUSwitch /f"; Flags: runhidden; RunOnceId: "Task"
Filename: "{sys}\WindowsPowerShell\v1.0\powershell.exe"; Parameters: "-NoProfile -Command ""Get-PnpDevice -Class Display | Where-Object FriendlyName -like '*NVIDIA*' | Enable-PnpDevice -Confirm:$false"""; Flags: runhidden; RunOnceId: "GpuOn"
