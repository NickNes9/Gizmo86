[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$InputPath,

    # Optional new CSV path. Existing files are never overwritten.
    [string]$OutputCsv
)

$ErrorActionPreference = 'Stop'
$resolvedInput = (Resolve-Path -LiteralPath $InputPath).Path
$lines = Get-Content -LiteralPath $resolvedInput
$commits = [System.Collections.Generic.List[object]]::new()
$samples = [System.Collections.Generic.List[object]]::new()
$matricesBySample = @{}

$commitPattern = 'event=world-commit\s+request=(\d+)\s+qpc=(\d+)\s+frequency=(\d+)\s+world=([0-9A-Fa-f]+)'
$samplePattern = 'ghost transform trace: sample=(\d+) qpc=(\d+) frequency=(\d+) frame=([0-9A-Fa-f]+) level=([0-9A-Fa-f]+) actor=([0-9A-Fa-f]+).*?actorPos0320Valid=(\d+) actorPos0320Raw=\(([^)]*)\) actorMatrixValid=(\d+) actorMatrixFrame=([0-9A-Fa-f]+)'
$matrixPattern = 'ghost transform trace: sample=(\d+) matrix=([^ ]+) values=([^\s]+)'

function ConvertTo-FiniteFloats([string]$Text, [int]$ExpectedCount) {
    if ([string]::IsNullOrWhiteSpace($Text)) { return $null }
    $parts = $Text.Split(',')
    if ($parts.Length -ne $ExpectedCount) { return $null }
    $values = [double[]]::new($ExpectedCount)
    for ($index = 0; $index -lt $ExpectedCount; $index++) {
        $value = 0.0
        if (-not [double]::TryParse($parts[$index], [Globalization.NumberStyles]::Float,
                [Globalization.CultureInfo]::InvariantCulture, [ref]$value) -or
            [double]::IsNaN($value) -or [double]::IsInfinity($value)) {
            return $null
        }
        $values[$index] = $value
    }
    return ,$values
}

function Get-CandidateRow3Translation([string]$MatrixValues) {
    $matrix = ConvertTo-FiniteFloats $MatrixValues 16
    if ($null -eq $matrix) { return $null }
    # Current BridgeRetargetMatrix math reads translation from value[3][XYZ].
    # The engine's matrix-builder argument is still unverified; expose this only
    # as a candidate for comparison with live actor telemetry.
    $translation = [double[]]::new(3)
    $translation[0] = $matrix[12]
    $translation[1] = $matrix[13]
    $translation[2] = $matrix[14]
    return ,$translation
}

function Format-CandidateVector([double[]]$Vector) {
    if ($null -eq $Vector) { return $null }
    $parts = foreach ($value in $Vector) {
        $value.ToString('G9', [Globalization.CultureInfo]::InvariantCulture)
    }
    return [string]::Join(',', $parts)
}

function Get-CandidateDistance([double[]]$Left, [double[]]$Right) {
    if ($null -eq $Left -or $null -eq $Right -or $Left.Length -ne 3 -or $Right.Length -ne 3) {
        return $null
    }
    $sum = 0.0
    for ($axis = 0; $axis -lt 3; $axis++) {
        $difference = $Left[$axis] - $Right[$axis]
        $sum += $difference * $difference
    }
    $distance = [math]::Sqrt($sum)
    if ([double]::IsNaN($distance) -or [double]::IsInfinity($distance)) { return $null }
    return [math]::Round($distance, 6)
}

foreach ($line in $lines) {
    if ($line -match $commitPattern) {
        $commits.Add([pscustomobject]@{
            Request = [int]$Matches[1]
            Qpc = [long]$Matches[2]
            Frequency = [long]$Matches[3]
            Level = $Matches[4].ToUpperInvariant().PadLeft(8, '0')
        })
        continue
    }

    if ($line -match $matrixPattern) {
        $sampleId = [int]$Matches[1]
        if (-not $matricesBySample.ContainsKey($sampleId)) {
            $matricesBySample[$sampleId] = @{}
        }
        $matricesBySample[$sampleId][$Matches[2]] = $Matches[3]
        continue
    }

    if ($line -match $samplePattern) {
        $samples.Add([pscustomobject]@{
            Sample = [int]$Matches[1]
            Qpc = [long]$Matches[2]
            Frequency = [long]$Matches[3]
            Frame = $Matches[4].ToUpperInvariant().PadLeft(8, '0')
            Level = $Matches[5].ToUpperInvariant().PadLeft(8, '0')
            Actor = $Matches[6].ToUpperInvariant().PadLeft(8, '0')
            ActorPositionValid = ($Matches[7] -eq '1')
            RawActorPosition0320 = $Matches[8]
            ActorMatrixValid = ($Matches[9] -eq '1')
            ActorMatrixFrame = $Matches[10].ToUpperInvariant().PadLeft(8, '0')
        })
    }
}

$orderedCommits = @($commits | Sort-Object Qpc)
$orderedSamples = @($samples | Sort-Object Sample)
$previousQpc = 0L
$previousFrame = $null
$rows = [System.Collections.Generic.List[object]]::new()

foreach ($sample in $orderedSamples) {
    $matchingCommit = $null
    $commitOrdinal = 0
    for ($i = 0; $i -lt $orderedCommits.Count; $i++) {
        $candidate = $orderedCommits[$i]
        if ($candidate.Frequency -eq $sample.Frequency -and
            $candidate.Qpc -le $sample.Qpc -and $candidate.Level -eq $sample.Level) {
            $matchingCommit = $candidate
            $commitOrdinal = $i + 1
        }
    }

    $qpcOrder = if ($previousQpc -eq 0L) { 'First sample' } elseif ($sample.Qpc -gt $previousQpc) { 'Monotonic' } else { 'Not monotonic' }
    $frameOrder = if ($null -eq $previousFrame) { 'First frame' } elseif ($sample.Frame -ne $previousFrame) { 'Advanced' } else { 'Repeated frame' }
    $previousQpc = $sample.Qpc
    $previousFrame = $sample.Frame

    $loadOffsetMs = $null
    if ($matchingCommit) {
        $loadOffsetMs = [math]::Round((($sample.Qpc - $matchingCommit.Qpc) * 1000.0 / $sample.Frequency), 3)
    }

    $matrixFields = if ($matricesBySample.ContainsKey($sample.Sample)) { $matricesBySample[$sample.Sample] } else { @{} }
    $actorPositionVector = ConvertTo-FiniteFloats $sample.RawActorPosition0320 3
    $actorMatrixTranslation = Get-CandidateRow3Translation $matrixFields['matrix-build-argument-raw']
    $paletteBone0Translation = Get-CandidateRow3Translation $matrixFields['final-palette-bone-0-raw']
    $rows.Add([pscustomobject]@{
        Sample = $sample.Sample
        Qpc = $sample.Qpc
        QpcFrequency = $sample.Frequency
        EngineFrame = $sample.Frame
        Level = $sample.Level
        Actor = $sample.Actor
        VisitCommitRequest = if ($matchingCommit) { $matchingCommit.Request } else { $null }
        VisitOrdinalInLog = if ($matchingCommit) { $commitOrdinal } else { $null }
        MillisecondsAfterMatchingCommit = $loadOffsetMs
        CommitMatch = if ($matchingCommit) { 'Matched level and QPC frequency' } else { 'No prior matching world commit in this log' }
        QpcOrder = $qpcOrder
        FrameOrder = $frameOrder
        ActorPosition0320Valid = $sample.ActorPositionValid
        RawActorPosition0320 = $sample.RawActorPosition0320
        ActorMatrixValid = $sample.ActorMatrixValid
        ActorMatrixFrame = $sample.ActorMatrixFrame
        RawActorMatrixBuilderArgument = $matrixFields['matrix-build-argument-raw']
        RawPaletteBone0 = $matrixFields['final-palette-bone-0-raw']
        CandidateMatrixBuilderValue3Translation = Format-CandidateVector $actorMatrixTranslation
        CandidateMatrixToActor0320Distance = Get-CandidateDistance $actorMatrixTranslation $actorPositionVector
        CandidatePaletteBone0Value3Translation = Format-CandidateVector $paletteBone0Translation
        CandidatePaletteBone0ToActor0320Distance = Get-CandidateDistance $paletteBone0Translation $actorPositionVector
        TransformComparison = 'Candidate row-3 translations only; coordinate equivalence and placement-root meaning are unverified'
        Interpretation = 'Raw observation only; not proof of world coordinates or placement-root convention'
    })
}

if ($OutputCsv) {
    $outputFullPath = [System.IO.Path]::GetFullPath($OutputCsv)
    $outputParent = [System.IO.Path]::GetDirectoryName($outputFullPath)
    if (-not (Test-Path -LiteralPath $outputParent -PathType Container)) {
        throw "Output directory does not exist: $outputParent"
    }
    if (Test-Path -LiteralPath $outputFullPath) {
        throw "Refusing to overwrite existing CSV: $outputFullPath"
    }
    $rows | Export-Csv -LiteralPath $outputFullPath -Encoding UTF8 -NoClobber
}

[pscustomobject]@{
    Input = $resolvedInput
    WorldCommitCount = $orderedCommits.Count
    TraceSampleCount = $orderedSamples.Count
    MatchedSampleCount = @($rows | Where-Object { $_.VisitCommitRequest -ne $null }).Count
    UnmatchedSampleCount = @($rows | Where-Object { $_.VisitCommitRequest -eq $null }).Count
    NonMonotonicSampleCount = @($rows | Where-Object { $_.QpcOrder -eq 'Not monotonic' }).Count
    RepeatedFrameSampleCount = @($rows | Where-Object { $_.FrameOrder -eq 'Repeated frame' }).Count
    OutputCsv = if ($OutputCsv) { [System.IO.Path]::GetFullPath($OutputCsv) } else { $null }
    Samples = @($rows)
}
