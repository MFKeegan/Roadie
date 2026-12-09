; Roadie installer (Inno Setup 6). Build with scripts/build-installer.ps1,
; which stages the files and passes these defines:
;   AppVersion      e.g. 0.1.0
;   NumericVersion  e.g. 0.1.0.0
;   StageDir        folder with ue4ss\ (UE4SS only) and roadie\ (the mod)
;   OutputDir       where Roadie-Setup-<version>.exe goes
;   TestBuild       (optional) separate AppId, no Add/Remove Programs entry
;
; What it does:
; - Finds Stage Tour (Steam, then Epic) and installs into the folder that has
;   the game's -Win64-Shipping.exe.
; - Installs UE4SS only if it isn't already there; never overwrites an
;   existing UE4SS or someone else's dwmapi.dll.
; - Keeps players' songs and config.lua edits on upgrade; uninstalling never
;   deletes songs.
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
UninstallFilesDir={app}\ue4ss\Mods\Roadie\uninstall
UninstallDisplayName=Roadie (Stage Tour mod)
OutputDir={#OutputDir}
OutputBaseFilename=Roadie-Setup-{#AppVersion}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Messages]
SelectDirDesc=Where is Stage Tour installed?

[Dirs]
; Players' songs live here; never remove it on uninstall.
Name: "{app}\ue4ss\Mods\Roadie\Songs"; Flags: uninsneveruninstall

[Files]
; UE4SS, only when the game doesn't have it yet.
Source: "{#StageDir}\ue4ss\*"; DestDir: "{app}"; Check: Ue4ssNeeded; Flags: ignoreversion recursesubdirs createallsubdirs
; Roadie. config.lua is only written on first install so edits survive upgrades.
Source: "{#StageDir}\roadie\*"; DestDir: "{app}\ue4ss\Mods\Roadie"; Excludes: "\Scripts\roadie\config.lua"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "{#StageDir}\roadie\Scripts\roadie\config.lua"; DestDir: "{app}\ue4ss\Mods\Roadie\Scripts\roadie"; Flags: onlyifdoesntexist

[Code]
const
  SteamAppId = '4452700';
  ShippingPattern = '*-Win64-Shipping.exe';

var
  DetectedDir: String;
  Ue4ssNeededFlag: Boolean;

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

function IsGameWin64(Dir: String): Boolean;
var
  FR: TFindRec;
begin
  Result := FindFirst(AddBackslash(Dir) + ShippingPattern, FR);
  if Result then FindClose(FR);
end;

{ <game root>\<Project>\Binaries\Win64, found by looking for the Shipping exe. }
function FindWin64(Root: String): String;
var
  FR: TFindRec;
  Candidate: String;
begin
  Result := '';
  if not DirExists(Root) then Exit;
  if FindFirst(AddBackslash(Root) + '*', FR) then
  try
    repeat
      if ((FR.Attributes and FILE_ATTRIBUTE_DIRECTORY) <> 0) and (FR.Name <> '.') and (FR.Name <> '..') then
      begin
        Candidate := AddBackslash(Root) + FR.Name + '\Binaries\Win64';
        if IsGameWin64(Candidate) then
        begin
          Result := Candidate;
          Exit;
        end;
      end;
    until not FindNext(FR);
  finally
    FindClose(FR);
  end;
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
        Result := FindWin64(AddBackslash(Lib) + 'steamapps\common\' + LastQuoted(Acf[J]));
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
          Result := FindWin64(Loc);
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

{ ---------- UE4SS ---------- }

function HasUe4ss(Dir: String): Boolean;
begin
  Result := FileExists(AddBackslash(Dir) + 'dwmapi.dll') and FileExists(AddBackslash(Dir) + 'ue4ss\UE4SS.dll');
end;

{ dwmapi.dll present without UE4SS: some other tool owns it. }
function HasForeignDwmapi(Dir: String): Boolean;
begin
  Result := FileExists(AddBackslash(Dir) + 'dwmapi.dll') and not FileExists(AddBackslash(Dir) + 'ue4ss\UE4SS.dll');
end;

function Ue4ssNeeded: Boolean;
begin
  Result := Ue4ssNeededFlag;
end;

{ ---------- wizard ---------- }

procedure InitializeWizard;
begin
  if DetectedDir <> '' then
    WizardForm.SelectDirLabel.Caption :=
      'Found Stage Tour. Roadie will be installed into the game folder below.'
  else
    WizardForm.SelectDirLabel.Caption :=
      'Couldn''t find Stage Tour automatically. Choose the game''s Binaries\Win64 folder: ' +
      'the one that contains the game''s -Win64-Shipping.exe. ' +
      'In Steam: right-click Stage Tour > Manage > Browse local files.';
end;

function NextButtonClick(CurPageID: Integer): Boolean;
begin
  Result := True;
  if CurPageID = wpSelectDir then
  begin
    if not IsGameWin64(WizardDirValue) then
    begin
      SuppressibleMsgBox('This folder doesn''t contain Stage Tour''s -Win64-Shipping.exe.' + #13#10#13#10 +
        'Choose the game''s <Project>\Binaries\Win64 folder.', mbError, MB_OK, IDOK);
      Result := False;
    end
    else if HasForeignDwmapi(WizardDirValue) then
    begin
      SuppressibleMsgBox('This folder already has a dwmapi.dll that isn''t from UE4SS, probably from another tool.' + #13#10#13#10 +
        'Remove it first, or install UE4SS yourself and use the mod-only download.', mbError, MB_OK, IDOK);
      Result := False;
    end;
  end;
end;

function UpdateReadyMemo(Space, NewLine, MemoUserInfoInfo, MemoDirInfo, MemoTypeInfo,
  MemoComponentsInfo, MemoGroupInfo, MemoTasksInfo: String): String;
begin
  Result := MemoDirInfo + NewLine + NewLine;
  if HasUe4ss(WizardDirValue) then
    Result := Result + 'UE4SS is already installed and will be left as it is.'
  else
    Result := Result + 'UE4SS (the mod loader Roadie runs on) will be installed too.';
end;

{ Runs in silent mode too, so the safety checks live here. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  App: String;
begin
  Result := '';
  App := ExpandConstant('{app}');
  if not IsGameWin64(App) then
  begin
    Result := 'This folder doesn''t look like Stage Tour''s Binaries\Win64 folder ' +
      '(no -Win64-Shipping.exe found): ' + App;
    Exit;
  end;
  if HasForeignDwmapi(App) then
  begin
    Result := 'There''s already a dwmapi.dll in the game folder that isn''t from UE4SS. ' +
      'Remove it, or install UE4SS yourself and use the mod-only download.';
    Exit;
  end;
  Ue4ssNeededFlag := not HasUe4ss(App);
  Log('Install UE4SS: ' + IntToStr(Ord(Ue4ssNeededFlag)));
end;
