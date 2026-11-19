[CmdletBinding()]
param(
    [string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$archiveCsvPath = Join-Path $repoRoot 'docs\PC-LEVEL-CONNECTIONS.csv'
$userCsvPath = Join-Path $repoRoot 'docs\PC-LEVEL-CONNECTIONS-USER-REPORTED.csv'
$schemaPath = Join-Path $repoRoot 'docs\schemas\pc-randomizer-route-candidates.schema.json'
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repoRoot 'docs\data\pc-randomizer-route-candidates.json'
}
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)

foreach ($path in @($archiveCsvPath, $userCsvPath, $schemaPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required source/schema file not found: $path"
    }
}

$routes = [System.Collections.Generic.List[object]]::new()
$sequence = 0
foreach ($row in Import-Csv -LiteralPath $archiveCsvPath) {
    $sequence++
    $routes.Add([ordered]@{
        recordId = "archive-map-$sequence"
        recordType = 'archive-map-pair'
        source = $row.source
        fromArchiveId = $row.endpoint_a_canonical_archive_id
        fromSourceId = $row.endpoint_a
        fromName = $row.endpoint_a_human_name
        fromNameResolution = $row.endpoint_a_name_resolution
        fromResolutionEvidence = $row.endpoint_a_name_basis
        toArchiveId = $row.endpoint_b_canonical_archive_id
        toSourceId = $row.endpoint_b
        toName = $row.endpoint_b_human_name
        toNameResolution = $row.endpoint_b_name_resolution
        toResolutionEvidence = $row.endpoint_b_name_basis
        directionality = 'unknown'
        verification = 'archive-map-pair-only'
        traversalEligible = $false
        sourceRecord = $row.raw_label
        sourceOffset = $row.record_byte_offset
        evidence = 'Extracted from the installed PC quickdat.arc map data; proves a map pair, not a traversable runtime transition.'
    })
}

$sequence = 0
foreach ($row in Import-Csv -LiteralPath $userCsvPath) {
    $sequence++
    $isDirection = $row.record_type -eq 'direction'
    $routes.Add([ordered]@{
        recordId = "user-report-$sequence"
        recordType = if ($isDirection) { 'user-reported-direction' } else { 'user-reported-link' }
        source = $row.source
        fromArchiveId = $row.from_archive_id
        fromSourceId = $row.from_archive_id
        fromName = $row.from_level
        fromNameResolution = 'user-supplied'
        fromResolutionEvidence = 'Level name and archive ID supplied by the user.'
        toArchiveId = $row.to_archive_id
        toSourceId = $row.to_archive_id
        toName = $row.to_level
        toNameResolution = 'user-supplied'
        toResolutionEvidence = 'Level name and archive ID supplied by the user.'
        directionality = if ($row.direction -match '→') { 'directed' } else { 'unknown' }
        verification = if ($isDirection) { 'user-reported-direction-unverified' } else { 'user-reported-link-unverified' }
        traversalEligible = $false
        sourceRecord = $row.record_type
        sourceOffset = $null
        evidence = $row.basis
    })
}

$document = [ordered]@{
    schemaVersion = 1
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    platform = 'PC'
    useStatus = 'research-candidate-only'
    sourceFiles = @(
        [ordered]@{ path = 'docs/PC-LEVEL-CONNECTIONS.csv'; sha256 = (Get-FileHash -LiteralPath $archiveCsvPath -Algorithm SHA256).Hash.ToLowerInvariant() },
        [ordered]@{ path = 'docs/PC-LEVEL-CONNECTIONS-USER-REPORTED.csv'; sha256 = (Get-FileHash -LiteralPath $userCsvPath -Algorithm SHA256).Hash.ToLowerInvariant() }
    )
    routes = @($routes)
}

$parent = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}
$temporaryPath = "$OutputPath.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    $document | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $temporaryPath -Encoding utf8
    Move-Item -LiteralPath $temporaryPath -Destination $OutputPath -Force
}
finally {
    if (Test-Path -LiteralPath $temporaryPath) {
        Remove-Item -LiteralPath $temporaryPath -Force
    }
}

$archiveCount = @($routes | Where-Object recordType -eq 'archive-map-pair').Count
$userLinkCount = @($routes | Where-Object recordType -eq 'user-reported-link').Count
$directionCount = @($routes | Where-Object recordType -eq 'user-reported-direction').Count
Write-Output "Wrote $OutputPath"
Write-Output "Archive map pairs: $archiveCount; user links: $userLinkCount; user direction assertions: $directionCount"
