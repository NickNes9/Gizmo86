param(
    [Parameter(Mandatory)][string]$CoreAssembly,
    [Parameter(Mandatory)][string]$GameExecutable,
    [Parameter(Mandatory)][string]$PriorHelper,
    [Parameter(Mandatory)][string]$PriorConfig,
    [Parameter(Mandatory)][string]$CurrentHelper
)

$ErrorActionPreference = 'Stop'
$GameExecutable = (Resolve-Path -LiteralPath $GameExecutable).Path
$PriorHelper = (Resolve-Path -LiteralPath $PriorHelper).Path
$PriorConfig = (Resolve-Path -LiteralPath $PriorConfig).Path
$CurrentHelper = (Resolve-Path -LiteralPath $CurrentHelper).Path
Add-Type -Path (Resolve-Path -LiteralPath $CoreAssembly).Path
$root = Join-Path ([IO.Path]::GetTempPath()) ('GizmoRuntimeUpgrade-' + [guid]::NewGuid().ToString('N'))
$game = Join-Path $root 'Game'
$recovery = Join-Path $root 'recovery'
function Get-FixtureHash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
try {
    New-Item -ItemType Directory -Path $game | Out-Null
    $exe = Join-Path $game 'PITFALL The Lost Expedition.exe'
    $shim = Join-Path $game 'd3d9.dll'
    $config = Join-Path $game 'gizmo86-d3d9.ini'
    Copy-Item -LiteralPath $GameExecutable -Destination $exe
    Copy-Item -LiteralPath $PriorHelper -Destination $shim
    Copy-Item -LiteralPath $PriorConfig -Destination $config
    $oldHash = Get-FixtureHash $shim
    $configHash = Get-FixtureHash $config
    # Mirror an existing Gizmo-owned installation without using its real ownership record.
    $directory = [IO.Path]::GetFullPath($game)
    $idBytes = [Text.Encoding]::UTF8.GetBytes($directory.ToUpperInvariant())
    $id = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($idBytes))
    $ownershipDirectory = Join-Path $recovery 'display-ownership'
    New-Item -ItemType Directory -Path $ownershipDirectory | Out-Null
    $ownership = Join-Path $ownershipDirectory ($id + '.json')
    @{ Directory = $directory; ShimHash = $oldHash; ConfigHash = $configHash } |
        ConvertTo-Json -Compress | Set-Content -LiteralPath $ownership -Encoding utf8NoBOM
    $ownerHash = Get-FixtureHash $ownership
    $transaction = [Gizmo86.Core.GameSettings.OwnedDisplayPreparation]::PrepareKnownRuntimeUpgrade($game, $CurrentHelper, $recovery)
    if ($null -eq $transaction) { throw 'Exact prior helper was not recognized.' }
    $transaction.Commit()
    if ((Get-FixtureHash $shim) -ne (Get-FixtureHash $CurrentHelper)) { throw 'Upgrade did not match the current helper.' }
    if ((Get-FixtureHash $config) -ne $configHash) { throw 'Configuration changed during upgrade.' }
    $result = $transaction.Rollback()
    if (-not $result.Success -or (Get-FixtureHash $shim) -ne $oldHash -or
        (Get-FixtureHash $config) -ne $configHash -or (Get-FixtureHash $ownership) -ne $ownerHash) {
        throw 'Rollback did not restore the original files.'
    }
    'PASS: exact helper upgrade preserves config and rolls back.'
    $transaction = [Gizmo86.Core.GameSettings.OwnedDisplayPreparation]::PrepareKnownRuntimeUpgrade($game, $CurrentHelper, $recovery)
    $transaction.Commit()
    $transaction.Complete()
    $result = [Gizmo86.Core.GameSettings.OwnedDisplayPreparation]::ValidateExisting($game, $CurrentHelper, $recovery)
    if (-not $result.Success) { throw $result.Message }
    'PASS: completed upgrade has valid ownership.'
    [IO.File]::AppendAllText($config, 'fixture change')
    $changedHash = Get-FixtureHash $config
    if ($null -ne [Gizmo86.Core.GameSettings.OwnedDisplayPreparation]::PrepareKnownRuntimeUpgrade($game, $CurrentHelper, $recovery)) {
        throw 'An edited configuration was unexpectedly accepted.'
    }
    if ((Get-FixtureHash $config) -ne $changedHash) { throw 'Edited configuration was changed.' }
    'PASS: edited configuration is preserved.'
}
finally {
    $full = [IO.Path]::GetFullPath($root)
    if ([IO.Path]::GetDirectoryName($full) -eq [IO.Path]::GetTempPath().TrimEnd([IO.Path]::DirectorySeparatorChar) -and
        [IO.Path]::GetFileName($full) -match '^GizmoRuntimeUpgrade-[0-9a-f]{32}$' -and (Test-Path -LiteralPath $full)) {
        Remove-Item -LiteralPath $full -Recurse -Force
    }
}
