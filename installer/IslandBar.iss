; Crée installer\Output\IslandBar-Lite-Setup.exe. Depuis la racine du dépôt :
;   dotnet publish -c Release -r win-x64 --self-contained true -o dist
;   ISCC.exe installer\IslandBar.iss
; La version autonome embarque .NET : rien d'autre à installer sur le PC cible.

#define Version GetVersionNumbersString("..\dist\IslandBar.dll")

[Setup]
AppId={{E1B1D9A2-6C1F-4E56-9C3B-7F5E1F3A2D10}
AppName=IslandBar Lite
AppVersion={#Version}
AppPublisher=LKDM7
DefaultDirName={autopf}\IslandBar
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputBaseFilename=IslandBar-Lite-Setup
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=no
LanguageDetectionMethod=uilanguage
UsePreviousLanguage=no
SetupIconFile=..\assets\logo\IslandBar.ico
UninstallDisplayIcon={app}\IslandBar.exe
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"

[CustomMessages]
en.AutoStart=Start IslandBar Lite with Windows
fr.AutoStart=Lancer IslandBar Lite au démarrage de Windows
en.LaunchNow=Launch IslandBar Lite
fr.LaunchNow=Lancer IslandBar Lite

[Tasks]
Name: "autostart"; Description: "{cm:AutoStart}"

[Files]
Source: "..\dist\*"; DestDir: "{app}"; Excludes: "*.pdb,*.log"; Flags: ignoreversion recursesubdirs createallsubdirs

; L'exe, le dossier et AppId gardent l'ancien nom : une installation 1.4 est mise à jour sur place, réglages compris.
[InstallDelete]
Type: files; Name: "{autoprograms}\IslandBar.lnk"

[Icons]
Name: "{autoprograms}\IslandBar Lite"; Filename: "{app}\IslandBar.exe"

; Démarrage par tâche planifiée : Windows lance les entrées Run une à une, jusqu'à 30 s chacune, et l'île partait parfois des minutes après.
; L'ancienne entrée Run des versions d'avant est retirée, sinon l'île partirait deux fois.
[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "IslandBar"; ValueType: none; Flags: deletevalue; Check: ConfigureStartup

[Run]
Filename: "powershell.exe"; Parameters: "-NoProfile -NonInteractive -WindowStyle Hidden -Command ""$t = New-ScheduledTaskTrigger -AtLogOn -User ([Security.Principal.WindowsIdentity]::GetCurrent().Name); $t.Delay = 'PT10S'; Register-ScheduledTask -TaskName 'IslandBar' -Force -Action (New-ScheduledTaskAction -Execute '{code:IslandExe}') -Trigger $t -Settings (New-ScheduledTaskSettingsSet -ExecutionTimeLimit 0 -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries) | Out-Null"""; Flags: runhidden waituntilterminated; Tasks: autostart; Check: ConfigureStartup
Filename: "powershell.exe"; Parameters: "-NoProfile -NonInteractive -WindowStyle Hidden -Command ""Unregister-ScheduledTask -TaskName 'IslandBar' -Confirm:$false -ErrorAction SilentlyContinue"""; Flags: runhidden waituntilterminated; Tasks: not autostart; Check: ConfigureStartup
Filename: "{app}\IslandBar.exe"; Description: "{cm:LaunchNow}"; Flags: nowait postinstall skipifsilent
; Une mise à jour lancée par l'île est silencieuse : c'est elle qui doit relancer l'île.
Filename: "{app}\IslandBar.exe"; Flags: nowait; Check: WizardSilent

[UninstallRun]
Filename: "{app}\IslandBar.exe"; Parameters: "--quit"; Flags: runhidden waituntilterminated; RunOnceId: "StopIslandBar"
Filename: "{app}\IslandBar.exe"; Parameters: "--restore-banners"; Flags: runhidden waituntilterminated; RunOnceId: "RestoreBanners"
Filename: "powershell.exe"; Parameters: "-NoProfile -NonInteractive -WindowStyle Hidden -Command ""Unregister-ScheduledTask -TaskName 'IslandBar' -Confirm:$false -ErrorAction SilentlyContinue"""; Flags: runhidden waituntilterminated; RunOnceId: "RemoveAutostart"

; Le jeton Discord ne doit pas survivre à la désinstallation. Pas le dossier entier : la version complète y garde aussi ses
; notes, son historique et ses réglages, et une désinstallation pour réinstaller ne doit rien faire perdre.
[UninstallDelete]
Type: files; Name: "{userappdata}\IslandBar\lite-update.pending"
Type: files; Name: "{userappdata}\IslandBar\lite-update.pending.tmp"
Type: files; Name: "{userappdata}\IslandBar\discord.token"
Type: files; Name: "{app}\*.log"

[Code]
var
  KeepStartup: Boolean;

procedure CurStepChanged(CurStep: TSetupStep);
var
  I: Integer;
  Arg: String;
begin
  if CurStep <> ssInstall then Exit;
  // Avant la copie : une mise à jour lancée par Lite conserve le choix réel de
  // l'utilisateur, même s'il a désactivé le démarrage dans Windows entre-temps.
  KeepStartup := WizardSilent and FileExists(ExpandConstant('{app}\IslandBar.exe'));
  if not KeepStartup then Exit;
  for I := 1 to ParamCount do
  begin
    Arg := Uppercase(ParamStr(I));
    if (Pos('/TASKS=', Arg) = 1) or (Pos('/MERGETASKS=', Arg) = 1) or
       (Pos('/LOADINF=', Arg) = 1) then
      KeepStartup := False;
  end;
  if KeepStartup then Log('IslandBar Lite: preserving Windows startup settings.');
end;

function ConfigureStartup: Boolean;
begin
  Result := not KeepStartup;
end;

// Chemin de l'exe entre apostrophes PowerShell : une apostrophe dans le chemin s'y écrit doublée.
function IslandExe(Param: String): String;
begin
  Result := ExpandConstant('{app}\IslandBar.exe');
  StringChangeEx(Result, '''', '''''', True);
end;
