<#
  Runs the test suite with the local Lua install (winget DEVCOM.Lua) and
  LuaRocks packages (for -Coverage: luarocks install luacov).

    powershell -ExecutionPolicy Bypass -File scripts/test.ps1
    powershell -ExecutionPolicy Bypass -File scripts/test.ps1 unit -Filter ini
    powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Coverage
#>
param(
    [Parameter(Position = 0, ValueFromRemainingArguments = $true)][string[]]$Dirs,
    [string]$Filter,
    [switch]$Coverage,
    [int]$MinCoverage = 90,
    [switch]$VerboseTests
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

$lua = (Get-Command lua -ErrorAction SilentlyContinue).Source
if (-not $lua) { $lua = Join-Path $env:LOCALAPPDATA 'Programs\Lua\bin\lua.exe' }
if (-not (Test-Path $lua)) { throw "Lua 5.4 not found. Install it with: winget install DEVCOM.Lua" }

$luarocks = Join-Path (Split-Path $lua) 'luarocks.exe'
if (Test-Path $luarocks) {
    $env:LUA_PATH = (& $luarocks path --lr-path) + ';;'
    $env:LUA_CPATH = (& $luarocks path --lr-cpath) + ';;'
}

$argsList = @('tests/run.lua')
if ($Dirs) { $argsList += $Dirs }
if ($Filter) { $argsList += @('--filter', $Filter) }
if ($VerboseTests) { $argsList += '--verbose' }
if ($Coverage) { $argsList += @('--coverage', '--min-coverage', $MinCoverage) }

& $lua @argsList
exit $LASTEXITCODE
