<#
  Builds dist/Roadie-Setup-<version>.exe with Inno Setup 6.
  Needs Inno Setup (winget install JRSoftware.InnoSetup).

    powershell -ExecutionPolicy Bypass -File scripts/build-installer.ps1 -Version 0.1.0

  It runs package.ps1 first (so UE4SS is the same checksum-verified download
  as the zips), then stages UE4SS and Roadie separately for the installer.
  -Ue4ssZip/-Ue4ssSha256 pass through to package.ps1; -TestBuild makes an
  installer with its own AppId and no Add/Remove Programs entry, for tests.
#>
param(
    [string]$Version = "0.0.0-dev",
    [string]$OutDir,
    [string]$Ue4ssZip,
    [string]$Ue4ssSha256,
    [switch]$TestBuild
)

$ErrorActionPreference = 'Stop'
if ($PSVersionTable.PSVersion.Major -lt 6) {
    $env:PSModulePath = @(
        (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\Modules'),
        [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    ) -join ';'
}
$root = Split-Path $PSScriptRoot -Parent
$dist = if ($OutDir) { $OutDir } else { Join-Path $root 'dist' }
[void][IO.Directory]::CreateDirectory($dist)
$dist = (Get-Item -LiteralPath $dist).FullName

function Find-Iscc {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    foreach ($p in @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 6\ISCC.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6\ISCC.exe'),
        (Join-Path $env:ProgramFiles 'Inno Setup 6\ISCC.exe'))) {
        if ($p -and (Test-Path -LiteralPath $p)) { return $p }
    }
    throw "Inno Setup 6 not found. Install it with: winget install JRSoftware.InnoSetup"
}

$iscc = Find-Iscc

# 1. Build the zips (verifies UE4SS).
$pkgArgs = @{ Version = $Version; OutDir = $dist }
if ($Ue4ssZip) { $pkgArgs.Ue4ssZip = $Ue4ssZip }
if ($Ue4ssSha256) { $pkgArgs.Ue4ssSha256 = $Ue4ssSha256 }
& (Join-Path $PSScriptRoot 'package.ps1') @pkgArgs

# 2. Stage: ue4ss\ = UE4SS only, roadie\ = the mod.
Add-Type -AssemblyName System.IO.Compression.FileSystem
$stage = Join-Path $dist 'installer-stage'
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
try {
    $ue4ssStage = Join-Path $stage 'ue4ss'
    [IO.Compression.ZipFile]::ExtractToDirectory((Join-Path $dist "Roadie-$Version.zip"), $ue4ssStage)
    $roadieStage = Join-Path $stage 'roadie'
    Move-Item (Join-Path $ue4ssStage 'ue4ss\Mods\Roadie') $roadieStage

    # 3. Compile. Windows version numbers must be numeric: 0.1.0-beta -> 0.1.0.0
    $numeric = if ($Version -match '^(\d+)(\.\d+)?(\.\d+)?(\.\d+)?') { $Matches[0] } else { '0.0.0' }
    $parts = @($numeric.Split('.'))
    while ($parts.Count -lt 4) { $parts += '0' }
    $numeric = $parts -join '.'

    $defines = @("/DAppVersion=$Version", "/DNumericVersion=$numeric", "/DStageDir=$stage", "/DOutputDir=$dist")
    if ($TestBuild) { $defines += '/DTestBuild' }
    & $iscc /Q @defines (Join-Path $root 'installer\Roadie.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }
    Write-Host "Built $(Join-Path $dist "Roadie-Setup-$Version.exe")"
} finally {
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
}
