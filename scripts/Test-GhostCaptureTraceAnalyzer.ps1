$ErrorActionPreference = 'Stop'
$scriptDirectory = Split-Path -Parent $MyInvocation.MyCommand.Path
$repositoryRoot = Split-Path -Parent $scriptDirectory
$analyzer = Join-Path $scriptDirectory 'Analyze-GhostCaptureTrace.ps1'
$fixture = Join-Path $repositoryRoot 'artifacts/verification/ghost-capture-log-analyzer/synthetic-helper.log'

function Assert-Equal($Actual, $Expected, [string]$Name) {
    if ($Actual -ne $Expected) {
        throw "${Name}: expected '$Expected', got '$Actual'."
    }
}

$report = & $analyzer -InputPath $fixture
Assert-Equal $report.WorldCommitCount 2 'world commit count'
Assert-Equal $report.TraceSampleCount 3 'sample count'
Assert-Equal $report.MatchedSampleCount 2 'matched sample count'
Assert-Equal $report.UnmatchedSampleCount 1 'unmatched sample count'
Assert-Equal $report.NonMonotonicSampleCount 1 'nonmonotonic sample count'

$first = $report.Samples | Where-Object Sample -eq 1 | Select-Object -First 1
Assert-Equal $first.CandidateMatrixBuilderValue3Translation '1,2,3' 'candidate matrix translation'
Assert-Equal $first.CandidateMatrixToActor0320Distance 0 'matrix-to-actor candidate distance'
Assert-Equal $first.CandidatePaletteBone0Value3Translation '0,0,0' 'candidate palette translation'
Assert-Equal $first.CandidatePaletteBone0ToActor0320Distance 3.741657 'palette-to-actor candidate distance'
if ($first.TransformComparison -notmatch 'unverified' -or $first.Interpretation -notmatch 'not proof') {
    throw 'Transform candidates lost their explicit unverified labeling.'
}

$temporaryLog = Join-Path ([IO.Path]::GetTempPath()) ("gizmo86-ghosttrace-invalid-" + [guid]::NewGuid().ToString('N') + '.log')
try {
    $invalid = @'
ghost transform trace: sample=1 qpc=10500000 frequency=10000000 frame=00000001 level=12345678 actor=00112233 actorModel=00445566 actorKey=12345678 finalModelKey=12345678 sourceRig=00110000/64 effectiveRig=00110000/64 retarget=0 routed=0 actorPos0320Valid=1 actorPos0320Raw=(1,2,3) actorMatrixValid=1 actorMatrixFrame=00000001
ghost transform trace: sample=1 matrix=matrix-build-argument-raw values=1,0,0,0,0,1,0,0,0,0,1,0,NaN,2,3,1
'@
    [IO.File]::WriteAllText($temporaryLog, $invalid, [Text.UTF8Encoding]::new($false))
    $invalidReport = & $analyzer -InputPath $temporaryLog
    $invalidCandidate = $invalidReport.Samples[0]
    Assert-Equal $invalidCandidate.CandidateMatrixBuilderValue3Translation $null 'non-finite matrix candidate'
    Assert-Equal $invalidCandidate.CandidateMatrixToActor0320Distance $null 'non-finite candidate distance'
}
finally {
    if (Test-Path -LiteralPath $temporaryLog -PathType Leaf) {
        Remove-Item -LiteralPath $temporaryLog -Force
    }
}

'Ghost trace analyzer checks passed: 12'
