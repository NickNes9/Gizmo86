[CmdletBinding()]
param(
    [string]$LookupPath,
    [string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($LookupPath)) {
    $LookupPath = Join-Path $repoRoot 'artifacts\research\game-asset-lookup-20261025-script-resource-keys\asset-function-lookup.json'
}
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot 'docs\data'
}
$LookupPath = [System.IO.Path]::GetFullPath($LookupPath)
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
if (-not (Test-Path -LiteralPath $LookupPath -PathType Leaf)) {
    throw "Asset lookup snapshot not found: $LookupPath"
}

$lookup = Get-Content -Raw -LiteralPath $LookupPath | ConvertFrom-Json
$lookupHash = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$lookupRelativePath = if ($LookupPath.StartsWith($repoRoot.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
    $LookupPath.Substring($repoRoot.TrimEnd('\').Length + 1).Replace('\', '/')
} else {
    $LookupPath
}

function Write-Utf8Csv([string]$Path, [object[]]$Rows) {
    $csv = @($Rows | ConvertTo-Csv -NoTypeInformation) -join "`r`n"
    [System.IO.File]::WriteAllText($Path, $csv + "`r`n", [System.Text.UTF8Encoding]::new($false))
}

if (-not (Test-Path -LiteralPath $OutputDirectory -PathType Container)) {
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
}

$animationRows = foreach ($animation in @($lookup.animations)) {
    $association = $animation.rigAssociation
    [pscustomobject][ordered]@{
        name = [string]$animation.name
        storedCrc = $animation.storedCrc
        sizeBytes = $animation.size
        durationCandidateSeconds = if ($null -eq $animation.durationCandidateSeconds) { $null } else { ([double]$animation.durationCandidateSeconds).ToString('R', [Globalization.CultureInfo]::InvariantCulture) }
        boneChannelCount = $animation.boneChannelCount
        eventCount = $animation.eventCount
        trailingByteCount = $animation.trailingByteCount
        rigAssociationStatus = if ($null -eq $association) { $null } else { [string]$association.status }
        rigName = if ($null -eq $association) { $null } else { $association.rigName }
        rigBoneCount = if ($null -eq $association) { $null } else { $association.rigBoneCount }
        rigCandidates = if ($null -eq $association) { $null } else { (@($association.candidates) -join '; ') }
        resolutionMethod = if ($null -eq $association) { $null } else { $association.resolutionMethod }
        decodeError = $animation.decodeError
        sourceSnapshot = $lookupRelativePath
        sourceSha256 = $lookupHash
    }
}

$cueNamesByAudio = [hashtable]::new([System.StringComparer]::Ordinal)
$unmatchedCueSampleReferences = 0
foreach ($cue in @($lookup.soundCues)) {
    foreach ($sample in @($cue.samples)) {
        $key = ([string]$sample.archive) + '|' + ([string]$sample.name)
        if (-not $cueNamesByAudio.ContainsKey($key)) {
            $cueNamesByAudio[$key] = [System.Collections.Generic.List[string]]::new()
        }
        $cueNamesByAudio[$key].Add([string]$cue.name)
    }
}

$audioKeys = [hashtable]::new([System.StringComparer]::Ordinal)
foreach ($audio in @($lookup.audio)) {
    $audioKeys[([string]$audio.archive) + '|' + ([string]$audio.name)] = $true
}
foreach ($key in $cueNamesByAudio.Keys) {
    if (-not $audioKeys.ContainsKey([string]$key)) { $unmatchedCueSampleReferences++ }
}

$audioRows = foreach ($audio in @($lookup.audio)) {
    $key = ([string]$audio.archive) + '|' + ([string]$audio.name)
    $cueNames = if ($cueNamesByAudio.ContainsKey($key)) { @($cueNamesByAudio[$key] | Sort-Object -Unique) } else { @() }
    [pscustomobject][ordered]@{
        name = [string]$audio.name
        archive = [string]$audio.archive
        storedCrc = $audio.storedCrc
        sizeBytes = $audio.size
        linkedSoundCueCount = @($cueNames).Count
        linkedSoundCues = $cueNames -join '; '
        sourceSnapshot = $lookupRelativePath
        sourceSha256 = $lookupHash
    }
}

$cueRows = foreach ($cue in @($lookup.soundCues)) {
    $samples = @($cue.samples)
    [pscustomobject][ordered]@{
        name = [string]$cue.name
        storedCrc = $cue.storedCrc
        sizeBytes = $cue.size
        sampleCount = $samples.Count
        sampleNames = (@($samples | ForEach-Object { [string]$_.name }) -join '; ')
        sampleArchives = (@($samples | ForEach-Object { [string]$_.archive }) -join '; ')
        decodeError = $cue.decodeError
        sourceSnapshot = $lookupRelativePath
        sourceSha256 = $lookupHash
    }
}

Write-Utf8Csv (Join-Path $OutputDirectory 'animation-index.csv') @($animationRows)
Write-Utf8Csv (Join-Path $OutputDirectory 'audio-resource-index.csv') @($audioRows)
Write-Utf8Csv (Join-Path $OutputDirectory 'sound-cue-index.csv') @($cueRows)

$manifest = [ordered]@{
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    sourceSnapshot = $lookupRelativePath
    sourceSha256 = $lookupHash
    counts = [ordered]@{
        animations = @($animationRows).Count
        audioResources = @($audioRows).Count
        soundCues = @($cueRows).Count
        distinctCueSampleAssetsWithoutExactAudioNameAndArchiveMatch = $unmatchedCueSampleReferences
    }
    files = @('animation-index.csv', 'audio-resource-index.csv', 'sound-cue-index.csv')
}
$manifestJson = $manifest | ConvertTo-Json -Depth 5
[System.IO.File]::WriteAllText((Join-Path $OutputDirectory 'audio-animation-index-manifest.json'), $manifestJson, [System.Text.UTF8Encoding]::new($false))

Write-Output "Animation rows: $($manifest.counts.animations)"
Write-Output "Audio resources: $($manifest.counts.audioResources)"
Write-Output "Sound cues: $($manifest.counts.soundCues)"
Write-Output "Distinct cue sample assets without exact audio-name/archive matches: $unmatchedCueSampleReferences"
Write-Output "Output directory: $OutputDirectory"
