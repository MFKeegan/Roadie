<#
  The pinned MelonLoader release, shared by package.ps1 and dev-install.ps1.
  Dot-source it:  . (Join-Path $PSScriptRoot 'melonloader.ps1')

  To update MelonLoader, change the version and the hash together, update the
  LavaGang.MelonLoader package version in src/Roadie/Roadie.csproj to match,
  then test the new version in the game before releasing.
#>

$MelonLoaderVersion = '0.7.3'
$MelonLoaderUrl = "https://github.com/LavaGang/MelonLoader/releases/download/v$MelonLoaderVersion/MelonLoader.x64.zip"
$MelonLoaderPinnedSha256 = '5b2b2f3d1cd42b59ec886c5bdc2663edae87a0097a4f4a8f58c0965a99dda416'

# Files that show a game folder has MelonLoader, relative to the game folder.
# version.dll alone could be some other tool's proxy.
$MelonLoaderProxy = 'version.dll'
$MelonLoaderCore = 'MelonLoader\net6\MelonLoader.dll'

# Returns the path of a checksum-verified MelonLoader zip. With -Zip, checks that
# file (against -Sha256, or the pinned hash); otherwise downloads the pinned
# release into -CacheDir, reusing a cached copy whose checksum still matches.
function Get-MelonLoaderZip([string]$CacheDir, [string]$Zip, [string]$Sha256) {
    if ($Zip) {
        $path = (Get-Item -LiteralPath $Zip).FullName
        $expected = if ($Sha256) { $Sha256 } else { $MelonLoaderPinnedSha256 }
    } else {
        [void][IO.Directory]::CreateDirectory($CacheDir)
        $path = Join-Path $CacheDir "MelonLoader.x64-v$MelonLoaderVersion.zip"
        $expected = $MelonLoaderPinnedSha256
        if (-not (Test-Path -LiteralPath $path) -or (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $expected.ToUpper()) {
            if ($PSVersionTable.PSVersion.Major -lt 6) {
                [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
            }
            Write-Host "Downloading MelonLoader $MelonLoaderVersion"
            $ProgressPreference = 'SilentlyContinue' # Invoke-WebRequest is very slow with the progress bar on 5.1
            Invoke-WebRequest -UseBasicParsing -Uri $MelonLoaderUrl -OutFile $path
        }
    }
    $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash
    if ($actual -ne $expected.ToUpper()) {
        throw "MelonLoader zip checksum mismatch.`n  file:     $path`n  expected: $($expected.ToUpper())`n  actual:   $actual"
    }
    return $path
}

# 'installed', 'missing' or 'foreign' (a version.dll that isn't MelonLoader's).
function Get-MelonLoaderState([string]$GameDir) {
    $proxy = Test-Path -LiteralPath (Join-Path $GameDir $MelonLoaderProxy)
    $core = Test-Path -LiteralPath (Join-Path $GameDir $MelonLoaderCore)
    if ($proxy -and $core) { return 'installed' }
    if ($proxy) { return 'foreign' }
    return 'missing'
}
