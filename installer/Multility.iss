; Instalador do Multility (Inno Setup 6.7+). Só para o usuário atual: não pede administrador e não acessa a internet.
; Compilar, com o pacote pronto em publish\:  ISCC.exe installer\Multility.iss
#define Exe "..\publish\Multility.exe"
#define Versao GetVersionNumbersString(Exe)
; "1.1.0.0" → "1.1.0"
#define VersaoCurta Copy(Versao, 1, RPos(".", Versao) - 1)

[Setup]
; Nunca mude o AppId: é por ele que uma versão nova reconhece e substitui a instalada.
AppId={{6B0D7C1E-52D4-4F3B-9C53-8A1C0E7F42B6}
AppName=Multility
AppVersion={#VersaoCurta}
AppVerName=Multility {#VersaoCurta}
AppPublisher=hiqlixo
AppPublisherURL=https://github.com/hiqlixo/Multility
VersionInfoVersion={#Versao}
PrivilegesRequired=lowest
DefaultDirName={autopf}\Multility
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
OutputDir=..\saida
OutputBaseFilename=Multility-Setup
SetupIconFile=..\src\Multility.App\Assets\Multility.ico
UninstallDisplayIcon={app}\Multility.exe
UninstallDisplayName=Multility
WizardStyle=modern dynamic
Compression=lzma2/max
SolidCompression=yes
LZMAUseSeparateProcess=yes
LZMANumBlockThreads=4
; Atualizar com o app na bandeja: o instalador o fecha (depois de avisar na tela).
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "ptbr"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"

[Tasks]
Name: "explorer"; Description: "Adicionar ""Converter com o Multility"" ao menu do botão direito do Explorer"
Name: "desktop"; Description: "Criar atalho na Área de Trabalho"; Flags: unchecked
Name: "iniciar"; Description: "Abrir com o Windows, já na bandeja (a roda de formatos só funciona com o Multility aberto)"; Flags: unchecked

[Files]
Source: "..\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Multility"; Filename: "{app}\Multility.exe"
Name: "{autodesktop}\Multility"; Filename: "{app}\Multility.exe"; Tasks: desktop
Name: "{userstartup}\Multility"; Filename: "{app}\Multility.exe"; Parameters: "--tray"; Tasks: iniciar

[Run]
; O próprio app grava e apaga as chaves do menu, só em HKCU.
Filename: "{app}\Multility.exe"; Parameters: "--register-explorer-menu"; StatusMsg: "Adicionando ao menu do botão direito..."; Tasks: explorer
Filename: "{app}\Multility.exe"; Description: "Abrir o Multility"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{app}\Multility.exe"; Parameters: "--unregister-explorer-menu"; RunOnceId: "MenuDoExplorer"

[UninstallDelete]
; Só o que o app recria sozinho. Favoritos, recentes e rascunhos (%APPDATA%\Multility) ficam.
Type: filesandordirs; Name: "{localappdata}\Multility\WebView2"
Type: filesandordirs; Name: "{localappdata}\Multility\ImageMagick"

[Code]
// O desinstalador não fecha programas abertos sozinho, e o Multility costuma estar na bandeja.
function InitializeUninstall(): Boolean;
var
  Codigo: Integer;
begin
  Result := True;
  if not CheckForMutexes('Multility.SingleInstance.v1') then Exit;
  Result := SuppressibleMsgBox('O Multility está aberto (veja o ícone na bandeja, perto do relógio).' + #13#10#13#10 +
    'Fechar agora e desinstalar? O que estiver em andamento será interrompido.', mbConfirmation, MB_YESNO, IDYES) = IDYES;
  if not Result then Exit;
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /T /IM Multility.exe', '', SW_HIDE, ewWaitUntilTerminated, Codigo);
  Sleep(1000);
end;
