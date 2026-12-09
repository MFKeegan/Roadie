<#
  Builds dist/Roadie-<version>.zip. Its contents extract into the game's
  <Project>\Binaries\Win64\ folder (next to the UE4SS dwmapi.dll).

    pwsh scripts/package.ps1 -Version 0.1.0
#>
param(
    [string]$Version = "0.0.0-dev",
    [string]$OutDir
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dist = if ($OutDir) { $OutDir } else { Join-Path $root 'dist' }
# Use the long form of the path from here on. Windows PowerShell 5.1's New-Item
# fails under 8.3 short paths (CI's TEMP is C:\Users\RUNNER~1\...), and
# Resolve-Path / Get-ChildItem disagree about short vs long names.
[void][IO.Directory]::CreateDirectory($dist)
$dist = (Get-Item -LiteralPath $dist).FullName
$stage = Join-Path $dist 'stage'
$modOut = Join-Path $stage 'ue4ss/Mods/Roadie'

Remove-Item $stage -Recurse -Force -ErrorAction SilentlyContinue
[void][IO.Directory]::CreateDirectory($modOut)
Copy-Item (Join-Path $root 'mod/Roadie/*') $modOut -Recurse
[IO.File]::WriteAllText((Join-Path $modOut 'Scripts/roadie/version.lua'), "return `"$Version`"`n", [Text.UTF8Encoding]::new($false))
Copy-Item (Join-Path $root 'LICENSE') (Join-Path $modOut 'LICENSE.txt')

$zip = Join-Path $dist "Roadie-$Version.zip"
Remove-Item $zip -ErrorAction SilentlyContinue
# Add entries by hand so paths use forward slashes (the zip spec) on Windows PowerShell 5.1 too
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::Open($zip, 'Create')
try {
    $stageFull = (Get-Item -LiteralPath $stage).FullName.TrimEnd('\', '/')
    foreach ($f in Get-ChildItem $stage -Recurse -File) {
        $entry = $f.FullName.Substring($stageFull.Length + 1) -replace '\\', '/'
        [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $f.FullName, $entry)
    }
} finally { $archive.Dispose() }
Remove-Item $stage -Recurse -Force
Write-Host "Built $zip"
