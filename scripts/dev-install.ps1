<#
  Sets up Stage Tour for working on Roadie: installs MelonLoader, points the
  build at the game, and builds Roadie into the game's Mods folder.

    powershell -ExecutionPolicy Bypass -File scripts/dev-install.ps1
    powershell -ExecutionPolicy Bypass -File scripts/dev-install.ps1 -GameDir "D:\Games\Stage Tour"
    powershell -ExecutionPolicy Bypass -File scripts/dev-install.ps1 -Remove

  What it does:
  - Finds the game through Steam (every library) or Epic, like the installer.
    -GameDir skips that: give the folder that has StageTour.exe.
  - Installs the pinned MelonLoader (scripts/melonloader.ps1, checksum-verified)
    unless it's already there. Refuses if another tool's version.dll is there.
  - Writes local.props (git-ignored) with the game folder. From then on every
    build of src/Roadie copies Roadie.dll into the game's Mods folder; restart
    the game to load it.
  - Creates UserData\Roadie\Songs in the game folder and builds Roadie once.

  -Remove deletes Mods\Roadie.dll and local.props. It leaves MelonLoader and
  UserData\Roadie (your songs and settings) alone; delete version.dll and the
  MelonLoader folder to remove MelonLoader.

  Tests pass -SteamPath, -EpicManifests, -MelonLoaderZip, -MelonLoaderSha256,
  -LocalProps and -NoBuild.
#>
param(
    [string]$GameDir,
    [switch]$Remove,
    [string]$SteamPath,
    [string]$EpicManifests,
    [string]$MelonLoaderZip,
    [string]$MelonLoaderSha256,
    [string]$LocalProps,
    [switch]$NoBuild
)

$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSVersion.Major -lt 6) {
    $env:PSModulePath = @(
        (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\Modules'),
        [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    ) -join ';'
}

. (Join-Path $PSScriptRoot 'melonloader.ps1')
Add-Type -AssemblyName System.IO.Compression.FileSystem

$root = Split-Path $PSScriptRoot -Parent
$SteamAppId = '4452700'
$GameExe = 'StageTour.exe'
if (-not $LocalProps) { $LocalProps = Join-Path $root 'local.props' }

# ---------- finding the game ----------

function Test-GameDir([string]$Dir) {
    return [bool]($Dir -and (Test-Path -LiteralPath (Join-Path $Dir $GameExe) -PathType Leaf))
}

function Find-ViaSteam {
    $steam = $SteamPath
    if (-not $steam) { $steam = (Get-ItemProperty -Path 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath }
    if (-not $steam -or -not (Test-Path -LiteralPath $steam)) { return $null }
    $libraries = @($steam)
    $vdf = Join-Path $steam 'steamapps\libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf) {
        foreach ($m in Select-String -LiteralPath $vdf -Pattern '"path"\s+"(.+)"') {
            $libraries += ($m.Matches[0].Groups[1].Value -replace '\\\\', '\')
        }
    }
    foreach ($lib in $libraries) {
        $acf = Join-Path $lib "steamapps\appmanifest_$SteamAppId.acf"
        if (-not (Test-Path -LiteralPath $acf)) { continue }
        $m = Select-String -LiteralPath $acf -Pattern '"installdir"\s+"(.+)"' | Select-Object -First 1
        if ($m) {
            $dir = Join-Path $lib ('steamapps\common\' + $m.Matches[0].Groups[1].Value)
            if (Test-GameDir $dir) { return $dir }
        }
    }
    return $null
}

function Find-ViaEpic {
    $dir = $EpicManifests
    if (-not $dir) { $dir = Join-Path $env:ProgramData 'Epic\EpicGamesLauncher\Data\Manifests' }
    if (-not (Test-Path -LiteralPath $dir)) { return $null }
    foreach ($item in Get-ChildItem -LiteralPath $dir -Filter '*.item' -File) {
        try { $manifest = Get-Content -LiteralPath $item.FullName -Raw | ConvertFrom-Json } catch { continue }
        if ($manifest.DisplayName -match 'stage tour' -and (Test-GameDir $manifest.InstallLocation)) {
            return $manifest.InstallLocation
        }
    }
    return $null
}

function Find-Game {
    if ($GameDir) {
        if (-not (Test-GameDir $GameDir)) { throw "No $GameExe in $GameDir. Give the Stage Tour game folder." }
        $found = $GameDir
    } else {
        $found = Find-ViaSteam
        if (-not $found) { $found = Find-ViaEpic }
        if (-not $found) { throw "Stage Tour wasn't found in Steam or Epic. Install it, or pass -GameDir." }
    }
    return (Get-Item -LiteralPath $found).FullName.TrimEnd('\')
}

# ---------- install / remove ----------

$game = Find-Game
$modDll = Join-Path $game 'Mods\Roadie.dll'
Write-Host "Game folder: $game"

if ($Remove) {
    if (Test-Path -LiteralPath $modDll) {
        Remove-Item -LiteralPath $modDll
        Write-Host "Removed Mods\Roadie.dll."
    } else {
        Write-Host "No Mods\Roadie.dll to remove."
    }
    if (Test-Path -LiteralPath $LocalProps) {
        Remove-Item -LiteralPath $LocalProps
        Write-Host "Removed local.props; builds no longer copy into the game."
    }
    Write-Host "MelonLoader and UserData\Roadie are still there. To remove MelonLoader, delete version.dll and the MelonLoader folder in $game."
    return
}

# Check everything before changing anything.
$state = Get-MelonLoaderState $game
if ($state -eq 'foreign') {
    throw "$(Join-Path $game $MelonLoaderProxy) belongs to another tool (no $MelonLoaderCore next to it). Not replacing it."
}

if ($state -eq 'installed') {
    Write-Host "MelonLoader is already installed; leaving it as it is."
} else {
    $zip = Get-MelonLoaderZip -CacheDir (Join-Path $root 'dist\cache') -Zip $MelonLoaderZip -Sha256 $MelonLoaderSha256
    $temp = Join-Path ([IO.Path]::GetTempPath()) ("roadie-melonloader-" + [Guid]::NewGuid())
    try {
        [IO.Compression.ZipFile]::ExtractToDirectory($zip, $temp)
        foreach ($f in Get-ChildItem -LiteralPath $temp -Recurse -File) {
            $dest = Join-Path $game $f.FullName.Substring($temp.Length + 1)
            if (Test-Path -LiteralPath $dest) { continue } # never overwrite existing files
            [void][IO.Directory]::CreateDirectory((Split-Path $dest -Parent))
            Copy-Item -LiteralPath $f.FullName -Destination $dest
        }
    } finally {
        Remove-Item -LiteralPath $temp -Recurse -Force -ErrorAction SilentlyContinue
    }
    Write-Host "Installed MelonLoader $MelonLoaderVersion."
}

[void][IO.Directory]::CreateDirectory((Join-Path $game 'Mods'))
[void][IO.Directory]::CreateDirectory((Join-Path $game 'UserData\Roadie\Songs'))

$escaped = [Security.SecurityElement]::Escape($game)
$props = @"
<Project>
  <!-- Written by scripts/dev-install.ps1. Builds copy Roadie.dll into this game's Mods folder. -->
  <PropertyGroup>
    <RoadieGameDir>$escaped</RoadieGameDir>
  </PropertyGroup>
</Project>
"@
[IO.File]::WriteAllText($LocalProps, $props, [Text.UTF8Encoding]::new($false))
Write-Host "Wrote $LocalProps."

if (-not $NoBuild) {
    & dotnet build (Join-Path $root 'src\Roadie\Roadie.csproj') --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }
    if (-not (Test-Path -LiteralPath $modDll)) { throw "The build didn't copy Roadie.dll to $modDll. Is the game running?" }
}

Write-Host ""
Write-Host "Ready. Start the game, then check:"
Write-Host "  $(Join-Path $game 'MelonLoader\Latest.log') for '[Roadie] Roadie ... loading'"
Write-Host "  Songs go in $(Join-Path $game 'UserData\Roadie\Songs')"
Write-Host "Rebuild after changes (dotnet build src\Roadie) and restart the game."
Write-Host "Undo with: powershell -ExecutionPolicy Bypass -File scripts/dev-install.ps1 -Remove"
