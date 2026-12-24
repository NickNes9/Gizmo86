[CmdletBinding()]
param(
    [string] $RunDirectory
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
$projectRoot = Split-Path $PSScriptRoot -Parent
if ([string]::IsNullOrWhiteSpace($RunDirectory)) {
    $RunDirectory = Join-Path $projectRoot ('artifacts\verification\rc156-safe-' + [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss'))
}
$RunDirectory = [IO.Path]::GetFullPath($RunDirectory)
New-Item -ItemType Directory -Path $RunDirectory -Force | Out-Null
$userData = Join-Path $RunDirectory 'isolated-user-data'
New-Item -ItemType Directory -Path $userData -Force | Out-Null
$sourceGame = Join-Path $RunDirectory 'four-image-fixture'
$sourceData = Join-Path $sourceGame 'Game/data'
$imageOutput = Join-Path $RunDirectory 'four-image-export'
$panelOutput = Join-Path $RunDirectory 'asset-panel-command-output'

# Point all optional game data at missing paths under this run folder. The test attributes will
# report their game/loose-tree integrations as skipped, and cannot silently fall back to the user's
# installed copy or Downloads. Unit tests continue to use their own temporary fixtures.
$savedEnvironment = @{}
$environmentNames = @(
    'GIZMO86_USER_DATA_DIR', 'GIZMO86_FIXTURE_ROOT', 'GIZMO86_LOOSE_TREE',
    'GIZMO86_RESEARCH_TREE', 'GIZMO86_ASSET_COMMAND_DATA', 'GIZMO86_ASSET_COMMAND_OUTPUT',
    'TESTINGPLATFORM_TELEMETRY_OPTOUT'
)
foreach ($name in $environmentNames) { $savedEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
[Environment]::SetEnvironmentVariable('GIZMO86_USER_DATA_DIR', $userData, 'Process')
[Environment]::SetEnvironmentVariable('GIZMO86_FIXTURE_ROOT', (Join-Path $RunDirectory 'unavailable-game-fixture'), 'Process')
[Environment]::SetEnvironmentVariable('GIZMO86_LOOSE_TREE', (Join-Path $RunDirectory 'unavailable-loose-tree'), 'Process')
[Environment]::SetEnvironmentVariable('GIZMO86_RESEARCH_TREE', (Join-Path $RunDirectory 'unavailable-research-tree'), 'Process')
[Environment]::SetEnvironmentVariable('GIZMO86_ASSET_COMMAND_DATA', $sourceData, 'Process')
[Environment]::SetEnvironmentVariable('GIZMO86_ASSET_COMMAND_OUTPUT', $panelOutput, 'Process')
[Environment]::SetEnvironmentVariable('TESTINGPLATFORM_TELEMETRY_OPTOUT', '1', 'Process')

$results = [Collections.Generic.List[object]]::new()
function Invoke-Logged {
    param([string] $Name, [string] $Executable, [string[]] $Arguments)
    $log = Join-Path $RunDirectory ($Name + '.log')
    Push-Location $projectRoot
    try {
        & $Executable @Arguments 2>&1 | Tee-Object -FilePath $log | Out-Host
        $exitCode = $LASTEXITCODE
    }
    finally { Pop-Location }

    $content = if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log -Raw } else { '' }
    $number = [regex]::Match($content, '(?m)^\s*total:\s*(\d+)\s*$')
    $failedMatch = [regex]::Match($content, '(?m)^\s*failed:\s*(\d+)\s*$')
    $passedMatch = [regex]::Match($content, '(?m)^\s*succeeded:\s*(\d+)\s*$')
    $skippedMatch = [regex]::Match($content, '(?m)^\s*skipped:\s*(\d+)\s*$')
    $failed = if ($failedMatch.Success) { [int]$failedMatch.Groups[1].Value } else { $null }
    $registryPrerequisiteFailures = 0
    if ($Name -eq 'core-suite') {
        $registryPrerequisiteFailures = [regex]::Matches($content,
            '(?m)^failed Gizmo86\.Core\.Tests\.GameSettingsWriterTests\.').Count
    }
    $results.Add([pscustomobject]@{
        name = $Name
        exitCode = $exitCode
        total = if ($number.Success) { [int]$number.Groups[1].Value } else { $null }
        failed = $failed
        succeeded = if ($passedMatch.Success) { [int]$passedMatch.Groups[1].Value } else { $null }
        skipped = if ($skippedMatch.Success) { [int]$skippedMatch.Groups[1].Value } else { $null }
        registryPrerequisiteFailures = $registryPrerequisiteFailures
        otherFailures = if ($null -ne $failed) { [Math]::Max(0, $failed - $registryPrerequisiteFailures) } else { $null }
        log = $log
    })
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $RunDirectory 'summary.json') -Encoding utf8
    Write-Host "[$Name] exit $exitCode; log: $log"
}

try {
    Invoke-Logged 'build-core-tests' 'dotnet' @('build', 'src/Gizmo86.Core.Tests/Gizmo86.Core.Tests.csproj', '--no-restore', '--nologo', '--verbosity', 'quiet')
    if ($results[-1].exitCode -ne 0) { throw 'Core test build failed; see build-core-tests.log.' }
    Invoke-Logged 'build-ui-host' 'dotnet' @('build', 'src/Gizmo86.Next.Tests/Gizmo86.Next.Tests.csproj', '--no-restore', '--nologo', '--verbosity', 'quiet')
    if ($results[-1].exitCode -ne 0) { throw 'UI test-host build failed; see build-ui-host.log.' }
    Invoke-Logged 'build-app' 'dotnet' @('build', 'src/Gizmo86.Next/Gizmo86.Next.csproj', '--no-restore', '--nologo', '--verbosity', 'quiet')
    if ($results[-1].exitCode -ne 0) { throw 'Desktop app build failed; see build-app.log.' }
    Invoke-Logged 'build-cli' 'dotnet' @('build', 'src/Gizmo86.Cli/Gizmo86.Cli.csproj', '--no-restore', '--nologo', '--verbosity', 'quiet')
    if ($results[-1].exitCode -ne 0) { throw 'CLI build failed; see build-cli.log.' }

    Invoke-Logged 'core-suite' (Join-Path $projectRoot 'src/Gizmo86.Core.Tests/bin/Debug/net10.0/Gizmo86.Core.Tests.exe') @('--progress', 'off')
    Invoke-Logged 'asset-fixtures' (Join-Path $projectRoot 'src/Gizmo86.Core.Tests/bin/Debug/net10.0/Gizmo86.Core.Tests.exe') @(
        '--filter-class', 'Gizmo86.Core.Tests.ViewModels.CatalogViewModelTests',
        '--filter-class', 'Gizmo86.Core.Tests.Export.AssetExporterTests',
        '--filter-class', 'Gizmo86.Core.Tests.Images.StandaloneImageDecoderTests',
        '--filter-class', 'Gizmo86.Core.Tests.Images.GreyscaleCodecTests',
        '--progress', 'off'
    )
    $imageSource = Join-Path $projectRoot 'artifacts/rc156-standalone-images-20261203/Images'
    New-Item -ItemType Directory -Path $sourceData -Force | Out-Null
    foreach ($name in @('Splash.arc', 'brush.arc', 'damp.arc', 'fade.arc')) {
        $sourceFile = Join-Path $imageSource $name
        if (!(Test-Path -LiteralPath $sourceFile -PathType Leaf)) { throw "Disposable RC156 image fixture is missing: $sourceFile" }
        Copy-Item -LiteralPath $sourceFile -Destination (Join-Path $sourceData $name)
    }
    Invoke-Logged 'asset-panel-host' (Join-Path $projectRoot 'src/Gizmo86.Next.Tests/bin/Debug/net10.0-windows/Gizmo86.Next.Tests.exe') @('--progress', 'off')

    Invoke-Logged 'four-image-cli-export' 'dotnet' @(
        (Join-Path $projectRoot 'src/Gizmo86.Cli/bin/Debug/net10.0/Gizmo86.Cli.dll'),
        'export', $sourceGame, '--out', $imageOutput, '--category', 'Images',
        '--formats', 'raw,png,jpeg', '--manifest'
    )
    if ($results[-1].exitCode -ne 0) { throw 'Four-image CLI export failed; see four-image-cli-export.log.' }
    $manifest = Get-Content -LiteralPath (Join-Path $imageOutput 'manifest.json') -Raw | ConvertFrom-Json
    if ($manifest.artifacts.Count -ne 12) { throw "Expected 12 standalone-image outputs; found $($manifest.artifacts.Count)." }
    foreach ($name in @('Splash.arc', 'brush.arc', 'damp.arc', 'fade.arc')) {
        $sourceFile = Join-Path $sourceData $name
        $raw = Join-Path $imageOutput ("Images/" + $name)
        $sourceHash = (Get-FileHash -LiteralPath $sourceFile -Algorithm SHA256).Hash
        $outputHash = (Get-FileHash -LiteralPath $raw -Algorithm SHA256).Hash
        if ($sourceHash -ne $outputHash) { throw "Raw image export changed bytes for $name." }
        foreach ($extension in @('.png', '.jpg')) {
            $converted = Join-Path $imageOutput ("Images/" + [IO.Path]::GetFileNameWithoutExtension($name) + $extension)
            $bitmap = [System.Drawing.Image]::FromFile($converted)
            try {
                $expected = switch ($name) { 'Splash.arc' { 512 } 'brush.arc' { 64 } default { 128 } }
                if ($bitmap.Width -ne $expected -or $bitmap.Height -ne $expected) {
                    throw "$name $extension dimensions were $($bitmap.Width)x$($bitmap.Height), expected ${expected}x${expected}."
                }
            }
            finally { $bitmap.Dispose() }
        }
    }
    $results.Add([pscustomobject]@{
        name = 'four-image-output-verification'; exitCode = 0; total = 12; failed = 0; succeeded = 12; skipped = 0
        registryPrerequisiteFailures = 0; otherFailures = 0; log = (Join-Path $RunDirectory 'four-image-cli-export.log')
    })
    $results | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $RunDirectory 'summary.json') -Encoding utf8
}
finally {
    foreach ($name in $environmentNames) {
        [Environment]::SetEnvironmentVariable($name, $savedEnvironment[$name], 'Process')
    }
}

$failedRun = $results | Where-Object { $_.exitCode -ne 0 }
if ($failedRun) {
    Write-Error "One or more checks failed. Raw logs and unsuppressed exit codes are in $RunDirectory."
    exit 1
}
Write-Host "All recorded checks passed. Evidence: $RunDirectory"
