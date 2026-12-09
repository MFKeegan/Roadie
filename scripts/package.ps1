<#
  Builds the release zips in dist/ (or -OutDir):

    Roadie-<version>.zip            UE4SS + Roadie. What most players download.
    Roadie-<version>-mod-only.zip   Roadie only, for players who already have UE4SS.

  Both extract into the game's <Project>\Binaries\Win64\ folder.

    powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Version 0.1.0

  UE4SS is downloaded from its official GitHub release (pinned below), checked
  against its SHA-256 and cached in dist/cache. Tests pass -Ue4ssZip and
  -Ue4ssSha256 to use a local stand-in instead.
#>
param(
    [string]$Version = "0.0.0-dev",
    [string]$OutDir,
    [string]$Ue4ssZip,
    [string]$Ue4ssSha256
)

$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSVersion.Major -lt 6) {
    $env:PSModulePath = @(
        (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\Modules'),
        [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    ) -join ';'
}
$ProgressPreference = 'SilentlyContinue' # Invoke-WebRequest is very slow with the progress bar on 5.1

# --- Pinned UE4SS release ----------------------------------------------------
$Ue4ssVersion = '4.0.0'
$Ue4ssUrl = "https://github.com/UE4SS-RE/RE-UE4SS/releases/download/v$Ue4ssVersion/UE4SS_v$Ue4ssVersion.zip"
$Ue4ssPinnedSha256 = '251ad0d1381a241750e036f5918cbf2b5d7ec58ebc608cb2dd09d459d0c81e45'

$root = Split-Path $PSScriptRoot -Parent
$dist = if ($OutDir) { $OutDir } else { Join-Path $root 'dist' }
# Use the long form of the path from here on. Windows PowerShell 5.1's New-Item
# fails under 8.3 short paths (CI's TEMP is C:\Users\RUNNER~1\...), and
# Resolve-Path / Get-ChildItem disagree about short vs long names.
[void][IO.Directory]::CreateDirectory($dist)
$dist = (Get-Item -LiteralPath $dist).FullName

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem

function New-ReleaseZip([string]$SourceDir, [string]$ZipPath) {
    if (Test-Path -LiteralPath $ZipPath) { Remove-Item -LiteralPath $ZipPath }
    # Add entries by hand so paths use forward slashes (the zip spec) on Windows PowerShell 5.1 too
    $archive = [IO.Compression.ZipFile]::Open($ZipPath, 'Create')
    try {
        $base = (Get-Item -LiteralPath $SourceDir).FullName.TrimEnd('\', '/')
        foreach ($f in Get-ChildItem -LiteralPath $SourceDir -Recurse -File | Sort-Object FullName) {
            $entry = $f.FullName.Substring($base.Length + 1) -replace '\\', '/'
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entry)
        }
    } finally { $archive.Dispose() }
    Write-Host "Built $ZipPath"
}

function Copy-RoadieMod([string]$StageDir) {
    $modOut = Join-Path $StageDir 'ue4ss/Mods/Roadie'
    [void][IO.Directory]::CreateDirectory($modOut)
    Copy-Item (Join-Path $root 'mod/Roadie/*') $modOut -Recurse
    [IO.File]::WriteAllText((Join-Path $modOut 'Scripts/roadie/version.lua'), "return `"$Version`"`n", [Text.UTF8Encoding]::new($false))
    Copy-Item (Join-Path $root 'LICENSE') (Join-Path $modOut 'LICENSE.txt')
}

function Get-Ue4ssZip {
    if ($Ue4ssZip) {
        $path = (Get-Item -LiteralPath $Ue4ssZip).FullName
        $expected = if ($Ue4ssSha256) { $Ue4ssSha256 } else { $Ue4ssPinnedSha256 }
    } else {
        $cache = Join-Path $dist 'cache'
        [void][IO.Directory]::CreateDirectory($cache)
        $path = Join-Path $cache "UE4SS_v$Ue4ssVersion.zip"
        $expected = $Ue4ssPinnedSha256
        if (-not (Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $expected.ToUpper()) {
            if ($PSVersionTable.PSVersion.Major -lt 6) {
                [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            }
            Write-Host "Downloading UE4SS $Ue4ssVersion"
            Invoke-WebRequest -UseBasicParsing -Uri $Ue4ssUrl -OutFile $path
        }
    }
    $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($actual -ne $expected.ToUpper()) {
        throw "UE4SS zip checksum mismatch.`n  file:     $path`n  expected: $($expected.ToUpper())`n  actual:   $actual"
    }
    return $path
}

$stage = Join-Path $dist 'stage'
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue

try {
    # Check UE4SS first so a bad download never leaves a half-built release behind.
    $ue4ss = Get-Ue4ssZip

    # Mod only
    $modStage = Join-Path $stage 'mod-only'
    Copy-RoadieMod $modStage
    New-ReleaseZip $modStage (Join-Path $dist "Roadie-$Version-mod-only.zip")

    # Full bundle: UE4SS exactly as released, plus Roadie
    $fullStage = Join-Path $stage 'full'
    [void][IO.Directory]::CreateDirectory($fullStage)
    [IO.Compression.ZipFile]::ExtractToDirectory($ue4ss, $fullStage)
    foreach ($required in 'dwmapi.dll', 'ue4ss/UE4SS.dll') {
        if (-not (Test-Path -LiteralPath (Join-Path $fullStage $required))) {
            throw "UE4SS zip doesn't have the expected layout: missing $required"
        }
    }
    if (Test-Path -LiteralPath (Join-Path $fullStage 'ue4ss/Mods/Roadie')) {
        throw "UE4SS zip already contains a Roadie mod folder"
    }
    Copy-RoadieMod $fullStage
    New-ReleaseZip $fullStage (Join-Path $dist "Roadie-$Version.zip")
} finally {
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
}
