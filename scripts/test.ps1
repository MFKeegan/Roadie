<#
  Runs Roadie's tests, as CI does.

    powershell -ExecutionPolicy Bypass -File scripts/test.ps1              all tests
    powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Unit        Roadie.Core tests only (fast)
    powershell -ExecutionPolicy Bypass -File scripts/test.ps1 -Coverage    unit tests with a coverage check

  -Coverage writes TestResults/coverage.cobertura.xml and fails if line
  coverage of Roadie.Core is under -MinCoverage percent (default 90).
  Anything after the switches goes to the test runner, for example:
    scripts/test.ps1 -Unit --filter-class "*FuzzTests"
#>
[CmdletBinding(PositionalBinding = $false)]
param(
    [switch]$Unit,
    [switch]$Coverage,
    [int]$MinCoverage = 90,
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$RunnerArgs
)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
Set-Location $root

function Invoke-Tests([string]$Project, [string[]]$Extra) {
    $runner = @()
    if ($Extra) { $runner += $Extra }
    if ($RunnerArgs) { $runner += $RunnerArgs }
    if ($runner.Count -gt 0) {
        & dotnet test --project $Project -- @runner
    } else {
        & dotnet test --project $Project
    }
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

if ($Coverage) {
    $report = Join-Path $root 'TestResults/coverage.cobertura.xml'
    Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
    Invoke-Tests 'tests/Roadie.Core.Tests' @('--coverage', '--coverage-output-format', 'cobertura', '--coverage-output', $report)
    $xml = [xml](Get-Content -LiteralPath $report -Raw)
    $core = $xml.coverage.packages.package | Where-Object { $_.name -eq 'Roadie.Core' }
    if (-not $core) { throw "No Roadie.Core coverage in $report" }
    $line = [math]::Round([double]$core.'line-rate' * 100, 1)
    $branch = [math]::Round([double]$core.'branch-rate' * 100, 1)
    Write-Host "Roadie.Core coverage: $line% of lines, $branch% of branches (minimum $MinCoverage% of lines)"
    if ($line -lt $MinCoverage) {
        Write-Error "Line coverage $line% is under $MinCoverage%."
        exit 1
    }
} else {
    Invoke-Tests 'tests/Roadie.Core.Tests' @()
}

if (-not $Unit) {
    Invoke-Tests 'tests/Roadie.E2E.Tests' @()
}
