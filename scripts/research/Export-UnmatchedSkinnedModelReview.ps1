param(
    [Parameter(Mandatory = $true)]
    [string]$LookupPath,

    [Parameter(Mandatory = $true)]
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$lookupFile = (Resolve-Path -LiteralPath $LookupPath).Path
$lookupHash = (Get-FileHash -LiteralPath $lookupFile -Algorithm SHA256).Hash
$lookup = Get-Content -LiteralPath $lookupFile -Raw | ConvertFrom-Json
$rigs = @($lookup.rigCatalog)
$unresolved = @($lookup.models | Where-Object {
    $_.skinnedPartCount -gt 0 -and $_.rigAssociation -and
    $_.rigAssociation.status -in @('Unmatched', 'Ambiguous')
})

$rows = foreach ($model in $unresolved) {
    $referencedIndices = @(
        $model.skinPalettes |
            ForEach-Object { $_.referencedBoneIndices } |
            Where-Object { $null -ne $_ } |
            Sort-Object -Unique
    )
    $maxIndex = if ($referencedIndices.Count -gt 0) {
        [int](($referencedIndices | Measure-Object -Maximum).Maximum)
    } else {
        $null
    }

    $rangeCompatible = if ($null -ne $maxIndex) {
        @($rigs | Where-Object { $_.boneCount -gt $maxIndex } | ForEach-Object { "$($_.name) [$($_.boneCount)]" })
    } else {
        @()
    }

    $familyPattern = if ($model.name -match 'cent') {
        'cent'
    } elseif ($model.name -match 'monkey|vine|yoyo') {
        'monkey|vine|yoyo'
    } else {
        [regex]::Escape(($model.name -split '[_-]')[0])
    }
    $familyRigObjects = @($rigs | Where-Object { $_.name -match $familyPattern })
    $familyRigs = @($familyRigObjects | ForEach-Object { "$($_.name) [$($_.boneCount)]" })
    $familyRangeCompatible = @($familyRigObjects | Where-Object { $null -ne $maxIndex -and $_.boneCount -gt $maxIndex })

    $evidence = if ($null -eq $maxIndex) {
        'No referenced palette indices were recorded; association cannot be inferred from palette range.'
    } elseif ($rangeCompatible.Count -eq 0) {
        "Highest referenced index is $maxIndex, but no catalog rig has more than $maxIndex bones."
    } else {
        "Palette range fits $($rangeCompatible.Count) catalog rigs; palette range alone is not a unique rig match."
    }

    [pscustomobject]@{
        LookupSchemaVersion = $lookup.schemaVersion
        LookupSha256 = $lookupHash
        ModelName = $model.name
        AssociationStatus = $model.rigAssociation.status
        PartCount = $model.partCount
        SkinnedPartCount = $model.skinnedPartCount
        PalettePartCount = @($model.skinPalettes).Count
        ReferencedBoneIndexCount = $referencedIndices.Count
        HighestReferencedBoneIndex = $maxIndex
        WeightEncodings = (($model.skinPalettes.weightEncoding | Sort-Object -Unique) -join '; ')
        ResolverCandidates = (@($model.rigAssociation.candidates) -join '; ')
        PaletteRangeCompatibleRigs = ($rangeCompatible -join '; ')
        NameFamilyRigs = ($familyRigs -join '; ')
        Evidence = $evidence
        Decision = 'Keep unresolved; do not auto-bind or export a skeleton until the index domain/rig is established.'
    }
}

$outputDirectory = Split-Path -Parent $OutputPath
if ($outputDirectory -and -not (Test-Path -LiteralPath $outputDirectory)) {
    New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null
}
$csv = @($rows | Sort-Object ModelName | ConvertTo-Csv -NoTypeInformation) -join [Environment]::NewLine
[System.IO.File]::WriteAllText((Join-Path (Get-Location) $OutputPath), $csv + [Environment]::NewLine, [System.Text.UTF8Encoding]::new($false))
"Generated $($rows.Count) unresolved skinned-model rows from schema $($lookup.schemaVersion); lookup SHA-256 $lookupHash."
