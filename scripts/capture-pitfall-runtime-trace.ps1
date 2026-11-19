[CmdletBinding()]
param(
    # Captures the one-second per-thread CPU/wait CSV without WPR or elevation.
    # The ETW mode remains available by omitting this switch from an elevated shell.
    [switch]$CpuOnly
)

$ErrorActionPreference = 'Stop'
$wpr = $null
if (-not $CpuOnly) {
    $identity = [Security.Principal.WindowsIdentity]::GetCurrent()
    $principal = [Security.Principal.WindowsPrincipal]::new($identity)
    if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw 'The ETW capture requires an elevated PowerShell window. For CPU-only thread/wait samples, rerun this script with -CpuOnly.'
    }
    $wpr = (Get-Command 'wpr.exe' -ErrorAction Stop).Source

    $statusText = (& $wpr -status 2>&1 | Out-String)
    $statusCode = $LASTEXITCODE
    if ($statusCode -ne 0 -or $statusText -notmatch '(?im)WPR is not recording') {
        throw "WPR is not confirmed idle. No recording was started. Status: $($statusText.Trim())"
    }
}

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$outputDir = Join-Path $repoRoot 'artifacts/research/runtime-traces'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$tracePath = Join-Path $outputDir "pitfall-runtime-$stamp.etl"
$threadCsvPath = Join-Path $outputDir "pitfall-runtime-$stamp-threads.csv"
$metadataPath = Join-Path $outputDir "pitfall-runtime-$stamp-metadata.json"

$pitfallProcesses = @(Get-Process -ErrorAction Stop | Where-Object {
    $_.ProcessName -match '(?i)^PITFALL(?: The Lost Expedition)?$'
})
if ($pitfallProcesses.Count -ne 1) {
    $found = @($pitfallProcesses | ForEach-Object { "PID $($_.Id): $($_.Path)" }) -join '; '
    throw "Expected exactly one Pitfall game process before capture; found $($pitfallProcesses.Count). Open the target game and close duplicate instances. Found: $found"
}
$pitfallProcessId = $pitfallProcesses[0].Id
$pitfallImagePath = $pitfallProcesses[0].Path
if (-not $pitfallImagePath -or -not (Test-Path -LiteralPath $pitfallImagePath -PathType Leaf)) {
    throw "Could not resolve the running Pitfall image path for PID $pitfallProcessId. No capture was started."
}
$pitfallExeHash = (Get-FileHash -LiteralPath $pitfallImagePath -Algorithm SHA256).Hash
$pitfallImageBase = $null
$entityUpdateRva = '0x00227EB0'
$entityUpdateVa = $null
$captureMode = if ($CpuOnly) { 'cpu-only-thread-samples' } else { 'wpr-general-and-gpu-etw' }
try {
    $mainModule = $pitfallProcesses[0].MainModule
    if ($mainModule -and $mainModule.BaseAddress -ne [IntPtr]::Zero) {
        $moduleBaseValue = [UInt64]$mainModule.BaseAddress.ToInt64()
        $pitfallImageBase = '0x{0:X8}' -f $moduleBaseValue
        $entityUpdateVa = '0x{0:X8}' -f ($moduleBaseValue + [UInt64]0x227EB0)
    }
} catch {
    Write-Warning "Could not read the main module base for PID ${pitfallProcessId}: $($_.Exception.Message)"
}
[ordered]@{
    processId = $pitfallProcessId
    imagePath = $pitfallImagePath
    sha256 = $pitfallExeHash
    mainModuleBase = $pitfallImageBase
    communityEntityUpdateRva = $entityUpdateRva
    communityEntityUpdateVa = $entityUpdateVa
    captureMode = $captureMode
    recordedLocal = (Get-Date -Format o)
} | ConvertTo-Json | Set-Content -LiteralPath $metadataPath -Encoding UTF8
Write-Host "Target process: PID $pitfallProcessId"
Write-Host "Image: $pitfallImagePath"
Write-Host "Executable SHA-256: $pitfallExeHash"
if ($pitfallImageBase) { Write-Host "Main module base: $pitfallImageBase" }
else { Write-Host 'Main module base: unavailable' }
if ($entityUpdateVa) { Write-Host "Community entity-update address candidate: RVA $entityUpdateRva -> VA $entityUpdateVa" }
else { Write-Host "Community entity-update address candidate: RVA $entityUpdateRva -> VA unavailable" }

Write-Host 'Before starting: open Pitfall, load the same gameplay save, and stand still at the camera view that slows down.'
if ($CpuOnly) { Read-Host 'Press Enter to begin the 75-second CPU-only thread sample' }
else { Read-Host 'Press Enter to begin the 75-second CPU/GPU ETW and thread-sample capture' }
Write-Host 'Capture starting. Return to Pitfall and let the scene settle for 15 seconds.'
Write-Host 'At 60 seconds remaining: hold the slow camera view for 15 seconds.'
Write-Host 'At 45 seconds remaining: turn to the smooth view for 15 seconds.'
Write-Host 'At 30 seconds remaining: return to the slow view for 15 seconds.'
Write-Host 'At 15 seconds remaining: keep the camera still until capture ends.'

$started = $false
$threadWriter = [System.IO.StreamWriter]::new($threadCsvPath, $false, [System.Text.UTF8Encoding]::new($true))
$threadWriter.WriteLine('timestamp,elapsed_seconds,phase,process_id,thread_id,cpu_ms_total,cpu_ms_delta,thread_state,wait_reason')
$threadWriter.Flush()
$previousThreadCpu = @{}
$captureClock = [System.Diagnostics.Stopwatch]::new()
try {
    if (-not $CpuOnly) {
        $startOutput = & $wpr -start GeneralProfile -start GPU -filemode 2>&1
        $startCode = $LASTEXITCODE
        $startOutput | ForEach-Object { Write-Host $_ }
        if ($startCode -ne 0) {
            $statusAfterFailure = (& $wpr -status 2>&1 | Out-String)
            if ($statusAfterFailure -match '(?im)WPR recording is in progress|WPR is recording') {
                $cancelOutput = & $wpr -cancel 2>&1
                $cancelCode = $LASTEXITCODE
                $cancelOutput | ForEach-Object { Write-Host $_ }
                if ($cancelCode -ne 0) {
                    Write-Warning "WPR start failed and its partial recording could not be cancelled (exit $cancelCode). Check 'wpr -status' before another capture."
                }
            }
            throw "WPR could not start the CPU/GPU profiles (exit $startCode). No ETL is available; rerun with -CpuOnly for thread/wait samples."
        }
        $started = $true
    }
    $captureClock.Start()
    $nextMarker = 15

    while ($captureClock.Elapsed.TotalSeconds -lt 75) {
        $elapsed = [int][Math]::Floor($captureClock.Elapsed.TotalSeconds)
        $remaining = [Math]::Max(0, 75 - $elapsed)
        $phase = if ($elapsed -lt 15) { 'settle' }
            elseif ($elapsed -lt 30) { 'slow-view-1' }
            elseif ($elapsed -lt 45) { 'smooth-view' }
            elseif ($elapsed -lt 60) { 'slow-view-2' }
            else { 'steady-end' }
        try {
            $game = Get-Process -Id $pitfallProcessId -ErrorAction Stop
            foreach ($thread in $game.Threads) {
                try {
                    $threadId = [int]$thread.Id
                    $cpuTotal = [long]$thread.TotalProcessorTime.TotalMilliseconds
                    $cpuDelta = if ($previousThreadCpu.ContainsKey($threadId)) {
                        [Math]::Max(0, $cpuTotal - [long]$previousThreadCpu[$threadId])
                    } else { 0 }
                    $previousThreadCpu[$threadId] = $cpuTotal
                    $threadState = [string]$thread.ThreadState
                    $waitReason = ''
                    if ($threadState -eq 'Wait') {
                        try { $waitReason = [string]$thread.WaitReason } catch { $waitReason = 'unavailable' }
                    }
                    $fields = @(
                        (Get-Date -Format o), $elapsed, $phase, $pitfallProcessId,
                        $threadId, $cpuTotal, $cpuDelta, $threadState, $waitReason
                    )
                    $escaped = foreach ($field in $fields) {
                        '"' + ([string]$field).Replace('"', '""') + '"'
                    }
                    $threadWriter.WriteLine(($escaped -join ','))
                } catch {
                    Write-Verbose "Skipped an unreadable thread sample: $($_.Exception.Message)"
                }
            }
            $threadWriter.Flush()
        } catch {
            Write-Warning "Thread sampling unavailable at ${elapsed}s: $($_.Exception.Message)"
        }
        if ($elapsed -ge $nextMarker) {
            Write-Host "$([Math]::Max(0, 75 - $nextMarker)) seconds remaining."
            $nextMarker += 15
        }
        Start-Sleep -Milliseconds 1000
    }
}
finally {
    try {
        if ($started) {
            $stopOutput = & $wpr -stop $tracePath 'Pitfall same-scene CPU and GPU capture' 2>&1
            $stopCode = $LASTEXITCODE
            $stopOutput | ForEach-Object { Write-Host $_ }
            if ($stopCode -ne 0) {
                throw "WPR failed to save the ETL (exit $stopCode). Status was not reset automatically."
            }
        }
    } finally {
        $threadWriter.Dispose()
    }
}

if (-not $CpuOnly) {
    if (-not (Test-Path -LiteralPath $tracePath -PathType Leaf)) {
        throw "WPR reported success but did not create the ETL: $tracePath"
    }
    $trace = Get-Item -LiteralPath $tracePath
    if ($trace.Length -le 0) {
        throw "WPR created an empty ETL: $tracePath"
    }
    Write-Host ''
    Write-Host "Saved trace: $($trace.FullName)"
    Write-Host ("Size: {0:N1} MB" -f ($trace.Length / 1MB))
} else {
    Write-Host ''
    Write-Host 'CPU-only mode: no ETL was requested or created.'
}
if (Test-Path -LiteralPath $threadCsvPath -PathType Leaf) {
    Write-Host "Saved per-thread CPU samples: $threadCsvPath"
}
Write-Host "Saved executable identity: $metadataPath"
if (-not $CpuOnly) { Write-Host 'The ETL contains the Windows CPU scheduling and GPU activity profiles.' }
Write-Host 'Keep the matching gizmo86-d3d9.log from the game folder with these files.'
Write-Host 'The CSV shows per-thread CPU time deltas and wait-state snapshots by capture phase; correlate its thread IDs with the D3D9 log. Sampled stacks and GPU timelines require WPA.'
