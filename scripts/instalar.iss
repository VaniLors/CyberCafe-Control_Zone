; Instalador de CyberCafé.
; Requiere Inno Setup 6 (https://jrsoftware.org/isinfo.php).
; Antes de compilarlo hay que ejecutar publicar.ps1 para llenar dist\central y dist\agente.

#define MyAppName "CyberCafe-Control"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "CyberCafe-Control"

[Setup]
AppId={{8B4A2E3C-9D41-4C7B-9A2E-6F1D5B0C7E11}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
DefaultDirName={autopf}\CyberCafe-Control
DisableProgramGroupPage=yes
PrivilegesRequired=admin
OutputDir=..\instalador
OutputBaseFilename=CyberCafe-Control v1.0.0
Compression=lzma
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
SetupIconFile=..\src\CyberCafe.Desktop\Assets\zona-gamer.ico
UninstallDisplayIcon={app}\CyberCafe.Desktop.exe

[Dirs]
; Los datos no van junto al exe: la central los crea en ProgramData. Dar permiso de
; escritura aquí evita que la base quede de solo lectura si la abre otro usuario Windows.
Name: "{commonappdata}\CyberCafe"; Permissions: users-modify; Flags: uninsneveruninstall

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"

[Components]
Name: "server"; Description: "Servidor (central) · se instala en la PC del dueño"; Flags: exclusive
Name: "client"; Description: "Cliente (PC) · se instala en cada PC del local"; Flags: exclusive

[Files]
Source: "..\dist\central\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: server
Source: "..\dist\agente\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs; Components: client
Source: "..\scripts\reparar-permisos.ps1"; DestDir: "{app}"; DestName: "Reparar permisos.ps1"; Components: server

[Icons]
Name: "{autoprograms}\CyberCafe-Control Servidor"; Filename: "{app}\CyberCafe.Desktop.exe"; IconFilename: "..\src\CyberCafe.Desktop\Assets\zona-gamer.ico"; Components: server
Name: "{autoprograms}\CyberCafe-Control Agente"; Filename: "{app}\CyberCafe.Agent.exe"; IconFilename: "..\src\CyberCafe.Agent\Assets\zona-gamer.ico"; Components: client
Name: "{commonstartup}\CyberCafe-Control Servidor"; Filename: "{app}\CyberCafe.Desktop.exe"; IconFilename: "..\src\CyberCafe.Desktop\Assets\zona-gamer.ico"; Components: server
Name: "{commonstartup}\CyberCafe-Control Agente"; Filename: "{app}\CyberCafe.Agent.exe"; IconFilename: "..\src\CyberCafe.Agent\Assets\zona-gamer.ico"; Components: client

[Run]
; Solo la central necesita abrir el puerto 5080 hacia la red local.
Filename: "{sys}\netsh.exe"; Parameters: "advfirewall firewall add rule name=""CyberCafe 5080"" dir=in action=allow protocol=TCP localport=5080 profile=private"; Components: server; Flags: runhidden waituntilterminated
; En actualizaciones la base ya existe: heredar el permiso de la carpeta no basta.
Filename: "{sys}\icacls.exe"; Parameters: """{commonappdata}\CyberCafe"" /grant *S-1-5-32-545:(OI)(CI)M /T /C"; Components: server; Flags: runhidden waituntilterminated

[Messages]
SelectComponentsLabel2=Elige el papel de este equipo. Solo se puede instalar uno por ejecución del instalador.
