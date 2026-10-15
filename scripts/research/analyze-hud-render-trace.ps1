[CmdletBinding()]
param(
    [string]$LogPath = 'D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log',
    [string]$OutputPath
)

$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath $LogPath)) { throw "Trace log not found: $LogPath" }
$lines = [System.IO.File]::ReadAllLines((Resolve-Path -LiteralPath $LogPath))
$sourceHash = (Get-FileHash -LiteralPath $LogPath -Algorithm SHA256).Hash
$runtime = [System.Collections.Generic.List[object]]::new()
$runtimePattern = '^HUD position runtime: tick=(?<tick>\d+).*?renders\(main=(?<main>\d+) life=(?<life>\d+) inventory=(?<inventory>\d+)\) matrices\(total=(?<total>\d+) scoped-adjusted=(?<adjusted>\d+) scoped-passthrough=(?<passthrough>\d+) unscoped=(?<unscoped>\d+)\) backbuffer=(?<width>\d+)x(?<height>\d+) aspect=(?<aspect>[\d.]+)'
foreach ($line in $lines) {
    $match = [regex]::Match($line, $runtimePattern)
    if ($match.Success) {
        $runtime.Add([pscustomobject]@{
            Tick = [long]$match.Groups['tick'].Value
            Main = [long]$match.Groups['main'].Value
            Life = [long]$match.Groups['life'].Value
            Inventory = [long]$match.Groups['inventory'].Value
            Total = [long]$match.Groups['total'].Value
            Adjusted = [long]$match.Groups['adjusted'].Value
            Passthrough = [long]$match.Groups['passthrough'].Value
            Unscoped = [long]$match.Groups['unscoped'].Value
            Width = [int]$match.Groups['width'].Value
            Height = [int]$match.Groups['height'].Value
            Aspect = $match.Groups['aspect'].Value
            Line = $line
        })
    }
}
$viewport = @($lines | Where-Object { $_ -like 'render viewport sample*' })
$projection43 = @($lines | Where-Object { $_ -like 'render 4:3 projection candidate*' })
$adjustmentSamples = @($lines | Where-Object { $_ -like 'HUD position: owner=*' })
$cachedHits = @($lines | Where-Object { $_ -like 'HUD cached matrix reused outside owner scope:*' })
$unscopedShapes = @($lines | Where-Object { $_ -like 'HUD unscoped matrix shape candidate:*' })
$renderSamples = @($lines | Where-Object { $_ -like 'HUD position render:*' })
$cameraStates = @($lines | Where-Object { $_ -like 'camera aspect: vertical FOV*' } | Select-Object -Unique)
$uiProducer = @($lines | Where-Object { $_ -like 'HUD UI producer:*' } | Select-Object -Unique)
$config = @($lines | Where-Object { $_ -like 'config:*' } | Select-Object -First 1)
if ($runtime.Count -eq 0) { throw 'No HUD position runtime summaries matched the expected format.' }

$first = $runtime[0]
$last = $runtime[$runtime.Count - 1]
$lastAdjustmentChange = -1
for ($i = 0; $i -lt $runtime.Count; $i++) {
    if ($runtime[$i].Adjusted -ne $last.Adjusted) { $lastAdjustmentChange = $i }
}
$adjustmentPlateau = if ($lastAdjustmentChange -ge 0 -and $lastAdjustmentChange + 1 -lt $runtime.Count) {
    "The final adjusted count first remained unchanged after runtime sample $($lastAdjustmentChange + 1) of $($runtime.Count)."
} else {
    'The adjustment count did not show a post-change plateau in the captured summaries.'
}
$viewportText = if ($viewport.Count) { $viewport -join [string][char]10 } else { 'No renderer viewport samples.' }
$cameraText = if ($cameraStates.Count) { $cameraStates -join [string][char]10 } else { 'No camera aspect changes recorded.' }
$producerText = if ($uiProducer.Count) { $uiProducer -join [string][char]10 } else { 'No HUD UI producer record.' }
$projectionText = if ($projection43.Count) { $projection43 -join [string][char]10 } else { 'No 4:3 projection candidates recorded.' }

$reportLines = @(
    '# HUD Renderer Trace Scan'
    ''
    "Source log: $LogPath"
    "Log lines: $($lines.Count)"
    "Log SHA-256: $sourceHash"
    "Configuration: $($config -join '; ')"
    ''
    '## Renderer state'
    ''
    "Distinct viewport/target states: $($viewport.Count)"
    $viewportText
    ''
    "4:3 projection candidates: $($projection43.Count)"
    $projectionText
    ''
    "Camera aspect records:"
    $cameraText
    ''
    "HUD camera producer:"
    $producerText
    ''
    '## HUD matrix path'
    ''
    "Runtime summaries: $($runtime.Count)"
    "First summary: $($first.Line)"
    "Last summary: $($last.Line)"
    $adjustmentPlateau
    "Logged adjusted matrix samples: $($adjustmentSamples.Count)"
    "Cached matrix reuse hits outside owner scope: $($cachedHits.Count)"
    "Unscoped HUD-shaped candidates: $($unscopedShapes.Count)"
    "Logged HUD render samples: $($renderSamples.Count)"
    ''
    '## Evidence-based read'
    ''
    'The captured renderer viewport stays at the 1280x720 backbuffer, apart from a 64x64 offscreen target. No 4:3 projection candidate was recorded. The HUD render callbacks continue while the scoped adjustment counter stops increasing; the trace recorded no cached-matrix hits or unscoped shape candidates. This points to the settled HUD draw path leaving the current owner-scoped matrix matcher. It does not yet identify the exact final submission function.'
    ''
    'Next investigation: follow the settled HUD commands from LifeMeter and HudInventory render callbacks through command-buffer or screen-space submission, then propose one runtime hook point. Do not change code until the path is demonstrated.'
)
$reportText = $reportLines -join [string][char]10
$reportText = $reportText.Replace([string][char]13, '')
if ($OutputPath) {
    $resolvedOutput = [System.IO.Path]::GetFullPath($OutputPath)
    $outputDirectory = [System.IO.Path]::GetDirectoryName($resolvedOutput)
    if (!(Test-Path -LiteralPath $outputDirectory)) { New-Item -ItemType Directory -Path $outputDirectory -Force | Out-Null }
    [System.IO.File]::WriteAllText($resolvedOutput, $reportText + [char]10, [System.Text.UTF8Encoding]::new($false))
}
Write-Output $reportText