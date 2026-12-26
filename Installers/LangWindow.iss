; Общая база установленных программ. Inno Setup передаёт распакованный пакет Windows Installer.
#if (VER >> 8) != (EncodeVer(6, 7, 4) >> 8)
  #error Verify the Inno Setup license before changing the compiler version
#endif
[Setup]
AppId={{4FF5C501-B006-441D-A0DC-FE044B7C9918}
AppName=Язык окон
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
ShowLanguageDialog=no
[Languages]
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl"
[Tasks]
Name: "desktopicon"; Description: "Создать ярлык на рабочем столе"; Flags: unchecked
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
    SuppressibleMsgBox('Закройте «Язык окон» через меню трея и повторите установку.', mbError, MB_OK, IDOK);
    exit;
  end;
  if RegQueryStringValue(HKCU64,Key,'Version',Previous) then begin
    if StrToVersion(Previous,PriorNumber) and StrToVersion('{#ReleaseVersion}',NewNumber)
      and (ComparePackedVersion(PriorNumber,NewNumber) >= 0) then begin
      SuppressibleMsgBox('Уже установлена эта или более новая версия «Языка окон» ('+Previous+'). Вторая копия не нужна.',mbInformation,MB_OK,IDOK);
      exit;
    end;
    if SuppressibleMsgBox('Найдена версия '+Previous+'. Обновить её с сохранением настроек?', mbConfirmation, MB_YESNO, IDYES) <> IDYES then exit;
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
    Result := 'Для установки нужно принять условия сторонних компонентов.';
    exit;
  end;
  ExtractTemporaryFile(Installer);
  Args := '/i "' + ExpandConstant('{tmp}\') + Installer + '" /qn /norestart LW_EXPLICIT=1 LW_ACCEPTTERMS=1';
  if WizardIsTaskSelected('desktopicon') then Args := Args + ' LW_DESKTOP=1';
  if not Exec(ExpandConstant('{sys}\msiexec.exe'), Args, '', SW_HIDE, ewWaitUntilTerminated, Code) then
    Result := 'Не удалось запустить Windows Installer. ' + SysErrorMessage(Code)
  else if Code = 3010 then NeedsRestart := True
  else if Code <> 0 then
    Result := 'Windows Installer вернул ошибку ' + IntToStr(Code) + '. Закройте приложение и проверьте доступ к папке установки.';
end;
