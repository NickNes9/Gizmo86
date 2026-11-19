[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LookupPath,
    [Parameter(Mandatory)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$lookupFile = (Resolve-Path -LiteralPath $LookupPath).Path
$lookup = Get-Content -LiteralPath $lookupFile -Raw | ConvertFrom-Json
$lookupSha256 = (Get-FileHash -LiteralPath $lookupFile -Algorithm SHA256).Hash.ToLowerInvariant()
$modelArchive = @($lookup.archives | Where-Object name -eq 'models.arc') | Select-Object -First 1
$rigArchive = @($lookup.archives | Where-Object name -eq 'characte.arc') | Select-Object -First 1
if ($null -eq $modelArchive -or $null -eq $rigArchive) {
    throw 'Lookup must fingerprint both models.arc and characte.arc.'
}

$rows = foreach ($model in ($lookup.models | Where-Object { [int]$_.skinnedPartCount -gt 0 } | Sort-Object name)) {
    $referencedIndices = [Collections.Generic.SortedSet[int]]::new()
    foreach ($part in @($model.skinPalettes)) {
        foreach ($index in @($part.referencedBoneIndices)) {
            [void]$referencedIndices.Add([int]$index)
        }
    }

    $association = $model.rigAssociation
    $rigBoneCount = if ($null -ne $association.rigBoneCount) { [int]$association.rigBoneCount } else { $null }
    $paletteOffset = if ($null -ne $association.skinPaletteOffset) { [int]$association.skinPaletteOffset } else { 0 }
    $mappedIndices = @($referencedIndices | ForEach-Object { [int]$_ + $paletteOffset })
    $outOfRange = if ($null -ne $rigBoneCount) {
        @($mappedIndices | Where-Object { $_ -lt 0 -or $_ -ge $rigBoneCount })
    } else {
        @()
    }
    $fit = if ([string]$association.status -eq 'Unmatched') {
        'unresolved'
    } elseif ([string]$association.status -eq 'Ambiguous') {
        'ambiguous'
    } elseif ($outOfRange.Count -gt 0) {
        'out-of-range'
    } elseif ($paletteOffset -ne 0) {
        'in-range-offset'
    } else {
        'in-range'
    }

    [pscustomobject]@{
        ModelEntry = [string]$model.name
        EmbeddedName = [string]$model.embeddedName
        SkinnedPartCount = [int]$model.skinnedPartCount
        DistinctReferencedBoneIndices = $referencedIndices.Count
        MinimumReferencedBoneIndex = if ($referencedIndices.Count -gt 0) { $referencedIndices.Min } else { $null }
        MaximumReferencedBoneIndex = if ($referencedIndices.Count -gt 0) { $referencedIndices.Max } else { $null }
        SkinPaletteOffset = $paletteOffset
        MinimumMappedRigBoneIndex = if ($mappedIndices.Count -gt 0) { ($mappedIndices | Measure-Object -Minimum).Minimum } else { $null }
        MaximumMappedRigBoneIndex = if ($mappedIndices.Count -gt 0) { ($mappedIndices | Measure-Object -Maximum).Maximum } else { $null }
        AssociationStatus = [string]$association.status
        AssociationKind = if ($null -ne $association.kind) { [string]$association.kind } else { '' }
        RigName = if ($null -ne $association.rigName) { [string]$association.rigName } else { '' }
        RigBoneCount = $rigBoneCount
        PaletteFit = $fit
        OutOfRangeMappedIndices = ($outOfRange -join ';')
        CandidateRigNames = (@($association.candidates) -join ';')
        ResolutionMethod = if ($null -ne $association.resolutionMethod) { [string]$association.resolutionMethod } else { '' }
        OpaqueTrailingBytes = [long]$model.trailingByteCount
        LookupSha256 = $lookupSha256
        ModelsArcSha256 = [string]$modelArchive.sha256
        CharacterArcSha256 = [string]$rigArchive.sha256
    }
}

$outputFullPath = [IO.Path]::GetFullPath($OutputPath)
$outputDirectory = [IO.Path]::GetDirectoryName($outputFullPath)
if (-not [IO.Directory]::Exists($outputDirectory)) { [IO.Directory]::CreateDirectory($outputDirectory) | Out-Null }
$rows | Export-Csv -LiteralPath $outputFullPath -NoTypeInformation -Encoding utf8
$rows | Group-Object PaletteFit | Sort-Object Name | ForEach-Object {
    Write-Output ("{0}: {1}" -f $_.Name, $_.Count)
}
Write-Output "Wrote $($rows.Count) crosswalk rows to $outputFullPath"
