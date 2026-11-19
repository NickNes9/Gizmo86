[CmdletBinding()]
param(
    [Parameter(Mandatory = $true, Position = 0)]
    [ValidateNotNullOrEmpty()]
    [string]$CsvPath
)

$ErrorActionPreference = 'Stop'
$csv = (Resolve-Path -LiteralPath $CsvPath).Path
$rows = @(Import-Csv -LiteralPath $csv)
if ($rows.Count -eq 0) {
    throw "No thread samples were found in $csv"
}

$phaseOrder = @('settle', 'slow-view-1', 'smooth-view', 'slow-view-2', 'steady-end')
$report = [System.Collections.Generic.List[string]]::new()
$report.Add('Pitfall per-thread CPU sample summary')
$report.Add("Source: $csv")
$captureStem = [System.IO.Path]::GetFileNameWithoutExtension($csv) -replace '-threads$', ''
$metadataPath = Join-Path (Split-Path -Parent $csv) "$captureStem-metadata.json"
if (Test-Path -LiteralPath $metadataPath -PathType Leaf) {
    $metadata = Get-Content -LiteralPath $metadataPath -Raw | ConvertFrom-Json
    $report.Add("Target executable: $($metadata.imagePath)")
    $report.Add("Executable SHA-256: $($metadata.sha256)")
    if ($metadata.mainModuleBase) { $report.Add("Main module base: $($metadata.mainModuleBase)") }
    if ($metadata.communityEntityUpdateRva) {
        $report.Add("Community entity-update candidate: RVA $($metadata.communityEntityUpdateRva), runtime VA $($metadata.communityEntityUpdateVa)")
        $report.Add('The address is a profiling lead from community Ghidra notes, not proof that it causes a frame-time bottleneck.')
    }
}
$report.Add('CPU percentages are relative to one logical core. This summary identifies CPU-time distribution; it does not identify functions or prove a persistent bottleneck.')
$report.Add('')

foreach ($phase in $phaseOrder) {
    $phaseRows = @($rows | Where-Object { $_.phase -eq $phase })
    if ($phaseRows.Count -eq 0) { continue }

    $elapsedValues = @($phaseRows | ForEach-Object { [int]$_.elapsed_seconds })
    $durationSeconds = [Math]::Max(1, (($elapsedValues | Measure-Object -Maximum).Maximum - ($elapsedValues | Measure-Object -Minimum).Minimum + 1))
    $totalCpuMs = [double](($phaseRows | Measure-Object -Property cpu_ms_delta -Sum).Sum)
    $processCorePercent = 100.0 * $totalCpuMs / (1000.0 * $durationSeconds)
    $report.Add(("{0}: {1} sampled seconds; total CPU {2:N1}% of one logical core" -f $phase, $durationSeconds, $processCorePercent))

    $threadUsage = foreach ($threadGroup in ($phaseRows | Group-Object -Property thread_id)) {
        $threadCpuMs = [double](($threadGroup.Group | Measure-Object -Property cpu_ms_delta -Sum).Sum)
        [pscustomobject]@{
            ThreadId = [int]$threadGroup.Name
            CpuMs = $threadCpuMs
            CorePercent = 100.0 * $threadCpuMs / (1000.0 * $durationSeconds)
        }
    }
    foreach ($thread in ($threadUsage | Sort-Object CpuMs -Descending | Select-Object -First 5)) {
        $report.Add(("  thread {0}: {1:N0} ms CPU ({2:N1}% of one core)" -f $thread.ThreadId, $thread.CpuMs, $thread.CorePercent))
    }
    if ($totalCpuMs -gt (1000.0 * $durationSeconds)) {
    $report.Add('  Recorded CPU time exceeded one core-equivalent; this suggests concurrent CPU work, but sample timing can skew the estimate.')
    } else {
        $report.Add('  Combined CPU stayed within one core-equivalent; this does not prove the game is single-thread limited.')
    }
    $report.Add('')
}

$summaryPath = [System.IO.Path]::ChangeExtension($csv, 'summary.txt')
$report | Set-Content -LiteralPath $summaryPath -Encoding UTF8
$report | ForEach-Object { Write-Output $_ }
Write-Output "Saved summary: $summaryPath"
