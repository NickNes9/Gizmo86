[CmdletBinding()]
param(
    [string]$LookupPath,
    [string]$RosterPath,
    [string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($LookupPath)) {
    $LookupPath = Join-Path $repoRoot 'artifacts\research\game-asset-lookup-20261025-script-resource-keys\asset-function-lookup.json'
}
if ([string]::IsNullOrWhiteSpace($RosterPath)) {
    $RosterPath = Join-Path $repoRoot 'docs\RUNTIME-U10-PLAYABLE-CHARACTER-ROSTER.md'
}
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repoRoot 'docs\data\roster-face-rig-inventory.csv'
}
$LookupPath = [System.IO.Path]::GetFullPath($LookupPath)
$RosterPath = [System.IO.Path]::GetFullPath($RosterPath)
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)
foreach ($path in @($LookupPath, $RosterPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required source file not found: $path" }
}

$lookup = Get-Content -Raw -LiteralPath $LookupPath | ConvertFrom-Json
$lookupHash = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$rosterHash = (Get-FileHash -LiteralPath $RosterPath -Algorithm SHA256).Hash.ToLowerInvariant()
$lookupRelativePath = if ($LookupPath.StartsWith($repoRoot.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
    $LookupPath.Substring($repoRoot.TrimEnd('\').Length + 1).Replace('\', '/')
} else { $LookupPath }
$rosterRelativePath = if ($RosterPath.StartsWith($repoRoot.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
    $RosterPath.Substring($repoRoot.TrimEnd('\').Length + 1).Replace('\', '/')
} else { $RosterPath }

$modelPattern = '^\|\s*(?<choice>[^|]+?)\s*\|\s*\x60(?<model>[^\x60]+)\x60\s*\|\s*(?<key>[^|]+?)\s*\|\s*(?<target>[^|]+?)\s*\|\s*(?<state>[^|]+?)\s*\|$'
$choices = [System.Collections.Generic.List[object]]::new()
$insideChoices = $false
foreach ($line in Get-Content -LiteralPath $RosterPath) {
    if ($line -match '^## Runtime choices currently exposed in Gizmo') { $insideChoices = $true; continue }
    if ($insideChoices -and $line -match '^## ') { break }
    if (-not $insideChoices) { continue }
    $match = [regex]::Match($line, $modelPattern)
    if (-not $match.Success) { continue }
    $choices.Add([pscustomobject]@{
        Choice = $match.Groups['choice'].Value.Trim()
        ModelName = $match.Groups['model'].Value.Trim()
        ResourceKey = $match.Groups['key'].Value.Trim()
        IntendedTarget = $match.Groups['target'].Value.Trim()
        RosterState = $match.Groups['state'].Value.Trim()
    })
}
if ($choices.Count -eq 0) { throw 'No model choices were parsed from the runtime roster table.' }

$faceTokenPattern = '(?i)head|neck|jaw|lip|brow|eye|eyelid|face|tongue|earflap|cheek|nostril|tooth|teeth|ear(?=Bone|[_\s]|$)'
$harryModel = @($lookup.models | Where-Object { $_.name -ieq 'harrymodel' } | Select-Object -First 1)
if ($harryModel.Count -ne 1 -or [string]::IsNullOrWhiteSpace([string]$harryModel[0].rigAssociation.rigName)) {
    throw 'Canonical harrymodel rig association was not uniquely resolved by the current lookup.'
}
$harryRigName = [string]$harryModel[0].rigAssociation.rigName
$harryRig = @($lookup.rigCatalog | Where-Object { $_.name -ieq $harryRigName } | Select-Object -First 1)
if ($harryRig.Count -ne 1) { throw "Harry rig was not unique in the lookup: $harryRigName" }
$harryFaceNames = @($harryRig[0].bones | Where-Object { $_.name -match $faceTokenPattern } | ForEach-Object { [string]$_.name })
$harryNameSet = [hashtable]::new([System.StringComparer]::OrdinalIgnoreCase)
foreach ($name in $harryFaceNames) { $harryNameSet[$name] = $true }

$rows = foreach ($choice in $choices) {
    $models = @($lookup.models | Where-Object { $_.name -ieq $choice.ModelName })
    $model = if ($models.Count -eq 1) { $models[0] } else { $null }
    $rigName = if ($null -eq $model) { $null } else { [string]$model.rigAssociation.rigName }
    $rigMatches = @()
    if (-not [string]::IsNullOrWhiteSpace($rigName)) {
        $rigMatches = @($lookup.rigCatalog | Where-Object { $_.name -ieq $rigName })
    }
    $rig = if ($rigMatches.Count -eq 1) { $rigMatches[0] } else { $null }
    $bones = if ($null -ne $rig) { @($rig.bones) } else { @() }
    $headNeckNames = @($bones | Where-Object { $_.name -match '(?i)head|neck' } | ForEach-Object { [string]$_.name })
    $faceNames = @($bones | Where-Object { $_.name -match $faceTokenPattern } | ForEach-Object { [string]$_.name })
    $exactSharedNames = @($faceNames | Where-Object { $harryNameSet.ContainsKey($_) })
    [pscustomobject][ordered]@{
        choice = $choice.Choice
        modelResource = $choice.ModelName
        resourceKey = $choice.ResourceKey
        intendedPlayerTarget = $choice.IntendedTarget
        rosterState = $choice.RosterState
        modelRigAssociationStatus = if ($models.Count -eq 0) { 'model-not-in-current-lookup' } elseif ($models.Count -gt 1) { 'duplicate-model-name-unresolved' } else { [string]$model.rigAssociation.status }
        nativeRig = $rigName
        nativeRigBoneCount = if ($null -ne $rig) { $rig.boneCount } else { $null }
        headAndNeckBoneNames = $headNeckNames -join '; '
        faceNamedBoneNames = $faceNames -join '; '
        exactFaceNameMatchesToHarry = $exactSharedNames -join '; '
        exactFaceNameMatchCount = $exactSharedNames.Count
        lookupSnapshot = $lookupRelativePath
        lookupSha256 = $lookupHash
        rosterSource = $rosterRelativePath
        rosterSha256 = $rosterHash
    }
}

$parent = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $parent -PathType Container)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
$csv = @($rows | ConvertTo-Csv -NoTypeInformation) -join "`r`n"
[System.IO.File]::WriteAllText($OutputPath, $csv + "`r`n", [System.Text.UTF8Encoding]::new($false))
Write-Output "Roster choices: $($choices.Count)"
Write-Output "Rows with a resolved native rig: $(@($rows | Where-Object { -not [string]::IsNullOrWhiteSpace($_.nativeRig) }).Count)"
Write-Output "Output: $OutputPath"
