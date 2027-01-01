; Makes one Setup file that other people can install without any developer tools.
[Setup]
AppId={{6B7B0B0E-6F0B-4C7E-9E43-3E1D8B8B52A1}
AppName=PARAFAC Studio
AppVersion=1.4.0
AppVerName=PARAFAC Studio 1.4.0
AppPublisher=Dr. Monika and Dr. Rahul Raoniar
AppCopyright=Copyright (c) 2026 Dr. Monika and Dr. Rahul Raoniar
VersionInfoVersion=1.4.0.3
DefaultDirName={localappdata}\Programs\ParafacStudio
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir=dist
OutputBaseFilename=PARAFAC_Studio_Setup
Compression=lzma2/max
SolidCompression=yes
LZMANumBlockThreads=4
WizardStyle=modern
SetupIconFile=assets\logo.ico
WizardImageFile=assets\wizard_1.bmp,assets\wizard_2.bmp
WizardSmallImageFile=assets\wizard_small_55.bmp,assets\wizard_small_110.bmp
LicenseFile=TERMS.txt
InfoBeforeFile=installer_info.txt
; Show every page, as people expect from an installer.
DisableWelcomePage=no
DisableDirPage=no
DisableProgramGroupPage=yes
CloseApplications=yes
ChangesEnvironment=yes
UninstallDisplayName=PARAFAC Studio
UninstallDisplayIcon={app}\app\ParafacStudio.exe

[Tasks]
Name: "desktopicon"; Description: "Put a shortcut on the desktop"; GroupDescription: "Shortcuts:"
Name: "addpath"; Description: "Make the terminal command ""parafac"" available (for advanced users)"; GroupDescription: "Terminal:"; Flags: unchecked

[InstallDelete]
; Files of an older version must not mix with the new ones. Projects and data are never stored here.
Type: filesandordirs; Name: "{app}\app"
Type: filesandordirs; Name: "{app}\cli"

[Files]
Source: "dist\app\*"; DestDir: "{app}\app"; Flags: recursesubdirs ignoreversion
Source: "dist\cli\*"; DestDir: "{app}\cli"; Flags: recursesubdirs ignoreversion
Source: "LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "TERMS.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\PARAFAC Studio"; Filename: "{app}\app\ParafacStudio.exe"
Name: "{autodesktop}\PARAFAC Studio"; Filename: "{app}\app\ParafacStudio.exe"; Tasks: desktopicon

[Messages]
WizardLicense=Terms and Conditions
LicenseLabel=Please read the terms and the MIT License before you continue.
LicenseLabel3=Please read the following terms and conditions. You must accept them before you can continue with the installation.
LicenseAccepted=I &agree to the terms and conditions
LicenseNotAccepted=I &do not agree

[Run]
Filename: "{app}\app\ParafacStudio.exe"; Description: "Start PARAFAC Studio now"; Flags: postinstall nowait skipifsilent

[Code]
function UserPath: String;
begin
  if not RegQueryStringValue(HKCU, 'Environment', 'Path', Result) then Result := '';
end;

procedure CurStepChanged(CurStep: TSetupStep);
var P, Dir: String;
begin
  if (CurStep = ssPostInstall) and WizardIsTaskSelected('addpath') then
  begin
    P := UserPath; Dir := ExpandConstant('{app}\cli');
    if Pos(';' + Lowercase(Dir) + ';', ';' + Lowercase(P) + ';') = 0 then
    begin
      if (P <> '') and (P[Length(P)] <> ';') then P := P + ';';
      RegWriteExpandStringValue(HKCU, 'Environment', 'Path', P + Dir);
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var P, Dir: String; I: Integer;
begin
  if CurUninstallStep = usPostUninstall then
  begin
    P := ';' + UserPath + ';'; Dir := ';' + ExpandConstant('{app}\cli') + ';';
    I := Pos(Lowercase(Dir), Lowercase(P));
    if I > 0 then
    begin
      Delete(P, I, Length(Dir) - 1);
      if (Length(P) > 0) and (P[1] = ';') then Delete(P, 1, 1);
      if (Length(P) > 0) and (P[Length(P)] = ';') then Delete(P, Length(P), 1);
      RegWriteExpandStringValue(HKCU, 'Environment', 'Path', P);
    end;
  end;
end;
