; Instalador do TANK-G Manager (Inno Setup 6 ou 7).
; Gerado pelo Gerar-Release.ps1, que publica o app e chama:
;   ISCC.exe /DAppVersion=<versao> installer\TANK-G-Manager.iss
;
; Feito para ser o mais simples possível para o guitarrista: Bem-vindo → Avançar → Concluir.
; Na tela final há duas caixas, já marcadas: "Abrir o TANK-G Manager" e "Criar atalho na Área de Trabalho".
; Sem escolha de pasta, de grupo do Menu Iniciar ou de idioma (o idioma segue o Windows),
; sem pedir administrador (instala na pasta de programas do usuário, a mesma do Instalar-TANKG.ps1).
; Os dados do usuário ficam em %LocalAppData%\TANKGManager e nunca são tocados.

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#define AppName "TANK-G Manager"
#define AppExe "TANKGManager.App.exe"

[Setup]
; AppId fixo: é o que faz uma versão nova atualizar a anterior. NÃO mudar.
AppId={{88DA3642-CA97-4DDE-96EB-86A250A08506}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=TANK-G Manager
DefaultDirName={localappdata}\Programs\{#AppName}
DefaultGroupName={#AppName}
PrivilegesRequired=lowest
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableFinishedPage=no
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage
UsePreviousAppDir=yes
CloseApplications=yes
RestartApplications=no
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
WizardStyle=modern
SetupIconFile=..\TANKGManager.App\Resources\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
OutputDir=..\release
OutputBaseFilename=TANK-G-Manager-Setup-v{#AppVersion}
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "pt"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl"

[Files]
; Pasta publicada pelo Gerar-Release.ps1 (exe único, já com o .NET dentro).
Source: "..\release\TANK-G Manager\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
; Menu Iniciar: sempre. Área de Trabalho: pela caixa da tela final (seção [Code]), sem página extra.
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"

[UninstallDelete]
; O atalho da Área de Trabalho é criado pelo [Code], então a desinstalação o remove aqui.
Type: files; Name: "{autodesktop}\{#AppName}.lnk"

[Run]
; Última tela: "Abrir o TANK-G Manager agora" já marcado.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Code]
// Caixa "Criar um ícone na Área de Trabalho" na tela final, logo abaixo de "Executar".
// O texto vem das mensagens prontas do Inno Setup, então aparece no idioma do Windows.
var
  DesktopCheck: TNewCheckBox;

function DesktopShortcutPath: String;
begin
  Result := ExpandConstant('{autodesktop}\{#AppName}.lnk');
end;

procedure InitializeWizard;
begin
  DesktopCheck := TNewCheckBox.Create(WizardForm);
  DesktopCheck.Parent := WizardForm.FinishedPage;
  DesktopCheck.Caption := CustomMessage('CreateDesktopIcon');
  DesktopCheck.Checked := True;
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
  begin
    // Posiciona embaixo da lista "Executar ..." (que só tem tamanho definido nesta hora).
    DesktopCheck.Left := WizardForm.RunList.Left;
    DesktopCheck.Width := WizardForm.RunList.Width;
    DesktopCheck.Height := ScaleY(20);
    if WizardForm.RunList.Visible then
      DesktopCheck.Top := WizardForm.RunList.Top + WizardForm.RunList.Height + ScaleY(8)
    else
      DesktopCheck.Top := WizardForm.FinishedLabel.Top + WizardForm.FinishedLabel.Height + ScaleY(16);
  end;
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpFinished then
  begin
    if DesktopCheck.Checked then
      CreateShellLink(DesktopShortcutPath, '', ExpandConstant('{app}\{#AppExe}'), '',
        ExpandConstant('{app}'), ExpandConstant('{app}\{#AppExe}'), 0, SW_SHOWNORMAL)
    else
      // Atualização com a caixa desmarcada: tira o atalho de uma instalação anterior.
      DeleteFile(DesktopShortcutPath);
  end;
end;
