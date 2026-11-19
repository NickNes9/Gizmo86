[CmdletBinding()]
param(
    [string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$levelListPath = Join-Path $repoRoot 'docs\PC-LEVEL-LIST.md'
$pcNamesPath = Join-Path $repoRoot 'src\Gizmo86.Desktop\ViewModels\PcLevelNames.cs'
$archiveCsvPath = Join-Path $repoRoot 'docs\PC-LEVEL-CONNECTIONS.csv'
$userCsvPath = Join-Path $repoRoot 'docs\PC-LEVEL-CONNECTIONS-USER-REPORTED.csv'
$localRoutesPath = Join-Path $repoRoot 'docs\data\pc-randomizer-route-candidates.json'
$communityRoutesPath = Join-Path $repoRoot 'docs\data\pc-community-transition-candidates.json'
$runtimeVerificationPath = Join-Path $repoRoot 'docs\data\pc-randomizer-runtime-verifications.json'
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repoRoot 'docs\data\pc-randomizer-world-model.json'
}
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)

function Resolve-RepoPath([string]$RelativePath) {
    if ([System.IO.Path]::IsPathRooted($RelativePath)) {
        throw "Expected a repository-relative source path, got: $RelativePath"
    }
    $full = [System.IO.Path]::GetFullPath((Join-Path $repoRoot ($RelativePath -replace '/', '\')))
    $prefix = [System.IO.Path]::GetFullPath($repoRoot).TrimEnd('\') + '\'
    if (-not $full.StartsWith($prefix, [System.StringComparison]::OrdinalIgnoreCase)) {
        throw "Source path escapes the repository: $RelativePath"
    }
    return $full
}

foreach ($path in @($levelListPath, $pcNamesPath, $archiveCsvPath, $userCsvPath, $localRoutesPath, $communityRoutesPath, $runtimeVerificationPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required world-model input not found: $path"
    }
}

$levelById = @{}
$levelByCrc = @{}
$inventoryPattern = '^\|\s*(?<index>\d+)\s*\|\s*\x60(?<id>[^\x60]+)\x60\s*\|\s*(?<offset>[\d,]+)\s*\|\s*(?<size>[\d,]+)\s*\|\s*(?<class>[^|]+?)\s*\|$'
foreach ($line in Get-Content -LiteralPath $levelListPath) {
    $match = [regex]::Match($line, $inventoryPattern)
    if (-not $match.Success) { continue }
    $id = $match.Groups['id'].Value.Trim()
    if ($levelById.ContainsKey($id)) { throw "Duplicate PC level archive entry: $id" }
    $levelById[$id] = [ordered]@{
        levelId = $id
        archiveOrder = [int]$match.Groups['index'].Value
        archiveOffset = [long](($match.Groups['offset'].Value -replace ',', ''))
        archiveSizeBytes = [long](($match.Groups['size'].Value -replace ',', ''))
        inventoryClassification = $match.Groups['class'].Value.Trim()
        currentLevelCrc = $null
        pcDisplayName = $null
        nameResolution = 'archive-entry-only'
        communitySourceName = $null
        communityDefaultEntrance = $null
        loadabilityStatus = 'unverified'
    }
}
if ($levelById.Count -ne 90) {
    throw "Expected 90 levels.arc inventory rows; parsed $($levelById.Count). Check the source document format."
}

$crosswalkPattern = '^\|\s*\x60?(?<id>[^|\x60]+?)\x60?\s*\|\s*0x(?<crc>[A-Fa-f0-9]{8})\s*\|\s*(?<name>[^|]+?)\s*\|$'
foreach ($line in Get-Content -LiteralPath $levelListPath) {
    $match = [regex]::Match($line, $crosswalkPattern)
    if (-not $match.Success) { continue }
    $id = $match.Groups['id'].Value.Trim()
    $crc = '0x' + $match.Groups['crc'].Value.ToUpperInvariant()
    $name = $match.Groups['name'].Value.Trim()
    if (-not $levelById.ContainsKey($id)) { throw "PC name crosswalk references absent levels.arc entry: $id" }
    if ($levelByCrc.ContainsKey($crc)) { throw "Duplicate CurrentLevel CRC in PC level crosswalk: $crc" }
    $levelById[$id].currentLevelCrc = $crc
    $levelById[$id].pcDisplayName = $name
    $levelById[$id].nameResolution = 'exact-currentlevel-crc'
    $levelByCrc[$crc] = $levelById[$id]
}
if ($levelByCrc.Count -ne 62) {
    throw "Expected 62 exact PC name/CRC crosswalk rows; parsed $($levelByCrc.Count)."
}
$runtimeNameByCrc = @{}
$runtimeNamePattern = '\[0x(?<crc>[A-Fa-f0-9]{8})\]\s*=\s*"(?<name>[^"]+)"'
foreach ($match in [regex]::Matches((Get-Content -Raw -LiteralPath $pcNamesPath), $runtimeNamePattern)) {
    $runtimeNameByCrc['0x' + $match.Groups['crc'].Value.ToUpperInvariant()] = $match.Groups['name'].Value
}
if ($runtimeNameByCrc.Count -ne 62) {
    throw "Expected 62 runtime CurrentLevel name entries; parsed $($runtimeNameByCrc.Count)."
}
foreach ($crc in $levelByCrc.Keys) {
    if (-not $runtimeNameByCrc.ContainsKey($crc) -or $runtimeNameByCrc[$crc] -ne $levelByCrc[$crc].pcDisplayName) {
        throw "PC level-list/runtime-name mismatch for $crc."
    }
}

$local = Get-Content -Raw -LiteralPath $localRoutesPath | ConvertFrom-Json
$community = Get-Content -Raw -LiteralPath $communityRoutesPath | ConvertFrom-Json
$runtimeLedger = Get-Content -Raw -LiteralPath $runtimeVerificationPath | ConvertFrom-Json
if ($local.platform -ne 'PC' -or $community.platform -ne 'PC') {
    throw 'Both route inputs must describe the PC edition.'
}
if ($runtimeLedger.schemaVersion -ne 1 -or $runtimeLedger.platform -ne 'PC') {
    throw 'Runtime verification ledger must be schema version 1 for the PC edition.'
}

function Assert-SourceSnapshot($Document) {
    foreach ($source in @($Document.sourceFiles)) {
        $path = Resolve-RepoPath ([string]$source.path)
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
            throw "Input route dataset source is missing: $($source.path)"
        }
        $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne ([string]$source.sha256).ToLowerInvariant()) {
            throw "Route candidate dataset is stale relative to $($source.path); regenerate its source candidate JSON first."
        }
    }
}
Assert-SourceSnapshot $local
Assert-SourceSnapshot $community

$communityAreaById = @{}
foreach ($area in @($community.areas)) {
    $id = [string]$area.levelId
    if (-not $levelById.ContainsKey($id)) { throw "Community area references unknown archive entry: $id" }
    if ([string]$levelById[$id].currentLevelCrc -ne [string]$area.crc) {
        throw "Community area CRC does not match the local PC crosswalk: $id"
    }
    if ([string]$levelById[$id].pcDisplayName -ne [string]$area.pcName) {
        throw "Community PC display name does not match the local PC crosswalk: $id"
    }
    $communityAreaById[$id] = $area
    $levelById[$id].communitySourceName = [string]$area.sourceName
    if ($null -ne $area.defaultEntranceLevelId) {
        $entranceId = [string]$area.defaultEntranceLevelId
        if (-not $levelById.ContainsKey($entranceId)) {
            throw "Community default entrance references unknown archive entry: $entranceId"
        }
        if ([string]$levelById[$entranceId].currentLevelCrc -ne [string]$area.defaultEntranceCrc -or
            [string]$levelById[$entranceId].pcDisplayName -ne [string]$area.defaultEntrancePcName) {
            throw "Community default entrance does not match the local PC crosswalk: $id"
        }
        $levelById[$id].communityDefaultEntrance = [ordered]@{
            levelId = $entranceId
            currentLevelCrc = [string]$area.defaultEntranceCrc
            pcDisplayName = [string]$area.defaultEntrancePcName
            source = 'archived community transition candidate'
            runtimeVerified = $false
        }
    }
}

$archiveRows = @(Import-Csv -LiteralPath $archiveCsvPath)
$userRows = @(Import-Csv -LiteralPath $userCsvPath)
$routes = [System.Collections.Generic.List[object]]::new()

foreach ($candidate in @($local.routes)) {
    $fromId = [string]$candidate.fromArchiveId
    $toId = [string]$candidate.toArchiveId
    $from = if ($levelById.ContainsKey($fromId)) { $levelById[$fromId] } else { $null }
    $to = if ($levelById.ContainsKey($toId)) { $levelById[$toId] } else { $null }
    if ($null -ne $from -and $candidate.fromNameResolution -eq 'exact-crc' -and [string]$candidate.fromName -ne [string]$from.pcDisplayName) {
        throw "Local route source display name mismatch: $($candidate.recordId)"
    }
    if ($null -ne $to -and $candidate.toNameResolution -eq 'exact-crc' -and [string]$candidate.toName -ne [string]$to.pcDisplayName) {
        throw "Local route destination display name mismatch: $($candidate.recordId)"
    }
    $fromEndpointId = if ([string]::IsNullOrWhiteSpace([string]$candidate.fromSourceId)) { $fromId } else { [string]$candidate.fromSourceId }
    $toEndpointId = if ([string]::IsNullOrWhiteSpace([string]$candidate.toSourceId)) { $toId } else { [string]$candidate.toSourceId }
    $fromEndpointType = if ($null -ne $from) { 'level' } elseif ($candidate.fromNameResolution -eq 'map-marker') { 'map-marker' } else { 'unresolved' }
    $toEndpointType = if ($null -ne $to) { 'level' } elseif ($candidate.toNameResolution -eq 'map-marker') { 'map-marker' } else { 'unresolved' }
    $fromEndpointName = if ($null -ne $from) { $from.pcDisplayName } else { [string]$candidate.fromName }
    $toEndpointName = if ($null -ne $to) { $to.pcDisplayName } else { [string]$candidate.toName }
    if (($null -eq $from) -and ($candidate.fromNameResolution -notin @('map-marker', 'unresolved'))) {
        throw "Local route source has no PC level or explicit unresolved marker: $($candidate.recordId)"
    }
    if (($null -eq $to) -and ($candidate.toNameResolution -notin @('map-marker', 'unresolved'))) {
        throw "Local route destination has no PC level or explicit unresolved marker: $($candidate.recordId)"
    }

    $rawRow = $null
    if ($candidate.recordId -match '^archive-map-(\d+)$') {
        $index = [int]$Matches[1] - 1
        if ($index -lt 0 -or $index -ge $archiveRows.Count) { throw "Missing raw archive-map source row: $($candidate.recordId)" }
        $rawRow = $archiveRows[$index]
        if ($rawRow.raw_label -ne $candidate.sourceRecord) { throw "Archive-map source row changed: $($candidate.recordId)" }
    } elseif ($candidate.recordId -match '^user-report-(\d+)$') {
        $index = [int]$Matches[1] - 1
        if ($index -lt 0 -or $index -ge $userRows.Count) { throw "Missing raw user-route source row: $($candidate.recordId)" }
        $rawRow = $userRows[$index]
    } else {
        throw "Unknown local route candidate id: $($candidate.recordId)"
    }

    $routes.Add([ordered]@{
        recordId = [string]$candidate.recordId
        sourceCollection = if ($candidate.recordType -eq 'archive-map-pair') { 'installed-pc-map-pairs' } else { 'user-reported-route-assertions' }
        fromEndpointId = $fromEndpointId
        fromEndpointType = $fromEndpointType
        fromNameResolution = [string]$candidate.fromNameResolution
        fromLevelId = if ($null -eq $from) { $null } else { [string]$from.levelId }
        fromCurrentLevelCrc = if ($null -eq $from) { $null } else { [string]$from.currentLevelCrc }
        fromEndpointName = $fromEndpointName
        toEndpointId = $toEndpointId
        toEndpointType = $toEndpointType
        toNameResolution = [string]$candidate.toNameResolution
        toLevelId = if ($null -eq $to) { $null } else { [string]$to.levelId }
        toCurrentLevelCrc = if ($null -eq $to) { $null } else { [string]$to.currentLevelCrc }
        toEndpointName = $toEndpointName
        directionality = [string]$candidate.directionality
        sourceRequirements = $null
        verification = [string]$candidate.verification
        traversalEligible = $false
        evidence = [string]$candidate.evidence
        sourceRecord = $rawRow
        sourceCandidateRecord = $candidate
    })
}

foreach ($candidate in @($community.routes)) {
    $fromId = [string]$candidate.fromLevelId
    $toId = [string]$candidate.toLevelId
    if (-not $levelById.ContainsKey($fromId) -or -not $levelById.ContainsKey($toId)) {
        throw "Community transition does not resolve to the levels.arc catalog: $($candidate.recordId)"
    }
    $from = $levelById[$fromId]
    $to = $levelById[$toId]
    if ([string]$from.currentLevelCrc -ne [string]$candidate.fromCrc -or
        [string]$to.currentLevelCrc -ne [string]$candidate.toCrc) {
        throw "Community transition CRC mismatch: $($candidate.recordId)"
    }
    if ([string]$from.pcDisplayName -ne [string]$candidate.fromPcName -or
        [string]$to.pcDisplayName -ne [string]$candidate.toPcName) {
        throw "Community transition PC display name mismatch: $($candidate.recordId)"
    }
    $routes.Add([ordered]@{
        recordId = [string]$candidate.recordId
        sourceCollection = 'archived-community-transition-candidates'
        fromEndpointId = $fromId
        fromEndpointType = 'level'
        fromNameResolution = 'exact-currentlevel-crc'
        fromLevelId = $fromId
        fromCurrentLevelCrc = [string]$candidate.fromCrc
        fromEndpointName = $from.pcDisplayName
        toEndpointId = $toId
        toEndpointType = 'level'
        toNameResolution = 'exact-currentlevel-crc'
        toLevelId = $toId
        toCurrentLevelCrc = [string]$candidate.toCrc
        toEndpointName = $to.pcDisplayName
        directionality = [string]$candidate.direction
        sourceRequirements = $candidate.sourceRequirements
        verification = 'community-candidate-only'
        traversalEligible = $false
        evidence = 'Archived PC mod transition data crosswalked to local PC CurrentLevel CRCs; not verified as runtime PC behavior.'
        sourceRecord = $candidate
        sourceCandidateRecord = $candidate
    })
}

$verifiedRecordIds = @{}
foreach ($verification in @($runtimeLedger.routeVerifications)) {
    $recordId = [string]$verification.recordId
    if ([string]::IsNullOrWhiteSpace($recordId) -or $verifiedRecordIds.ContainsKey($recordId)) {
        throw "Runtime verification record has a missing or duplicate route recordId: $recordId"
    }
    $verifiedRecordIds[$recordId] = $true

    foreach ($hashField in @('executableSha256', 'captureSha256')) {
        if ([string]$verification.$hashField -notmatch '^[A-Fa-f0-9]{64}$') {
            throw "Runtime verification $recordId has an invalid $hashField."
        }
    }
    foreach ($crcField in @('fromCurrentLevelCrc', 'toCurrentLevelCrc')) {
        if ([string]$verification.$crcField -notmatch '^0x[A-Fa-f0-9]{8}$') {
            throw "Runtime verification $recordId has an invalid $crcField."
        }
    }
    $observedAtUtc = [DateTimeOffset]::MinValue
    if (-not [DateTimeOffset]::TryParse([string]$verification.observedAtUtc, [Globalization.CultureInfo]::InvariantCulture, [Globalization.DateTimeStyles]::RoundtripKind, [ref]$observedAtUtc)) {
        throw "Runtime verification $recordId has an invalid observedAtUtc timestamp."
    }
    foreach ($textField in @('transitionTrigger', 'captureReference')) {
        if ([string]::IsNullOrWhiteSpace([string]$verification.$textField)) {
            throw "Runtime verification $recordId is missing $textField."
        }
    }

    $matchingRoutes = @($routes | Where-Object { $_.recordId -eq $recordId })
    if ($matchingRoutes.Count -ne 1) {
        throw "Runtime verification must match exactly one generated route assertion: $recordId"
    }
    $route = $matchingRoutes[0]
    $fromCrc = ([string]$verification.fromCurrentLevelCrc).ToUpperInvariant()
    $toCrc = ([string]$verification.toCurrentLevelCrc).ToUpperInvariant()
    if ($route.fromEndpointType -ne 'level' -or $route.toEndpointType -ne 'level' -or
        [string]$route.fromCurrentLevelCrc -ne $fromCrc -or [string]$route.toCurrentLevelCrc -ne $toCrc) {
        throw "Runtime verification endpoint CRCs do not match route assertion $recordId."
    }
    if ($route.directionality -ne 'directed') {
        throw "Runtime verification requires an explicitly directed route assertion: $recordId"
    }

    $route['verification'] = 'pc-runtime-verified'
    $route['traversalEligible'] = $true
    $route['runtimeVerification'] = [ordered]@{
        executableSha256 = ([string]$verification.executableSha256).ToLowerInvariant()
        captureSha256 = ([string]$verification.captureSha256).ToLowerInvariant()
        observedAtUtc = $observedAtUtc.ToUniversalTime().ToString('O')
        fromObservedCrc = $fromCrc
        toObservedCrc = $toCrc
        transitionTrigger = [string]$verification.transitionTrigger
        captureReference = [string]$verification.captureReference
    }
}

$sourceMap = [ordered]@{}
function Add-SourceFile([string]$RelativePath, [string]$Use) {
    $path = Resolve-RepoPath $RelativePath
    $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($sourceMap.Contains($RelativePath)) {
        if ($sourceMap[$RelativePath].sha256 -ne $hash) { throw "Source changed while generating world model: $RelativePath" }
        return
    }
    $sourceMap[$RelativePath] = [ordered]@{ path = $RelativePath; sha256 = $hash; use = $Use }
}
Add-SourceFile 'docs/PC-LEVEL-LIST.md' 'Archive entry inventory and exact PC CurrentLevel CRC/name crosswalk.'
Add-SourceFile 'src/Gizmo86.Desktop/ViewModels/PcLevelNames.cs' 'Runtime PC level display-name table.'
Add-SourceFile 'docs/PC-LEVEL-CONNECTIONS.csv' 'Installed PC QuickData map-pair assertions.'
Add-SourceFile 'docs/PC-LEVEL-CONNECTIONS-USER-REPORTED.csv' 'User-provided level connections and direction refinements.'
Add-SourceFile 'docs/data/pc-randomizer-route-candidates.json' 'Normalized local PC map and user route candidate records.'
Add-SourceFile 'docs/data/pc-community-transition-candidates.json' 'Archived community transition candidates and unmodified access requirements.'
Add-SourceFile 'docs/data/pc-randomizer-runtime-verifications.json' 'Manually reviewed, fingerprinted PC runtime transition evidence ledger.'
foreach ($source in @($community.sourceFiles)) {
    if (-not $sourceMap.Contains([string]$source.path)) {
        $sourceMap[[string]$source.path] = [ordered]@{
            path = [string]$source.path
            sha256 = ([string]$source.sha256).ToLowerInvariant()
            use = [string]$source.use
        }
    }
}

$orderedLevels = @($levelById.Values | Sort-Object archiveOrder)
$archiveMapCount = @($routes | Where-Object sourceCollection -eq 'installed-pc-map-pairs').Count
$userCount = @($routes | Where-Object sourceCollection -eq 'user-reported-route-assertions').Count
$communityCount = @($routes | Where-Object sourceCollection -eq 'archived-community-transition-candidates').Count
$runtimeEligibleCount = @($routes | Where-Object traversalEligible -eq $true).Count
$document = [ordered]@{
    schemaVersion = 2
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    platform = 'PC'
    useStatus = 'research-candidate-only'
    credit = 'Installed PC archive records and user-reported connections are kept separate from the archived DaveUltra/ptle community transition candidates. The archived source credits Avasam and creepy koala (@wossnameGitHub); no community route or condition is asserted as verified PC behavior.'
    sourceUrls = @($community.sourceUrls)
    totals = [ordered]@{
        levels = $orderedLevels.Count
        pcNamedLevels = @($orderedLevels | Where-Object nameResolution -eq 'exact-currentlevel-crc').Count
        routeAssertions = $routes.Count
        installedPcMapPairs = $archiveMapCount
        userReportedAssertions = $userCount
        archivedCommunityTransitions = $communityCount
        runtimeEligibleRoutes = $runtimeEligibleCount
    }
    sourceFiles = @($sourceMap.Values)
    levels = $orderedLevels
    routeAssertions = @($routes)
}

$parent = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}
$temporaryPath = "$OutputPath.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    $json = $document | ConvertTo-Json -Depth 20
    [System.IO.File]::WriteAllText($temporaryPath, $json, [System.Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $temporaryPath -Destination $OutputPath -Force
}
finally {
    if (Test-Path -LiteralPath $temporaryPath) {
        Remove-Item -LiteralPath $temporaryPath -Force
    }
}

Write-Output "Wrote $OutputPath"
Write-Output "Levels: $($document.totals.levels); PC names: $($document.totals.pcNamedLevels)"
Write-Output "Route assertions: $($document.totals.routeAssertions) (PC map $archiveMapCount, user $userCount, community $communityCount); runtime-eligible: $runtimeEligibleCount"
