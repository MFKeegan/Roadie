<#
  Builds the release zips in dist/ (or -OutDir):

    Roadie-<version>.zip            MelonLoader + Roadie. What most players download.
    Roadie-<version>-mod-only.zip   Roadie only, for players who already have MelonLoader.

  Both extract into the game folder (the one with StageTour.exe):

    Mods\Roadie.dll
    UserData\Roadie\Songs\README.txt
    UserData\Roadie\LICENSE.txt
    version.dll, MelonLoader\...     (full zip only)

    powershell -ExecutionPolicy Bypass -File scripts/package.ps1 -Version 0.1.0

  Roadie.dll is built in Release with that version. MelonLoader is downloaded
  from its official GitHub release (pinned in melonloader.ps1), checked against
  its SHA-256 and cached in dist/cache. Tests pass -MelonLoaderZip and
  -MelonLoaderSha256 to use a local stand-in, and -ModDll to skip the build.
#>
param(
    [string]$Version = "0.0.0-dev",
    [string]$OutDir,
    [string]$MelonLoaderZip,
    [string]$MelonLoaderSha256,
    [string]$ModDll
)

$ErrorActionPreference = 'Stop'

if ($PSVersionTable.PSVersion.Major -lt 6) {
    $env:PSModulePath = @(
        (Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'WindowsPowerShell\Modules'),
        [Environment]::GetEnvironmentVariable('PSModulePath', 'Machine')
    ) -join ';'
}
$ProgressPreference = 'SilentlyContinue'

# Pinned MelonLoader version, URL and SHA-256, and Get-MelonLoaderZip
. (Join-Path $PSScriptRoot 'melonloader.ps1')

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

function Copy-Roadie([string]$StageDir, [string]$Dll) {
    $mods = Join-Path $StageDir 'Mods'
    $data = Join-Path $StageDir 'UserData/Roadie'
    [void][IO.Directory]::CreateDirectory($mods)
    [void][IO.Directory]::CreateDirectory((Join-Path $data 'Songs'))
    Copy-Item -LiteralPath $Dll -Destination (Join-Path $mods 'Roadie.dll')
    Copy-Item -LiteralPath (Join-Path $root 'src/Roadie/Package/Songs/README.txt') -Destination (Join-Path $data 'Songs/README.txt')
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination (Join-Path $data 'LICENSE.txt')
}

$stage = Join-Path $dist 'stage'
Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue

try {
    # Check MelonLoader first so a bad download never leaves a half-built release behind.
    $melonLoader = Get-MelonLoaderZip -CacheDir (Join-Path $dist 'cache') -Zip $MelonLoaderZip -Sha256 $MelonLoaderSha256

    if (-not $ModDll) {
        $build = Join-Path $stage 'build'
        & dotnet build (Join-Path $root 'src/Roadie/Roadie.csproj') -c Release "-p:Version=$Version" "-p:RoadieGameDir=" -o $build --nologo -v quiet
        if ($LASTEXITCODE -ne 0) { throw "dotnet build failed with exit code $LASTEXITCODE" }
        $ModDll = Join-Path $build 'Roadie.dll'
    }
    $ModDll = (Get-Item -LiteralPath $ModDll).FullName

    # Mod only
    $modStage = Join-Path $stage 'mod-only'
    Copy-Roadie $modStage $ModDll
    New-ReleaseZip $modStage (Join-Path $dist "Roadie-$Version-mod-only.zip")

    # Full bundle: MelonLoader exactly as released, plus Roadie
    $fullStage = Join-Path $stage 'full'
    [void][IO.Directory]::CreateDirectory($fullStage)
    [IO.Compression.ZipFile]::ExtractToDirectory($melonLoader, $fullStage)
    foreach ($required in $MelonLoaderProxy, $MelonLoaderCore) {
        if (-not (Test-Path -LiteralPath (Join-Path $fullStage $required))) {
            throw "MelonLoader zip doesn't have the expected layout: missing $required"
        }
    }
    foreach ($ours in 'Mods/Roadie.dll', 'UserData/Roadie') {
        if (Test-Path -LiteralPath (Join-Path $fullStage $ours)) {
            throw "MelonLoader zip already contains $ours"
        }
    }
    Copy-Roadie $fullStage $ModDll
    New-ReleaseZip $fullStage (Join-Path $dist "Roadie-$Version.zip")
} finally {
    Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
}
