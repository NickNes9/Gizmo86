[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string] $LevelsDirectory,

    [Parameter(Mandatory = $true)]
    [string] $OutputPath
)

$ErrorActionPreference = 'Stop'

if (-not (Test-Path -LiteralPath $LevelsDirectory -PathType Container)) {
    throw "Levels directory not found: $LevelsDirectory"
}
if (Test-Path -LiteralPath $OutputPath) {
    throw "Refusing to overwrite existing report: $OutputPath"
}

function Read-UInt32LE([byte[]] $Bytes, [int] $Offset) {
    return [BitConverter]::ToUInt32($Bytes, $Offset)
}

$files = @(Get-ChildItem -LiteralPath $LevelsDirectory -File | Sort-Object Name)
if ($files.Count -eq 0) { throw "No level payload files found in $LevelsDirectory" }

$levelResults = [Collections.Generic.List[object]]::new()
$totals = [ordered]@{
    array0Records = [long]0
    countEqualsPlaneLevels = 0
    packedWord0ShiftedInsidePlaneRange = [long]0
    word1InsideArray0Range = [long]0
    word2InsideArray0Range = [long]0
    word2AllOnesSentinel = [long]0
    word2OtherValues = [long]0
    word0LowBitSet = [long]0
    word1PermutationLevels = 0
}
$processed = 0

foreach ($file in $files) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    $matches = [Collections.Generic.List[object]]::new()

    for ($marker = 4; $marker -le $bytes.Length - 0x34; $marker++) {
        if ($bytes[$marker] -ne 0x4A -or $bytes[$marker + 1] -ne 0x42 -or
            $bytes[$marker + 2] -ne 0x53 -or $bytes[$marker + 3] -ne 0x50) {
            continue
        }

        $blockLength = [uint64](Read-UInt32LE $bytes ($marker - 4))
        $count0 = [uint64](Read-UInt32LE $bytes ($marker + 0x04))
        $count1 = [uint64](Read-UInt32LE $bytes ($marker + 0x10))
        $planeCount = [uint64](Read-UInt32LE $bytes ($marker + 0x0C))
        $polygonCount = [uint64](Read-UInt32LE $bytes ($marker + 0x14))
        $vertexCount = [uint64](Read-UInt32LE $bytes ($marker + 0x18))
        $gapBytes = [uint64](Read-UInt32LE $bytes ($marker + 0x1C))
        $calculatedLength = [uint64]0x34 + $count0 * 12 + $count1 * 12 + $gapBytes +
            $planeCount * 16 + $polygonCount * 20 + $vertexCount * 12

        if ($calculatedLength -eq $blockLength -and
            [uint64]$marker + $blockLength -le [uint64]$bytes.Length -and
            $count0 -le [uint64][int]::MaxValue -and
            $planeCount -le [uint64][int]::MaxValue) {
            $matches.Add([pscustomobject]@{
                Marker = $marker
                BlockLength = $blockLength
                Count0 = [int]$count0
                PlaneCount = [int]$planeCount
            })
        }
    }

    if ($matches.Count -ne 1) {
        throw "$($file.Name): expected one bounded measured JBSP block; found $($matches.Count)."
    }

    $map = $matches[0]
    $uniqueWord1 = [Collections.Generic.HashSet[uint32]]::new()
    $insidePackedPlaneRange = 0
    $word1InRange = 0
    $word2InRange = 0
    $word2Sentinel = 0
    $word2Other = 0
    $lowBitSet = 0
    $arrayOffset = $map.Marker + 0x34

    for ($index = 0; $index -lt $map.Count0; $index++) {
        $recordOffset = $arrayOffset + $index * 12
        $word0 = Read-UInt32LE $bytes $recordOffset
        $word1 = Read-UInt32LE $bytes ($recordOffset + 4)
        $word2 = Read-UInt32LE $bytes ($recordOffset + 8)

        if (($word0 -shr 1) -lt $map.PlaneCount) { $insidePackedPlaneRange++ }
        if (($word0 -band 1) -ne 0) { $lowBitSet++ }
        if ($word1 -lt $map.Count0) { $word1InRange++ }
        [void]$uniqueWord1.Add($word1)
        if ($word2 -lt $map.Count0) {
            $word2InRange++
        } elseif ($word2 -eq [uint32]::MaxValue) {
            $word2Sentinel++
        } else {
            $word2Other++
        }
    }

    $totals.array0Records += $map.Count0
    if ($map.Count0 -eq $map.PlaneCount) { $totals.countEqualsPlaneLevels++ }
    $totals.packedWord0ShiftedInsidePlaneRange += $insidePackedPlaneRange
    $totals.word1InsideArray0Range += $word1InRange
    $totals.word2InsideArray0Range += $word2InRange
    $totals.word2AllOnesSentinel += $word2Sentinel
    $totals.word2OtherValues += $word2Other
    $totals.word0LowBitSet += $lowBitSet
    if ($uniqueWord1.Count -eq $map.Count0) { $totals.word1PermutationLevels++ }

    $levelResults.Add([pscustomobject]@{
        name = $file.Name
        payloadSha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        jbspOffset = $map.Marker
        array0RecordCount = $map.Count0
        planeRecordCount = $map.PlaneCount
        array0CountEqualsPlaneCount = ($map.Count0 -eq $map.PlaneCount)
        word0ShiftedPlaneRangeRecords = $insidePackedPlaneRange
        word1InArray0RangeRecords = $word1InRange
        word1UniqueValueCount = $uniqueWord1.Count
        word2InArray0RangeRecords = $word2InRange
        word2AllOnesSentinelRecords = $word2Sentinel
        word2OtherValueRecords = $word2Other
        word0LowBitSetRecords = $lowBitSet
    })
    $processed++
}

$report = [ordered]@{
    format = 'gizmo86-pc-jbsp-first-array-shape'
    schemaVersion = 1
    generatedAtUtc = [DateTime]::UtcNow.ToString('o')
    sourceDirectory = [IO.Path]::GetFullPath($LevelsDirectory)
    sourceFileCount = $processed
    interpretation = 'Corpus shape only. No fields are assigned semantic names; index-range matches are hypotheses, not proof of node, plane, or child references.'
    totals = $totals
    levels = $levelResults
}

$outputParent = Split-Path -Parent $OutputPath
if (-not (Test-Path -LiteralPath $outputParent -PathType Container)) {
    throw "Output directory not found: $outputParent"
}
$json = $report | ConvertTo-Json -Depth 8
$stream = [IO.File]::Open($OutputPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try {
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.Write($json) } finally { $writer.Dispose() }
} finally {
    if ($stream) { $stream.Dispose() }
}

Write-Output "Levels: $processed"
Write-Output "Array0 records: $($totals.array0Records)"
Write-Output "Array0 count matches plane count: $($totals.countEqualsPlaneLevels)/$processed"
Write-Output "Word0 shifted index fits plane count: $($totals.packedWord0ShiftedInsidePlaneRange)/$($totals.array0Records)"
Write-Output "Word1 fits array0 index range: $($totals.word1InsideArray0Range)/$($totals.array0Records)"
Write-Output "Word2 is in array0 range / all-ones / other: $($totals.word2InsideArray0Range) / $($totals.word2AllOnesSentinel) / $($totals.word2OtherValues)"
Write-Output "Report: $OutputPath"
