[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LookupPath,
    [Parameter(Mandatory)][string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$lookupFile = (Resolve-Path -LiteralPath $LookupPath).Path
$lookupSha256 = (Get-FileHash -LiteralPath $lookupFile -Algorithm SHA256).Hash.ToLowerInvariant()
$lookup = Get-Content -LiteralPath $lookupFile -Raw | ConvertFrom-Json
if ([int]$lookup.schemaVersion -lt 19) {
    throw "Lookup schema 19 or newer is required for model skin-palette offsets. Found schema $($lookup.schemaVersion)."
}

$modelsArchive = @($lookup.archives | Where-Object name -eq 'models.arc') | Select-Object -First 1
$rigsArchive = @($lookup.archives | Where-Object name -eq 'characte.arc') | Select-Object -First 1
if ($null -eq $modelsArchive -or $null -eq $rigsArchive) {
    throw 'Lookup must fingerprint both models.arc and characte.arc.'
}

$rigGroups = @{}
foreach ($group in @($lookup.rigCatalog | Group-Object -Property name)) {
    if ($group.Count -eq 1) { $rigGroups[$group.Name] = $group.Group[0] }
}

$rows = [System.Collections.Generic.List[object]]::new()
$modelCount = 0
$skinnedPartCount = 0
$expectedSlotCount = 0

foreach ($model in @($lookup.models | Where-Object { [int]$_.skinnedPartCount -gt 0 } |
        Sort-Object -Property name)) {
    $modelCount++
    $association = $model.rigAssociation
    $associationStatus = if ($null -eq $association) { 'AssociationUnavailable' } else { [string]$association.status }
    $associationKind = if ($null -ne $association -and $null -ne $association.kind) { [string]$association.kind } else { '' }
    $resolutionMethod = if ($null -ne $association -and $null -ne $association.resolutionMethod) { [string]$association.resolutionMethod } else { '' }
    $rigName = if ($null -ne $association -and $null -ne $association.rigName) { [string]$association.rigName } else { '' }
    $paletteOffset = if ($null -ne $association -and $null -ne $association.skinPaletteOffset) { [int]$association.skinPaletteOffset } else { 0 }
    $rig = if ($rigName -and $rigGroups.ContainsKey($rigName)) { $rigGroups[$rigName] } else { $null }
    $boneByIndex = @{}
    if ($null -ne $rig) {
        foreach ($bone in @($rig.bones)) {
            $key = [string][int]$bone.index
            if (-not $boneByIndex.ContainsKey($key)) { $boneByIndex[$key] = $bone }
            else { $boneByIndex.Remove($key) }
        }
    }

    $parts = @($model.skinPalettes)
    if ($parts.Count -ne [int]$model.skinnedPartCount) {
        throw "Model '$($model.name)' has $($model.skinnedPartCount) skinned parts but $($parts.Count) palette records."
    }
    $skinnedPartCount += $parts.Count

    foreach ($part in $parts | Sort-Object -Property partIndex) {
        $palette = @($part.paletteSlots)
        $referenced = [System.Collections.Generic.HashSet[int]]::new()
        foreach ($index in @($part.referencedBoneIndices)) { [void]$referenced.Add([int]$index) }
        $paletteReferences = [System.Collections.Generic.HashSet[int]]::new()
        foreach ($index in $palette) {
            if ([int]$index -ge 0) { [void]$paletteReferences.Add([int]$index) }
        }
        if (-not $paletteReferences.SetEquals($referenced)) {
            throw "Model '$($model.name)' part $($part.partIndex) palette slots disagree with its distinct referenced indices."
        }
        $expectedSlotCount += $palette.Count

        for ($slot = 0; $slot -lt $palette.Count; $slot++) {
            $modelBoneIndex = [int]$palette[$slot]
            $rigBoneIndex = if ($modelBoneIndex -ge 0) { $modelBoneIndex + $paletteOffset } else { $null }
            $mappedBone = if ($null -ne $rigBoneIndex -and $null -ne $rig -and $boneByIndex.ContainsKey([string]$rigBoneIndex)) {
                $boneByIndex[[string]$rigBoneIndex]
            } else { $null }
            $parentIndex = if ($null -ne $mappedBone) { [int]$mappedBone.parentIndex } else { $null }
            $parentBone = if ($null -ne $parentIndex -and $parentIndex -ge 0 -and $boneByIndex.ContainsKey([string]$parentIndex)) {
                $boneByIndex[[string]$parentIndex]
            } else { $null }

            $mappingStatus = if ($modelBoneIndex -lt 0) {
                'empty-model-palette-slot'
            } elseif ($associationStatus -eq 'Ambiguous') {
                'ambiguous-model-rig'
            } elseif ($null -eq $rig) {
                'unresolved-model-rig'
            } elseif ($null -eq $mappedBone) {
                'mapped-rig-bone-missing'
            } else {
                'mapped'
            }

            $rows.Add([pscustomobject][ordered]@{
                ModelEntry = [string]$model.name
                PartIndex = [int]$part.partIndex
                VertexCount = [int]$part.vertexCount
                WeightEncoding = [string]$part.weightEncoding
                WeightByteCount = [int]$part.weightByteCount
                PaletteSlot = $slot
                ModelPaletteBoneIndex = $modelBoneIndex
                ReferencedBySkinWeights = $modelBoneIndex -ge 0 -and $referenced.Contains($modelBoneIndex)
                SkinPaletteOffset = $paletteOffset
                RigName = $rigName
                RigBoneIndex = $rigBoneIndex
                RigBoneName = if ($null -ne $mappedBone) { [string]$mappedBone.name } else { '' }
                RigParentIndex = $parentIndex
                RigParentName = if ($null -ne $parentBone) { [string]$parentBone.name } else { '' }
                MappingStatus = $mappingStatus
                AssociationStatus = $associationStatus
                AssociationKind = $associationKind
                ResolutionMethod = $resolutionMethod
                LookupSha256 = $lookupSha256
                ModelsArcSha256 = [string]$modelsArchive.sha256
                CharacterArcSha256 = [string]$rigsArchive.sha256
            })
        }
    }
}

$outputFullPath = [IO.Path]::GetFullPath($OutputPath)
$outputDirectory = [IO.Path]::GetDirectoryName($outputFullPath)
if ([string]::IsNullOrWhiteSpace($outputDirectory)) { throw 'Output path must include a directory.' }
[IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
$csv = @($rows | ConvertTo-Csv -NoTypeInformation) -join "`n"
[IO.File]::WriteAllText($outputFullPath, $csv + "`n", [Text.UTF8Encoding]::new($false))
$csvSha256 = (Get-FileHash -LiteralPath $outputFullPath -Algorithm SHA256).Hash.ToLowerInvariant()
$manifestPath = [IO.Path]::ChangeExtension($outputFullPath, '.manifest.json')
$manifest = [ordered]@{
    schemaVersion = 1
    generatedAtUtc = [DateTime]::UtcNow.ToString('O')
    sourceLookupPath = [IO.Path]::GetFullPath($lookupFile)
    sourceLookupSha256 = $lookupSha256
    modelsArcSha256 = [string]$modelsArchive.sha256
    characterArcSha256 = [string]$rigsArchive.sha256
    modelCount = $modelCount
    skinnedPartCount = $skinnedPartCount
    paletteSlotRowCount = $rows.Count
    mappedRowCount = @($rows | Where-Object MappingStatus -eq 'mapped').Count
    unresolvedRowCount = @($rows | Where-Object MappingStatus -eq 'unresolved-model-rig').Count
    ambiguousRowCount = @($rows | Where-Object MappingStatus -eq 'ambiguous-model-rig').Count
    emptyPaletteSlotCount = @($rows | Where-Object MappingStatus -eq 'empty-model-palette-slot').Count
    csvPath = [IO.Path]::GetFullPath($outputFullPath)
    csvSha256 = $csvSha256
}
[IO.File]::WriteAllText($manifestPath,
    ($manifest | ConvertTo-Json -Depth 8) + "`n", [Text.UTF8Encoding]::new($false))

Write-Output "Models: $modelCount; skinned parts: $skinnedPartCount; palette-slot rows: $expectedSlotCount"
Write-Output "Mapping states: $((@($rows | Group-Object MappingStatus | Sort-Object Name | ForEach-Object { "$($_.Name)=$($_.Count)" }) -join ', '))"
Write-Output "CSV: $outputFullPath"
Write-Output "Manifest: $manifestPath"
