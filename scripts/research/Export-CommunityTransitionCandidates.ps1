[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$transitionPath = Join-Path $repoRoot 'artifacts\workspace-archive\PersonalProjects-20261016\gizmo-runtime-tools\dave-ptle-source\Mods\PTLE_Mods\src\Randomizer\config\Randomizer\transition_infos.json'
$levelListPath = Join-Path $repoRoot 'docs\PC-LEVEL-LIST.md'
$pcNamesPath = Join-Path $repoRoot 'src\Gizmo86.Desktop\ViewModels\PcLevelNames.cs'
$outputPath = Join-Path $repoRoot 'docs\data\pc-community-transition-candidates.json'
$scriptPath = Join-Path $repoRoot 'docs\data\pc-community-transition-candidates.js'
$schemaPath = Join-Path $repoRoot 'docs\schemas\pc-community-transition-candidates.schema.json'

foreach ($path in @($transitionPath, $levelListPath, $pcNamesPath, $schemaPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Required source/schema file not found: $path"
    }
}

$levelByCrc = @{}
$levelTablePattern = '^\|\s*`?(?<id>[^|`]+?)`?\s*\|\s*0x(?<crc>[A-Fa-f0-9]{8})\s*\|\s*(?<name>[^|]+?)\s*\|$'
foreach ($line in Get-Content -LiteralPath $levelListPath) {
    $match = [regex]::Match($line, $levelTablePattern)
    if (-not $match.Success) { continue }
    $crc = $match.Groups['crc'].Value.ToUpperInvariant()
    $levelByCrc[$crc] = [ordered]@{
        levelId = $match.Groups['id'].Value.Trim()
        pcName = $match.Groups['name'].Value.Trim()
    }
}

$runtimeNamesByCrc = @{}
$namePattern = '\[0x(?<crc>[A-Fa-f0-9]{8})\]\s*=\s*"(?<name>[^"]+)"\s*[,;]'
foreach ($match in [regex]::Matches((Get-Content -Raw -LiteralPath $pcNamesPath), $namePattern)) {
    $runtimeNamesByCrc[$match.Groups['crc'].Value.ToUpperInvariant()] = $match.Groups['name'].Value
}

$source = Get-Content -Raw -LiteralPath $transitionPath | ConvertFrom-Json
$sourceAreas = @($source.PSObject.Properties | Where-Object Name -ne '//' | ForEach-Object { $_.Value })
$areas = [System.Collections.Generic.List[object]]::new()
$routes = [System.Collections.Generic.List[object]]::new()
$labelDifferenceCount = 0

function Normalize-Crc([string]$value) {
    $hex = ($value -replace '^0x', '').ToUpperInvariant()
    if ($hex -notmatch '^[0-9A-F]{8}$') { throw "Invalid transition CRC: $value" }
    return "0x$hex"
}

foreach ($area in $sourceAreas) {
    $fromCrc = Normalize-Crc $area.area_id
    $crcKey = $fromCrc.Substring(2)
    if (-not $levelByCrc.ContainsKey($crcKey) -or -not $runtimeNamesByCrc.ContainsKey($crcKey)) {
        throw "Community area $($area.area_name) ($fromCrc) does not resolve to the PC level table."
    }
    $from = $levelByCrc[$crcKey]
    if ($from.pcName -ne $runtimeNamesByCrc[$crcKey]) {
        throw "PC level-list/runtime-name mismatch for $fromCrc."
    }
    if ($from.pcName -ne $area.area_name) { $labelDifferenceCount++ }

    $entranceCrc = Normalize-Crc $area.default_entrance
    $entranceKey = $entranceCrc.Substring(2)
    $entrance = if ($levelByCrc.ContainsKey($entranceKey)) { $levelByCrc[$entranceKey] } else { $null }
    $areas.Add([ordered]@{
        crc = $fromCrc
        levelId = $from.levelId
        pcName = $from.pcName
        sourceName = [string]$area.area_name
        defaultEntranceCrc = $entranceCrc
        defaultEntranceLevelId = if ($null -eq $entrance) { $null } else { $entrance.levelId }
        defaultEntrancePcName = if ($null -eq $entrance) { $null } else { $entrance.pcName }
    })

    $exitIndex = 0
    foreach ($exit in @($area.exits)) {
        $exitIndex++
        $toCrc = Normalize-Crc $exit.area_id
        $toKey = $toCrc.Substring(2)
        if (-not $levelByCrc.ContainsKey($toKey) -or -not $runtimeNamesByCrc.ContainsKey($toKey)) {
            throw "Exit from $($area.area_name) to $($exit.area_name) ($toCrc) does not resolve to the PC level table."
        }
        $to = $levelByCrc[$toKey]
        if ($to.pcName -ne $runtimeNamesByCrc[$toKey]) {
            throw "PC level-list/runtime-name mismatch for $toCrc."
        }
        $routes.Add([ordered]@{
            recordId = ('transition-{0}-{1:D3}' -f $crcKey.ToLowerInvariant(), $exitIndex)
            fromCrc = $fromCrc
            fromLevelId = $from.levelId
            fromPcName = $from.pcName
            fromSourceName = [string]$area.area_name
            toCrc = $toCrc
            toLevelId = $to.levelId
            toPcName = $to.pcName
            toSourceName = [string]$exit.area_name
            direction = 'directed'
            sourceRequirements = $exit.requires
            traversalEligible = $false
        })
    }
}

$sourceRelativePath = 'artifacts/workspace-archive/PersonalProjects-20261016/gizmo-runtime-tools/dave-ptle-source/Mods/PTLE_Mods/src/Randomizer/config/Randomizer/transition_infos.json'
$document = [ordered]@{
    schemaVersion = 1
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    platform = 'PC'
    useStatus = 'community-candidate-only'
    credit = 'The archived DaveUltra/ptle source file is credited in Randomizer/main.cpp to Avasam and creepy koala (@wossnameGitHub). Avasam/ptle-tools is the related community reference supplied for this project. Gizmo generated this CRC/name crosswalk; no community route or condition is verified in PC runtime.'
    sourceUrls = @(
        'https://github.com/DaveUltra/ptle'
        'https://github.com/Avasam/ptle-tools/blob/main/Various%20technical%20notes/transition_infos.json'
    )
    sourceFiles = @(
        [ordered]@{ path = $sourceRelativePath; sha256 = (Get-FileHash -LiteralPath $transitionPath -Algorithm SHA256).Hash.ToLowerInvariant(); use = 'Community area exits, default-entrance identifiers, and unmodified source requirement data.' },
        [ordered]@{ path = 'docs/PC-LEVEL-LIST.md'; sha256 = (Get-FileHash -LiteralPath $levelListPath -Algorithm SHA256).Hash.ToLowerInvariant(); use = 'PC archive-ID and CurrentLevel CRC to human-name crosswalk.' },
        [ordered]@{ path = 'src/Gizmo86.Desktop/ViewModels/PcLevelNames.cs'; sha256 = (Get-FileHash -LiteralPath $pcNamesPath -Algorithm SHA256).Hash.ToLowerInvariant(); use = 'Runtime PC display-name table; cross-checks each matched CRC.' }
    )
    areaCount = $areas.Count
    routeCount = $routes.Count
    matchedPcAreaCount = $areas.Count
    sourceNameDifferenceCount = $labelDifferenceCount
    areas = @($areas)
    routes = @($routes)
}

$dataDirectory = Split-Path -Parent $outputPath
if (-not (Test-Path -LiteralPath $dataDirectory -PathType Container)) {
    New-Item -ItemType Directory -Path $dataDirectory -Force | Out-Null
}
$json = $document | ConvertTo-Json -Depth 24
$jsonTemporary = "$outputPath.$([Guid]::NewGuid().ToString('N')).tmp"
$jsTemporary = "$scriptPath.$([Guid]::NewGuid().ToString('N')).tmp"
try {
    [System.IO.File]::WriteAllText($jsonTemporary, $json, [System.Text.UTF8Encoding]::new($false))
    $browserData = [ordered]@{
        source = 'community-transition-candidate'
        sourceSha256 = $document.sourceFiles[0].sha256
        sourceUrls = @($document.sourceUrls)
        routeCount = $routes.Count
        routes = @($routes)
    }
    $javascript = 'window.GIZMO86_COMMUNITY_TRANSITIONS = ' + ($browserData | ConvertTo-Json -Depth 24 -Compress) + ';'
    [System.IO.File]::WriteAllText($jsTemporary, $javascript, [System.Text.UTF8Encoding]::new($false))
    Move-Item -LiteralPath $jsonTemporary -Destination $outputPath -Force
    Move-Item -LiteralPath $jsTemporary -Destination $scriptPath -Force
}
finally {
    foreach ($temporary in @($jsonTemporary, $jsTemporary)) {
        if (Test-Path -LiteralPath $temporary) { Remove-Item -LiteralPath $temporary -Force }
    }
}

Write-Output "Wrote $outputPath and $scriptPath"
Write-Output ("PC CRC/name matches: {0}/{1}; label differences: {2}; directed community routes: {3} (all remain runtime-ineligible)" -f $areas.Count, $areas.Count, $labelDifferenceCount, $routes.Count)
