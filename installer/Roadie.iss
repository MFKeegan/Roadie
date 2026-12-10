; Roadie installer (Inno Setup 6). Build with scripts/build-installer.ps1,
; which stages the files and passes these defines:
;   AppVersion      e.g. 0.1.0
;   NumericVersion  e.g. 0.1.0.0
;   StageDir        folder with melonloader\ (MelonLoader only) and roadie\
;                   (Mods\Roadie.dll and UserData\Roadie\...), both laid out
;                   as in the game folder
;   OutputDir       where Roadie-Setup-<version>.exe goes
;   TestBuild       (optional) separate AppId, no Add/Remove Programs entry
;
; What it does:
; - Finds Stage Tour (Steam, then Epic) and installs into the folder that has
;   StageTour.exe.
; - Installs MelonLoader only if it isn't already there; never overwrites an
;   existing MelonLoader or another tool's version.dll.
; - Uninstalling removes Roadie.dll (and MelonLoader, if this installer put it
;   there) but never players' songs or settings.ini.
;
; Command-line extras (mainly for tests):
;   /STEAMPATH=<dir>      use this Steam folder instead of the registry
;   /EPICMANIFESTS=<dir>  use this Epic manifests folder

#ifndef AppVersion
  #define AppVersion "0.0.0-dev"
#endif
#ifndef NumericVersion
  #define NumericVersion "0.0.0.0"
#endif
#ifndef StageDir
  #error StageDir must be defined (use scripts/build-installer.ps1)
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

[Setup]
#ifdef TestBuild
AppId={{6F1C2D7E-3B1A-4C55-9E0B-7A1D2C3B4E5F}-test
CreateUninstallRegKey=no
#else
AppId={{6F1C2D7E-3B1A-4C55-9E0B-7A1D2C3B4E5F}
#endif
AppName=Roadie
AppVersion={#AppVersion}
AppVerName=Roadie {#AppVersion}
AppPublisher=Roadie contributors
AppPublisherURL=https://github.com/MFKeegan/Roadie
AppSupportURL=https://github.com/MFKeegan/Roadie/issues
VersionInfoVersion={#NumericVersion}
DefaultDirName={code:GetDefaultDir}
AppendDefaultDirName=no
DirExistsWarning=no
UsePreviousAppDir=yes
DisableProgramGroupPage=yes
; Game folders on other drives and Steam's own folder are normally writable
; without admin rights.
PrivilegesRequired=lowest
UninstallFilesDir={app}\UserData\Roadie\uninstall
UninstallDisplayName=Roadie (Stage Tour mod)
OutputDir={#OutputDir}
OutputBaseFilename=Roadie-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Messages]
SelectDirDesc=Where is Stage Tour installed?

[Dirs]
; Players' songs live here; never remove them on uninstall.
Name: "{app}\UserData\Roadie\Songs"; Flags: uninsneveruninstall

[Files]
; MelonLoader, only when the game doesn't have it yet.
Source: "{#StageDir}\melonloader\*"; DestDir: "{app}"; Check: MelonLoaderNeeded; Flags: ignoreversion recursesubdirs createallsubdirs
; Roadie. settings.ini isn't shipped: the mod writes it on first run, so
; upgrades never touch it.
Source: "{#StageDir}\roadie\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Code]
const
  SteamAppId = '4452700';
  GameExe = 'StageTour.exe';
  MelonLoaderProxy = 'version.dll';
  MelonLoaderCore = 'MelonLoader\net6\MelonLoader.dll';

var
  DetectedDir: String;
  MelonLoaderNeededFlag: Boolean;

{ ---------- small string helpers ---------- }

{ Unescapes \\ and \/ as used in Steam .vdf and Epic .item (JSON) files. }
function Unescape(S: String): String;
begin
  StringChangeEx(S, '\\', '\', True);
  StringChangeEx(S, '\/', '/', True);
  Result := S;
end;

{ The last double-quoted value on a line: "key"  "value"  or  "key": "value", }
function LastQuoted(Line: String): String;
var
  I, EndQ: Integer;
begin
  Result := '';
  EndQ := 0;
  for I := Length(Line) downto 1 do
    if Line[I] = '"' then
    begin
      if EndQ = 0 then
        EndQ := I
      else
      begin
        Result := Copy(Line, I + 1, EndQ - I - 1);
        Exit;
      end;
    end;
end;

function HasKey(Line, Key: String): Boolean;
begin
  Result := Pos('"' + Lowercase(Key) + '"', Lowercase(Line)) > 0;
end;

{ ---------- finding the game ---------- }

function IsGameDir(Dir: String): Boolean;
begin
  Result := (Dir <> '') and FileExists(AddBackslash(Dir) + GameExe);
end;

function CheckedGameDir(Dir: String): String;
begin
  if IsGameDir(Dir) then
    Result := RemoveBackslashUnlessRoot(Dir)
  else
    Result := '';
end;

function SteamRoot: String;
begin
  Result := ExpandConstant('{param:STEAMPATH|}');
  if Result = '' then
    if not RegQueryStringValue(HKCU, 'Software\Valve\Steam', 'SteamPath', Result) then
      Result := '';
  StringChangeEx(Result, '/', '\', True);
end;

function FindInSteamLibrary(Lib: String): String;
var
  Acf: TArrayOfString;
  J: Integer;
begin
  Result := '';
  if LoadStringsFromFile(AddBackslash(Lib) + 'steamapps\appmanifest_' + SteamAppId + '.acf', Acf) then
    for J := 0 to GetArrayLength(Acf) - 1 do
      if HasKey(Acf[J], 'installdir') then
      begin
        Result := CheckedGameDir(AddBackslash(Lib) + 'steamapps\common\' + LastQuoted(Acf[J]));
        Exit;
      end;
end;

function FindViaSteam: String;
var
  Root: String;
  Lines: TArrayOfString;
  I: Integer;
begin
  Result := '';
  Root := SteamRoot;
  if (Root = '') or not DirExists(Root) then Exit;
  Result := FindInSteamLibrary(Root);
  if Result <> '' then Exit;
  if LoadStringsFromFile(AddBackslash(Root) + 'steamapps\libraryfolders.vdf', Lines) then
    for I := 0 to GetArrayLength(Lines) - 1 do
      if HasKey(Lines[I], 'path') then
      begin
        Result := FindInSteamLibrary(Unescape(LastQuoted(Lines[I])));
        if Result <> '' then Exit;
      end;
end;

function FindViaEpic: String;
var
  Dir, Name, Loc: String;
  FR: TFindRec;
  Lines: TArrayOfString;
  I: Integer;
begin
  Result := '';
  Dir := ExpandConstant('{param:EPICMANIFESTS|}');
  if Dir = '' then
    Dir := ExpandConstant('{commonappdata}') + '\Epic\EpicGamesLauncher\Data\Manifests';
  if FindFirst(AddBackslash(Dir) + '*.item', FR) then
  try
    repeat
      if LoadStringsFromFile(AddBackslash(Dir) + FR.Name, Lines) then
      begin
        Name := '';
        Loc := '';
        for I := 0 to GetArrayLength(Lines) - 1 do
        begin
          if HasKey(Lines[I], 'DisplayName') then Name := LastQuoted(Lines[I]);
          if HasKey(Lines[I], 'InstallLocation') then Loc := Unescape(LastQuoted(Lines[I]));
        end;
        if (Pos('stage tour', Lowercase(Name)) > 0) and (Loc <> '') then
        begin
          StringChangeEx(Loc, '/', '\', True);
          Result := CheckedGameDir(Loc);
          if Result <> '' then Exit;
        end;
      end;
    until not FindNext(FR);
  finally
    FindClose(FR);
  end;
end;

function InitializeSetup: Boolean;
begin
  DetectedDir := FindViaSteam;
  if DetectedDir = '' then DetectedDir := FindViaEpic;
  Log('Detected game folder: ' + DetectedDir);
  Result := True;
end;

function GetDefaultDir(Param: String): String;
begin
  if DetectedDir <> '' then
    Result := DetectedDir
  else
    Result := ExpandConstant('{commonpf32}') + '\Steam\steamapps\common';
end;

{ ---------- MelonLoader ---------- }

function HasMelonLoader(Dir: String): Boolean;
begin
  Result := FileExists(AddBackslash(Dir) + MelonLoaderProxy) and FileExists(AddBackslash(Dir) + MelonLoaderCore);
end;

{ version.dll present without MelonLoader: some other tool owns it. }
function HasForeignProxy(Dir: String): Boolean;
begin
  Result := FileExists(AddBackslash(Dir) + MelonLoaderProxy) and not FileExists(AddBackslash(Dir) + MelonLoaderCore);
end;

function MelonLoaderNeeded: Boolean;
begin
  Result := MelonLoaderNeededFlag;
end;

{ ---------- wizard ---------- }

procedure InitializeWizard;
begin
  if DetectedDir <> '' then
    WizardForm.SelectDirLabel.Caption :=
      'Found Stage Tour. Roadie will be installed into the game folder below.'
  else
    WizardForm.SelectDirLabel.Caption :=
      'Couldn''t find Stage Tour automatically. Choose the game folder: ' +
      'the one that contains StageTour.exe. ' +
      'In Steam: right-click Stage Tour > Manage > Browse local files.';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    if not IsGameDir(WizardDirValue) then
    begin
      SuppressibleMsgBox('This folder doesn''t contain StageTour.exe.' + #13#10#13#10 +
        'Choose the Stage Tour game folder.', mbError, MB_OK, IDOK);
      Result := False;
    end
    else if HasForeignProxy(WizardDirValue) then
    begin
      SuppressibleMsgBox('This folder already has a version.dll that isn''t from MelonLoader, probably from another tool.' + #13#10#13#10 +
        'Remove it first, or install MelonLoader yourself and use the mod-only download.', mbError, MB_OK, IDOK);
      Result := False;
    end;
  end;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo + NewLine + NewLine;
  if HasMelonLoader(WizardDirValue) then
    Result := Result + 'MelonLoader is already installed and will be left as it is.'
  else
    Result := Result + 'MelonLoader (the mod loader Roadie runs on) will be installed too.' + NewLine +
      'The first game start after that takes longer while MelonLoader sets itself up, ' +
      'and it may ask to install the .NET 6 runtime.';
end;

{ Runs in silent mode too, so the safety checks live here. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  App: String;
begin
  Result := '';
  App := ExpandConstant('{app}');
  if not IsGameDir(App) then
  begin
    Result := 'This folder doesn''t look like the Stage Tour game folder (no StageTour.exe found): ' + App;
    Exit;
  end;
  if HasForeignProxy(App) then
  begin
    Result := 'There''s already a version.dll in the game folder that isn''t from MelonLoader. ' +
      'Remove it, or install MelonLoader yourself and use the mod-only download.';
    Exit;
  end;
  MelonLoaderNeededFlag := not HasMelonLoader(App);
  Log('Install MelonLoader: ' + IntToStr(Ord(MelonLoaderNeededFlag)));
end;
