#ifndef SourceDir
  #error 请使用 package.ps1 生成完整发行目录
#endif
[Setup]
AppId={{5994B1BC-30BD-41B5-8DF4-171B848CBCE3}
AppName=MC 跨存档角色管理器
AppVersion={#ManagerVersion}
VersionInfoVersion={#ManagerFileVersion}
VersionInfoProductVersion={#ManagerFileVersion}
VersionInfoProductTextVersion={#ManagerVersion}
AppVerName=MC 跨存档角色管理器 {#ManagerVersion}
DefaultDirName={code:InstallDir}
DefaultGroupName=MC 跨存档角色管理器
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
OutputDir={#OutputRoot}
OutputBaseFilename=MC-Manager-{#ManagerVersion}-win-x64-Setup
WizardStyle=modern
Compression=lzma2/fast
SolidCompression=yes
UninstallDisplayIcon={app}\PlayerData.Desktop.exe
CloseApplications=no
RestartApplications=no
[Languages]
Name: "chinesesimp"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
[Tasks]
Name: "desktopicon"; Description: "创建桌面快捷方式"; Flags: unchecked
[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Flags: recursesubdirs createallsubdirs ignoreversion
[Icons]
Name: "{group}\MC 跨存档角色管理器"; Filename: "{app}\PlayerData.Desktop.exe"
Name: "{group}\使用说明"; Filename: "{app}\使用说明.txt"
Name: "{userdesktop}\MC 跨存档角色管理器"; Filename: "{app}\PlayerData.Desktop.exe"; Tasks: desktopicon
[Code]
function InstallDir(Param: string): string;
begin
  if DirExists('D:\') then
    Result := 'D:\MC-Manager'
  else
    Result := ExpandConstant('{localappdata}\Programs\MC-Manager');
end;
