; ============================================================
;  SOK - Instalador para Windows x64 (Inno Setup 6)
;  Compilar: iscc /DMyAppVersion=1.0.0 installer\SOK.iss
;  Requiere que artifacts\publish contenga la publicacion
;  self-contained generada por scripts\installer.ps1.
; ============================================================

#ifndef MyAppVersion
  #define MyAppVersion "1.0.0"
#endif

#define MyAppName "SOK"
#define MyAppPublisher "Edgar Adrian Flores Herrera"
#define MyAppURL "https://github.com/EdgarAdrian2004/sok"
#define MyAppExeName "SOK.UI.exe"

[Setup]
; El AppId debe permanecer igual entre versiones para que Windows
; actualice la instalacion en lugar de crear una entrada nueva.
AppId={{7F3C2A91-5D84-4E6B-9A17-C8B2D4F06E53}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
VersionInfoVersion={#MyAppVersion}.0
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
OutputDir=..\artifacts\installer
OutputBaseFilename=SOK-Setup-{#MyAppVersion}-x64
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
; Icono del instalador y de la entrada de Programs and Features.
SetupIconFile=..\src\SOK.UI\Assets\sok.ico
PrivilegesRequired=admin
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
CloseApplications=yes
RestartApplications=no
; La aplicacion usa esta mutex para impedir una segunda instancia.
AppMutex=Global\SOK.SingleInstance

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\artifacts\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  DataDir: String;
  Prompt: String;
begin
  if CurUninstallStep <> usPostUninstall then
    Exit;

  DataDir := ExpandConstant('{localappdata}\SOK');
  if not DirExists(DataDir) then
    Exit;

  Prompt := '¿Desea eliminar también la base de datos, la bitácora y los respaldos de SOK?' + #13#10 + #13#10 +
            'Si responde No, los datos se conservarán en:' + #13#10 + DataDir;

  if SuppressibleMsgBox(Prompt, mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES then
    DelTree(DataDir, True, True, True);
end;
