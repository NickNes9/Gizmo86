[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)] [string] $GameDirectory,
    [string] $ExistingExport,
    [string] $InventoryExport,
    [switch] $SkipTests
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
$runDirectory = Join-Path $projectRoot ('artifacts\verification\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runDirectory -Force | Out-Null
$results = [System.Collections.Generic.List[object]]::new()
function Invoke-Check {
    param([string] $Name, [string] $Executable, [string[]] $Arguments)
    Write-Host "[$Name] running"
    $timer = [Diagnostics.Stopwatch]::StartNew()
    $log = Join-Path $runDirectory ($Name + '.log')
    & $Executable @Arguments 2>&1 | Tee-Object -FilePath $log | Out-Host
    $code = $LASTEXITCODE
    $timer.Stop()
    $results.Add([pscustomobject]@{name=$Name; exitCode=$code; seconds=[math]::Round($timer.Elapsed.TotalSeconds,2); log=$log})
    $results | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath (Join-Path $runDirectory 'summary.json') -Encoding UTF8
    Write-Host "[$Name] exit $code ($($timer.Elapsed.TotalSeconds.ToString('F1')) seconds)"
    if ($code -ne 0) { throw "Check failed: $Name. Evidence: $log" }
}
Push-Location $projectRoot
try {
    Invoke-Check 'build' 'dotnet' @('build', 'Gizmo86.sln', '--nologo')
    if (!$SkipTests) {
        Invoke-Check 'tests' 'dotnet' @('test', '--project', 'src/Gizmo86.Core.Tests', '--no-build')
    }
    $cli = Join-Path $projectRoot 'src\Gizmo86.Cli\bin\Debug\net10.0\Gizmo86.Cli.dll'
    if (!(Test-Path -LiteralPath $cli)) { throw "CLI build not found: $cli" }
    Invoke-Check 'scan' 'dotnet' @($cli, 'scan', $GameDirectory)
    Invoke-Check 'catalog' 'dotnet' @($cli, 'export', $GameDirectory, '--dry-run')
    Invoke-Check 'texture-search' 'dotnet' @($cli, 'export', $GameDirectory, '--dry-run', '--search', 'quickclaw_body')
    if ($ExistingExport) {
        Invoke-Check 'preservation' 'dotnet' @($cli, 'verify', $GameDirectory, '--out', $ExistingExport)
    }
    Invoke-Check 'install-inventory' 'dotnet' @($cli, 'inventory', $GameDirectory, '--json', (Join-Path $runDirectory 'inventory.json'))
    if ($InventoryExport) {
        Invoke-Check 'install-preservation' 'dotnet' @($cli, 'inventory', $GameDirectory, '--verify', $InventoryExport)
    }
    Write-Host "Checks passed. Evidence: $runDirectory"
} finally { Pop-Location }
