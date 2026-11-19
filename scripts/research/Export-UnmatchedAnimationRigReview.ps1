[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$LookupPath,
    [Parameter(Mandatory = $true)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$LookupPath = [IO.Path]::GetFullPath($LookupPath)
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
if (-not (Test-Path -LiteralPath $LookupPath -PathType Leaf)) {
    throw "Lookup not found: $LookupPath"
}
$lookup = Get-Content -LiteralPath $LookupPath -Raw | ConvertFrom-Json
if ($lookup.schemaVersion -lt 17 -or $null -eq $lookup.rigCatalog) {
    throw 'Use a schema-17-or-newer lookup with the complete rig catalog.'
}

$rigs = @($lookup.rigCatalog)
$allAnimations = @($lookup.animations)
$lookupSha256 = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
$lookupRelativePath = if ($LookupPath.StartsWith($repoRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
    $LookupPath.Substring($repoRoot.TrimEnd('\').Length + 1).Replace('\', '/')
} else {
    $LookupPath
}
$rows = foreach ($clip in @($lookup.animations | Where-Object { $_.rigAssociation.status -eq 'unmatched' } | Sort-Object name)) {
    $channelCount = $clip.boneChannelCount
    $sameCountRigs = if ($null -eq $channelCount) { @() } else {
        @($rigs | Where-Object { $_.boneCount -eq $channelCount } | Sort-Object name)
    }
    $sceneMatch = [regex]::Match($clip.name, '(?i)(?:^|_)scene_?(\d+)_')
    $scenePeers = if ($sceneMatch.Success) {
        @($allAnimations | Where-Object {
            if ($_.name -eq $clip.name -or -not $_.rigAssociation.rigName) { return $false }
            $peerScene = [regex]::Match($_.name, '(?i)(?:^|_)scene_?(\d+)_')
            $peerScene.Success -and $peerScene.Groups[1].Value -eq $sceneMatch.Groups[1].Value
        } | Sort-Object name)
    } else { @() }
    $sceneKey = if ($sceneMatch.Success) { "scene_$($sceneMatch.Groups[1].Value)" } else { $null }
    [pscustomobject][ordered]@{
        AnimationName = $clip.name
        BoneChannelCount = $channelCount
        DurationCandidateSeconds = $clip.durationCandidateSeconds
        EventCount = $clip.eventCount
        SameChannelRigCount = $sameCountRigs.Count
        SameChannelRigNames = ($sameCountRigs.name -join '; ')
        SceneKey = $sceneKey
        ResolvedScenePeerCount = $scenePeers.Count
        ResolvedScenePeerNames = ($scenePeers.name -join '; ')
        ResolvedScenePeerRigPairs = (($scenePeers | ForEach-Object {
            "{0}:{1}" -f $_.name, $_.rigAssociation.rigName
        }) -join '; ')
        EvidenceLimit = 'Same-channel rigs and resolved scene peers are context only; no rig association is inferred by this report.'
    }
}

$parent = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($parent)) {
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
}
$csv = @($rows | ConvertTo-Csv -NoTypeInformation)
[IO.File]::WriteAllLines($OutputPath, $csv, [Text.UTF8Encoding]::new($false))
$manifestPath = Join-Path (Split-Path -Parent $OutputPath) 'unmatched-animation-rig-review-manifest.json'
$manifest = [ordered]@{
    schemaVersion = 1
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    platform = 'PC'
    sourceLookup = $lookupRelativePath
    sourceLookupSha256 = $lookupSha256
    sourceArchives = @($lookup.archives | ForEach-Object {
        [ordered]@{ name = $_.name; size = $_.size; sha256 = ([string]$_.sha256).ToLowerInvariant() }
    })
    unmatchedClipCount = $rows.Count
    sameChannelRigsAreCandidatesOnly = $true
    resolvedScenePeersAreContextOnly = $true
    reportAssignsRigAssociations = $false
    evidenceLimit = 'Same-channel matches and resolved scene peers are context only; the report does not assign animation rigs.'
    csv = 'unmatched-animation-rig-review.csv'
}
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 6) + "`r`n", [Text.UTF8Encoding]::new($false))
Write-Output "Wrote $OutputPath"
Write-Output "Wrote $manifestPath"
Write-Output "Unmatched clips: $($rows.Count)"
$channelGroups = @($rows | Group-Object -Property BoneChannelCount | Sort-Object {
    if ([string]::IsNullOrWhiteSpace($_.Name)) { [int]::MaxValue } else { [int]$_.Name }
})
foreach ($channelGroup in $channelGroups) {
    if ([string]::IsNullOrWhiteSpace($channelGroup.Name)) {
        Write-Output ("  channels unknown: {0} clip; 0 same-count rigs" -f $channelGroup.Count)
        continue
    }
    $count = [int]$channelGroup.Name
    $candidateCount = @($rigs | Where-Object { $_.boneCount -eq $count }).Count
    Write-Output ("  channels {0}: {1} clips; {2} same-count rigs" -f $count, $channelGroup.Count, $candidateCount)
}
