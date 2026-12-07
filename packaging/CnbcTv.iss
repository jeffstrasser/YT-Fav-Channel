#if VER < EncodeVer(6, 7, 0)
  #error Inno Setup 6.7 or later is required.
#endif

#ifndef ReleaseNumber
  #error ReleaseNumber is required.
#endif
#ifndef PayloadDir
  #error PayloadDir is required.
#endif
#ifndef InstallerOutput
  #error InstallerOutput is required.
#endif

[Setup]
AppId=CnbcTv.Desktop
AppName=CNBC TV
AppVersion={#ReleaseNumber}
AppVerName=CNBC TV {#ReleaseNumber}
AppPublisher=FuzzyDoodle Software
AppSupportURL=https://github.com/jeffstrasser/youtube-CNBC-desktop/issues
VersionInfoVersion={#ReleaseNumber}.0.0.0
DefaultDirName={localappdata}\Programs\CnbcTv
DefaultGroupName=CNBC TV
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
MinVersion=10.0.19045
ArchitecturesAllowed=x86os or x64os or arm64
ArchitecturesInstallIn64BitMode=x64os or arm64
AppMutex=Local\CnbcTv.Desktop
CloseApplications=no
RestartApplications=no
UninstallDisplayIcon={app}\FavoriteChannelTV.exe
SetupIconFile=..\src\CnbcTv\Assets\CnbcTv.ico
InfoBeforeFile=..\PRIVACY.md
WizardStyle=modern
Compression=lzma2/normal
SolidCompression=yes
OutputDir={#InstallerOutput}
OutputBaseFilename=favorite-channel-tv-{#ReleaseNumber}-setup
#ifdef PrivateSigning
SignTool=FuzzyDoodle
SignedUninstaller=yes
#endif

[Messages]
WelcomeLabel2=This will install CNBC TV {#ReleaseNumber} for your Windows user account only. Setup automatically chooses the native x64, ARM64 or x86 build for your PC.%n%nMicrosoft Edge WebView2 Runtime and a YouTube TV subscription carrying CNBC are required. No television content or subscription is included.%n%nSetup does not install WebView2 automatically. If it is missing, use the app's Install WebView2 runtime menu item, then restart the app.

[Files]
Source: "{#PayloadDir}\x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsNativeX64
Source: "{#PayloadDir}\arm64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsNativeArm64
Source: "{#PayloadDir}\x86\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Check: IsNativeX86

[Icons]
Name: "{group}\Favorite Channel TV"; Filename: "{app}\FavoriteChannelTV.exe"; WorkingDir: "{app}"
Name: "{group}\Uninstall Favorite Channel TV"; Filename: "{uninstallexe}"

[Run]
Filename: "{app}\FavoriteChannelTV.exe"; Description: "Launch Favorite Channel TV"; Flags: nowait postinstall skipifsilent unchecked

[InstallDelete]
Type: files; Name: "{app}\CnbcTv.exe"
Type: files; Name: "{app}\CnbcTv.dll"
Type: files; Name: "{app}\CnbcTv.deps.json"
Type: files; Name: "{app}\CnbcTv.runtimeconfig.json"
Type: files; Name: "{app}\CnbcTv.pdb"
Type: filesandordirs; Name: "{app}\UpdateHelper"
Type: files; Name: "{group}\CNBC TV.lnk"
Type: files; Name: "{group}\Uninstall CNBC TV.lnk"

[Code]
function IsNativeX64: Boolean;
begin
  Result := ProcessorArchitecture = paX64;
end;

function IsNativeArm64: Boolean;
begin
  Result := ProcessorArchitecture = paArm64;
end;

function IsNativeX86: Boolean;
begin
  Result := ProcessorArchitecture = paX86;
end;
