; Общая база установленных программ. Inno Setup передаёт распакованный пакет Windows Installer.
#if (VER >> 8) != (EncodeVer(6, 7, 4) >> 8)
  #error Verify the Inno Setup license before changing the compiler version
#endif
[Setup]
AppId={{4FF5C501-B006-441D-A0DC-FE044B7C9918}
AppName=LangWindow
AppVersion={#ReleaseVersion}
AppPublisher=LangWindow
AppCopyright=Copyright © 2026 LangWindow contributors
LicenseFile={#TermsRtf}
DefaultDirName={localappdata}\Programs\LangWindow
CreateAppDir=no
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableWelcomePage=no
UsePreviousTasks=no
UsePreviousAppDir=no
Uninstallable=no
CreateUninstallRegKey=no
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#DistPath}
OutputBaseFilename=LangWindow-Setup-x64
SetupIconFile=..\Assets\LangWindow.ico
Compression=none
WizardStyle=modern
CloseApplications=no
RestartApplications=no
AllowCancelDuringInstall=no
ShowLanguageDialog=auto
[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
[CustomMessages]
en.CloseApp=Exit LangWindow from the system tray and try again.
ru.CloseApp=Завершите LangWindow через меню трея и повторите установку.
en.Installed=The same or a newer version is already installed (%1).
ru.Installed=Уже установлена эта или более новая версия (%1).
en.UpgradeApp=Version %1 is installed. Upgrade and keep your settings?
ru.UpgradeApp=Найдена версия %1. Обновить её с сохранением настроек?
en.TermsNeeded=You must accept the third-party terms to install.
ru.TermsNeeded=Для установки нужно принять условия сторонних компонентов.
en.CannotRun=Could not start Windows Installer.
ru.CannotRun=Не удалось запустить Windows Installer.
en.SetupFailed=Windows Installer returned error %1. Close LangWindow and check access to the installation folder.
ru.SetupFailed=Windows Installer вернул ошибку %1. Закройте приложение и проверьте доступ к папке установки.
[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
[Files]
Source: "{#MsiPath}"; Flags: dontcopy
[Code]
const
  Key = 'Software\LangWindow\Installation';
  Installer = 'LangWindow-Setup-x64.msi';
var
  Previous: String;

function ExplicitSilentConsent(): Boolean;
begin
  Result := ExpandConstant('{param:ACCEPTTERMS|0}') = '1';
end;

function InitializeSetup(): Boolean;
var
  PriorNumber, NewNumber: Int64;
begin
  Result := False;
  if WizardSilent and not ExplicitSilentConsent() then begin
    Log('LW_TERMS_REQUIRED: /ACCEPTTERMS=1');
    exit;
  end;
  if CheckForMutexes('Local\LangWindow_KeyboardLayout_2') then begin
    SuppressibleMsgBox(CustomMessage('CloseApp'), mbError, MB_OK, IDOK);
    exit;
  end;
  if RegQueryStringValue(HKCU64,Key,'Version',Previous) then begin
    if StrToVersion(Previous,PriorNumber) and StrToVersion('{#ReleaseVersion}',NewNumber)
      and (ComparePackedVersion(PriorNumber,NewNumber) >= 0) then begin
      SuppressibleMsgBox(FmtMessage(CustomMessage('Installed'), [Previous]),mbInformation,MB_OK,IDOK);
      exit;
    end;
    if SuppressibleMsgBox(FmtMessage(CustomMessage('UpgradeApp'), [Previous]), mbConfirmation, MB_YESNO, IDYES) <> IDYES then exit;
  end;
  Result := True;
end;

procedure InitializeWizard();
begin
  WizardForm.LicenseNotAcceptedRadio.Checked := True;
  if RegValueExists(HKCU64,Key,'Desktop') then WizardSelectTasks('desktopicon');
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Args: String;
  Code: Integer;
begin
  Result := '';
  if (WizardSilent and not ExplicitSilentConsent()) or
     (not WizardSilent and not WizardForm.LicenseAcceptedRadio.Checked) then begin
    Result := CustomMessage('TermsNeeded');
    exit;
  end;
  ExtractTemporaryFile(Installer);
  Args := '/i "' + ExpandConstant('{tmp}\') + Installer + '" /qn /norestart LW_EXPLICIT=1 LW_ACCEPTTERMS=1';
  if WizardIsTaskSelected('desktopicon') then Args := Args + ' LW_DESKTOP=1';
  if not Exec(ExpandConstant('{sys}\msiexec.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := CustomMessage('CannotRun') + ' ' + SysErrorMessage(Code)
  else if Code = 3010 then NeedsRestart := True
  else if Code <> 0 then
    Result := FmtMessage(CustomMessage('SetupFailed'), [IntToStr(Code)]);
end;
