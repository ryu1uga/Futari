; Instalador de Futari para Windows. Se genera con installer\crear-instalador.ps1
;
; La bóveda, los contactos y los ajustes viven en %LOCALAPPDATA%\Futari. El instalador nunca los toca:
; no instales el programa en esa carpeta ni la agregues a [UninstallDelete].

#ifndef SourceDir
  #define SourceDir "..\artifacts\windows"
#endif
#define AppExe "Futari.exe"
; La versión sale del .exe, que la toma de Directory.Build.props.
#define AppVersion Trim(GetFileProductVersion(SourceDir + "\" + AppExe))
#if AppVersion == ""
  #error Futari.exe no tiene version
#endif
#if Pos("+", AppVersion) > 0
  #define AppVersion Copy(AppVersion, 1, Pos("+", AppVersion) - 1)
#endif

[Setup]
; No cambies AppId: es lo que permite actualizar encima de una versión instalada.
AppId={{6C0B1C9E-4B57-4E0B-9B1E-2F1D7A5C83F4}
AppName=Futari
AppVersion={#AppVersion}
AppVerName=Futari {#AppVersion}
AppPublisher=Ryuichi Oshiro
#if Ver >= EncodeVer(6,0,0)
DefaultDirName={autopf}\Futari
#else
DefaultDirName={pf}\Futari
#endif
DisableProgramGroupPage=yes
DisableDirPage=yes
MinVersion=10.0.19041
; Administrador: para Archivos de programa y la regla del Firewall.
PrivilegesRequired=admin
#if Ver >= EncodeVer(6,3,0)
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
#else
ArchitecturesAllowed=x64
ArchitecturesInstallIn64BitMode=x64
#endif
; Si Futari está abierto al actualizar, ofrece cerrarlo.
CloseApplications=yes
RestartApplications=no
OutputDir=..\Releases
OutputBaseFilename=Futari-{#AppVersion}-instalador
SetupIconFile=..\src\Futari.Desktop\Assets\futari.ico
UninstallDisplayIcon={app}\{#AppExe}
Compression=lzma2
SolidCompression=yes

[Languages]
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"
Name: "firewall"; Description: "Permitir que Futari reciba archivos por Tailscale"; GroupDescription: "Firewall de Windows:"

[InstallDelete]
; Restos de una versión anterior de VLC.
Type: filesandordirs; Name: "{app}\libvlc"

[Files]
Source: "{#SourceDir}\*"; DestDir: "{app}"; Excludes: "*.pdb,\libvlc\win-arm64"; Flags: recursesubdirs createallsubdirs ignoreversion

[Icons]
Name: "{commonprograms}\Futari"; Filename: "{app}\{#AppExe}"
Name: "{commondesktop}\Futari"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; Solo este programa y solo desde direcciones de Tailscale. Se borra antes para no repetirla al actualizar.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Futari"""; Flags: runhidden; StatusMsg: "Configurando el Firewall..."
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""Futari"" dir=in action=allow protocol=TCP program=""{app}\{#AppExe}"" remoteip=100.64.0.0/10,fd7a:115c:a1e0::/48"; Flags: runhidden; StatusMsg: "Configurando el Firewall..."; Tasks: firewall
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,Futari}"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall delete rule name=""Futari"""; Flags: runhidden; RunOnceId: "FutariFirewall"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if (CurUninstallStep = usPostUninstall) and (not UninstallSilent) then
    MsgBox('Futari se desinstaló. Tu bóveda sigue en este equipo y volverá a aparecer si lo instalas de nuevo.' + #13#10#13#10 +
      'Para borrarla para siempre, elimina la carpeta Futari dentro de %LOCALAPPDATA%.', mbInformation, MB_OK);
end;
