param(
    [string]$LookupPath = '',
    [string]$WorldModelPath = '',
    [string]$OutputPath = ''
)

$ErrorActionPreference = 'Stop'
$repositoryRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($LookupPath)) {
    $LookupPath = Join-Path $repositoryRoot 'artifacts\research\game-asset-lookup-20261119\asset-function-lookup.json'
}
if ([string]::IsNullOrWhiteSpace($WorldModelPath)) {
    $WorldModelPath = Join-Path $repositoryRoot 'docs\data\pc-randomizer-world-model.json'
}
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repositoryRoot 'docs\data\pc-load-script-candidates.json'
}

$LookupPath = [IO.Path]::GetFullPath($LookupPath)
$WorldModelPath = [IO.Path]::GetFullPath($WorldModelPath)
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
if (-not (Test-Path -LiteralPath $LookupPath -PathType Leaf)) {
    throw "Lookup JSON was not found: $LookupPath"
}
if (-not (Test-Path -LiteralPath $WorldModelPath -PathType Leaf)) {
    throw "PC world model was not found: $WorldModelPath"
}

$lookup = Get-Content -LiteralPath $LookupPath -Raw | ConvertFrom-Json
$worldModel = Get-Content -LiteralPath $WorldModelPath -Raw | ConvertFrom-Json
$repositoryPrefix = $repositoryRoot.TrimEnd([IO.Path]::DirectorySeparatorChar) + [IO.Path]::DirectorySeparatorChar
$lookupDisplayPath = if ($LookupPath.StartsWith($repositoryPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    $LookupPath.Substring($repositoryPrefix.Length).Replace('\', '/')
} else { $LookupPath }
$worldModelDisplayPath = if ($WorldModelPath.StartsWith($repositoryPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    $WorldModelPath.Substring($repositoryPrefix.Length).Replace('\', '/')
} else { $WorldModelPath }
$levelNamesByCrc = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($level in $worldModel.levels) {
    if (-not [string]::IsNullOrWhiteSpace($level.currentLevelCrc) -and
        -not [string]::IsNullOrWhiteSpace($level.pcDisplayName)) {
        $levelNamesByCrc[$level.currentLevelCrc] = $level.pcDisplayName
    }
}
$sourceLevelCandidates = @($worldModel.levels |
    Where-Object { -not [string]::IsNullOrWhiteSpace($_.levelId) } |
    Sort-Object { $_.levelId.Length } -Descending)

$callPattern = [regex]'^\s*(?<index>\d{4})\s+@0x(?<offset>[0-9A-F]{8})\s+call (?<function>LoadLevel|GetMarkerPos)\('
$argumentPattern = [regex]'static inputs: arg1 \(resource\) = 0x(?<crc>[0-9A-F]{8})'
$candidates = [Collections.Generic.List[object]]::new()
$loadInputCount = 0
$markerCallCount = 0
$markerInputCount = 0
$pairCount = 0
$catalogDestinationCount = 0
$unknownDestinationCount = 0
$multipleCallEntryCount = 0

foreach ($script in $lookup.scripts) {
    $calls = [Collections.Generic.List[object]]::new()
    foreach ($line in ($script.disassembly -split "`r?`n")) {
        $match = $callPattern.Match($line)
        if (-not $match.Success) { continue }

        $argument = $argumentPattern.Match($line)
        $resourceCrc = if ($argument.Success) { '0x' + $argument.Groups['crc'].Value } else { $null }
        $calls.Add([pscustomobject]@{
            Function = $match.Groups['function'].Value
            InstructionIndex = [int]$match.Groups['index'].Value
            InstructionOffset = '0x' + $match.Groups['offset'].Value
            ResourceCrc = $resourceCrc
            InputResolution = if ($argument.Success) { 'static-typed-stack-input' } else { 'unresolved' }
        })
    }

    $loadCalls = @($calls | Where-Object Function -eq 'LoadLevel')
    if ($loadCalls.Count -eq 0) { continue }
    $markerCalls = @($calls | Where-Object Function -eq 'GetMarkerPos')
    $sourceLevel = $null
    foreach ($candidateLevel in $sourceLevelCandidates) {
        if ($script.name.Length -gt $candidateLevel.levelId.Length -and
            $script.name.StartsWith($candidateLevel.levelId, [StringComparison]::OrdinalIgnoreCase) -and
            $script.name[$candidateLevel.levelId.Length] -in @('-', '_')) {
            $sourceLevel = $candidateLevel
            break
        }
    }
    $markerCallCount += $markerCalls.Count
    $markerInputCount += @($markerCalls | Where-Object ResourceCrc).Count
    if ($loadCalls.Count -gt 1 -or $markerCalls.Count -gt 1) { $multipleCallEntryCount++ }

    foreach ($loadCall in $loadCalls) {
        if ($loadCall.ResourceCrc) {
            $loadInputCount++
            if ($levelNamesByCrc.ContainsKey($loadCall.ResourceCrc)) { $catalogDestinationCount++ }
            else { $unknownDestinationCount++ }
        }

        $singleMarker = $markerCalls.Count -eq 1
        $marker = if ($singleMarker) { $markerCalls[0] } else { $null }
        $pairStatus = if ($loadCalls.Count -gt 1 -or $markerCalls.Count -gt 1) {
            'multiple-call-sites-review-before-pairing'
        } elseif (-not $marker) {
            'no-GetMarkerPos-call-in-script'
        } elseif (-not $loadCall.ResourceCrc) {
            'destination-input-unresolved'
        } elseif (-not $marker.ResourceCrc) {
            'marker-input-unresolved'
        } else {
            'static-pair-candidate-runtime-unverified'
        }
        if ($pairStatus -eq 'static-pair-candidate-runtime-unverified') { $pairCount++ }

        $scriptCrc = '0x{0:X8}' -f [uint32]$script.storedCrc
        $destinationName = if ($loadCall.ResourceCrc -and $levelNamesByCrc.ContainsKey($loadCall.ResourceCrc)) {
            $levelNamesByCrc[$loadCall.ResourceCrc]
        } else { $null }
        $markerName = if ($marker -and $marker.ResourceCrc -and $levelNamesByCrc.ContainsKey($marker.ResourceCrc)) {
            $levelNamesByCrc[$marker.ResourceCrc]
        } else { $null }

        $candidates.Add([pscustomobject]@{
            recordId = ('script-{0}-load-{1}' -f $scriptCrc.Substring(2), $loadCall.InstructionOffset.Substring(2))
            scriptName = $script.name
            scriptStoredCrc = $scriptCrc
            sourceLevelIdFromScriptName = if ($sourceLevel) { $sourceLevel.levelId } else { $null }
            sourceLevelNameFromScriptName = if ($sourceLevel) { $sourceLevel.pcDisplayName } else { $null }
            sourceLevelResolution = if ($sourceLevel) { 'script-name-prefix-candidate-only' } else { 'unresolved' }
            loadLevelInstructionOffset = $loadCall.InstructionOffset
            destinationResourceCrc = $loadCall.ResourceCrc
            destinationLevelName = $destinationName
            getMarkerPosCalls = @($markerCalls | ForEach-Object {
                [pscustomobject]@{
                    instructionOffset = $_.InstructionOffset
                    resourceCrc = $_.ResourceCrc
                    levelNameIfCrcMatchesLevelCatalog = if ($_.ResourceCrc -and $levelNamesByCrc.ContainsKey($_.ResourceCrc)) {
                        $levelNamesByCrc[$_.ResourceCrc]
                    } else { $null }
                    inputResolution = $_.InputResolution
                }
            })
            singleMarkerResourceCrc = if ($marker) { $marker.ResourceCrc } else { $null }
            singleMarkerLevelNameIfCrcMatchesLevelCatalog = $markerName
            pairAssessment = $pairStatus
            runtimeVerified = $false
            traversalEligible = $false
            evidence = 'PC scripts.arc disassembly; typed stack walk resolves the call input only when the same value is known on every decoded reachable path. It does not execute branch conditions or prove a runtime transition.'
        })
    }
}

$scriptArchive = $lookup.archives | Where-Object name -eq 'scripts.arc' | Select-Object -First 1
$document = [ordered]@{
    format = 'gizmo86-pc-load-script-candidates'
    schemaVersion = 1
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    platform = 'PC'
    useStatus = 'Static call-input candidates only; no route or manual load is runtime verified.'
    source = [ordered]@{
        lookupPath = $lookupDisplayPath
        lookupSha256 = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToUpperInvariant()
        scriptsArchiveSha256 = $scriptArchive.sha256.ToUpperInvariant()
        worldModelPath = $worldModelDisplayPath
        worldModelSha256 = (Get-FileHash -LiteralPath $WorldModelPath -Algorithm SHA256).Hash.ToUpperInvariant()
        functionTableProvenance = 'See docs/formats/scripts.md; community function names are metadata, not a game invocation API.'
    }
    totals = [ordered]@{
        scriptEntriesInLookup = $lookup.scripts.Count
        loadLevelCallSites = $candidates.Count
        loadInputsResolvedByTypedStaticStackWalk = $loadInputCount
        resolvedDestinationsMatchingPcLevelCatalog = $catalogDestinationCount
        resolvedDestinationsWithoutPcLevelCatalogName = $unknownDestinationCount
        getMarkerPosCallSites = $markerCallCount
        getMarkerPosInputsResolvedByTypedStaticStackWalk = $markerInputCount
        singleLoadSingleMarkerStaticPairCandidates = $pairCount
        scriptEntriesWithMultipleLoadOrMarkerCallSites = $multipleCallEntryCount
        runtimeVerifiedRoutes = 0
        traversalEligibleRoutes = 0
    }
    candidates = @($candidates | Sort-Object scriptName, loadLevelInstructionOffset)
}

$parent = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $parent -PathType Container)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}
Set-Content -LiteralPath $OutputPath -Value ($document | ConvertTo-Json -Depth 12) -Encoding utf8
Write-Output "Wrote static PC LoadLevel/GetMarkerPos candidates: $OutputPath"
Write-Output "Load calls: $($document.totals.loadLevelCallSites); resolved targets: $loadInputCount; single-load/single-marker pairs: $pairCount; runtime-verified routes: 0."
