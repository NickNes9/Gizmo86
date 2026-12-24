param([Parameter(Mandatory)][string] $AssemblyPath)

$ErrorActionPreference = 'Stop'
$assemblyFile = (Resolve-Path -LiteralPath $AssemblyPath).Path
$fixtureRoot = Join-Path ([IO.Path]::GetTempPath()) ('gizmo-speedrun-fixture-' + [guid]::NewGuid())
$priorOverride = $env:GIZMO86_USER_DATA_DIR
$env:GIZMO86_USER_DATA_DIR = $fixtureRoot
$clock = $null
$reloaded = $null

function Assert-That([bool] $Result, [string] $Message) {
    if (!$Result) { throw $Message }
}

try {
    $assembly = [Reflection.Assembly]::LoadFrom($assemblyFile)
    $clockType = $assembly.GetType('SpeedrunClock', $true)
    $clock = [Activator]::CreateInstance($clockType, $true)
    Assert-That ($clockType.GetProperty('GlobalTimerEnabled').GetValue($clock)) 'A new timer state must enable the global clock.'
    Assert-That ($clockType.GetProperty('LevelSplitsEnabled').GetValue($clock)) 'A new timer state must enable level visits.'
    $clockType.GetProperty('PrecisionMode').SetValue($clock, $true)
    $clockType.GetProperty('GlobalTimerEnabled').SetValue($clock, $true)
    $clockType.GetProperty('LevelSplitsEnabled').SetValue($clock, $true)
    $observe = $clockType.GetMethod('UpdateSession')
    # Deliberately synthetic PID: never opens the installed game, a native process or live data.
    $testPid = [int]-246801
    foreach ($world in @(101, 202, 303, 101)) {
        $null = $observe.Invoke($clock, [object[]]@($testPid, [uint32]$world, $false))
        Start-Sleep -Milliseconds 35
    }
    $clockType.GetMethod('Advance').Invoke($clock, @())
    $rows = $clockType.GetProperty('LevelSplits').GetValue($clock)
    Assert-That (($rows.LevelCrc -join ',') -eq '101,202,303,101') 'Visits did not retain observed order and repeated worlds.'
    Assert-That ($rows[0].ElapsedTicks -gt 0 -and $rows[1].ElapsedTicks -gt 0 -and $rows[2].ElapsedTicks -gt 0) 'A closed visit had no actual elapsed split.'
    Assert-That ($rows[3].IsActive -and !$rows[2].IsActive) 'The current visit was not marked correctly.'
    ([IDisposable]$clock).Dispose()
    $clock = $null

    $file = Join-Path $fixtureRoot 'Gizmo86.Next/speedrun-timers.json'
    $saved = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json
    Assert-That ($saved.Splits.Count -eq 4 -and $saved.ActiveSplitVisitNumber -eq 4) 'Persisted visit history or active pointer missing.'
    Assert-That ($saved.Splits[0].CompletedVisit -eq $true -and $saved.Splits[2].CompletedVisit -eq $true) 'Completed visits were not persisted.'
    Assert-That ($null -eq $saved.Splits[0].PriorBestTicks) 'First visit incorrectly used itself as PB.'
    Assert-That ($saved.Splits[3].PriorBestTicks -eq $saved.Splits[0].ElapsedTicks) 'Repeated world did not use its earlier completed visit as PB.'
    Assert-That ($saved.Splits[3].TimingBasis -eq $saved.Splits[0].TimingBasis) 'Stored timing basis was inconsistent.'

    $reloaded = [Activator]::CreateInstance($clockType, $true)
    $restored = $clockType.GetProperty('LevelSplits').GetValue($reloaded)
    Assert-That (($restored.LevelCrc -join ',') -eq '101,202,303,101') 'Reload lost visit order or repetition.'
    $null = $observe.Invoke($reloaded, [object[]]@($testPid, [uint32]101, $false))
    Assert-That ($restored.Count -eq 4 -and $restored[3].IsActive) 'Same visit did not resume on reload.'
    $clockType.GetProperty('PauseInBook').SetValue($reloaded, $true)
    $null = $observe.Invoke($reloaded, [object[]]@($testPid, [uint32]404, $false))
    $changed = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json
    Assert-That ($null -eq $changed.Splits[3].TimingBasis -and $null -eq $changed.Splits[3].PriorBestTicks) 'Changing timing rules did not invalidate the mixed visit benchmark.'

    function Invoke-LoadTimingScenario([bool] $IncludeLoads, [string] $Name) {
        $previousOverride = $env:GIZMO86_USER_DATA_DIR
        $scenarioRoot = Join-Path $fixtureRoot $Name
        New-Item -ItemType Directory -Path $scenarioRoot -Force | Out-Null
        $env:GIZMO86_USER_DATA_DIR = $scenarioRoot
        $scenario = $null
        try {
            $scenario = [Activator]::CreateInstance($clockType, $true)
            $clockType.GetProperty('PrecisionMode').SetValue($scenario, $true)
            $clockType.GetProperty('GlobalTimerEnabled').SetValue($scenario, $true)
            $clockType.GetProperty('LevelSplitsEnabled').SetValue($scenario, $true)
            $clockType.GetProperty('IncludeLoadingTime').SetValue($scenario, $IncludeLoads)
            $null = $observe.Invoke($scenario, [object[]]@($testPid, [uint32]101, $false))
            Start-Sleep -Milliseconds 35
            $null = $observe.Invoke($scenario, [object[]]@($testPid, [uint32]101, $false))
            $globalBeforeLoad = [long]$clockType.GetProperty('GlobalElapsedTicks').GetValue($scenario)
            $splitBeforeLoad = [long]$clockType.GetProperty('LevelSplits').GetValue($scenario)[0].ElapsedTicks

            $null = $observe.Invoke($scenario, [object[]]@($testPid, [uint32]101, $true))
            $loadingState = [string]$clockType.GetProperty('GlobalTimerStateText').GetValue($scenario)
            $splitLoadingState = [string]$clockType.GetProperty('LevelSplitsStateText').GetValue($scenario)
            Start-Sleep -Milliseconds 140
            $null = $observe.Invoke($scenario, [object[]]@($testPid, [uint32]101, $true))
            $null = $observe.Invoke($scenario, [object[]]@($testPid, [uint32]202, $false))

            $globalAfter = [long]$clockType.GetProperty('GlobalElapsedTicks').GetValue($scenario)
            $rowsAfter = $clockType.GetProperty('LevelSplits').GetValue($scenario)
            $splitAfter = [long]$rowsAfter[0].ElapsedTicks
            ([IDisposable]$scenario).Dispose()
            $scenario = $null
            $savedScenario = Get-Content -Raw -LiteralPath (Join-Path $scenarioRoot 'Gizmo86.Next/speedrun-timers.json') | ConvertFrom-Json
            return [pscustomobject]@{
                IncludeLoads = $IncludeLoads
                GlobalLoadDeltaTicks = $globalAfter - $globalBeforeLoad
                SplitLoadDeltaTicks = $splitAfter - $splitBeforeLoad
                LoadingState = $loadingState
                SplitLoadingState = $splitLoadingState
                VisitCount = $rowsAfter.Count
                PreviousVisitCompleted = $savedScenario.Splits[0].CompletedVisit
            }
        }
        finally {
            if ($null -ne $scenario) { ([IDisposable]$scenario).Dispose() }
            $env:GIZMO86_USER_DATA_DIR = $previousOverride
        }
    }

    $excludedLoad = Invoke-LoadTimingScenario $false 'exclude-load-time'
    $includedLoad = Invoke-LoadTimingScenario $true 'include-load-time'
    Assert-That ($excludedLoad.GlobalLoadDeltaTicks -lt 800000) 'Load-excluded global timer accumulated most of the 140 ms loading interval.'
    Assert-That ($excludedLoad.SplitLoadDeltaTicks -lt 800000) 'Load-excluded level split accumulated most of the 140 ms loading interval.'
    Assert-That ($includedLoad.GlobalLoadDeltaTicks -ge 800000) 'Load-included global timer did not accumulate the synthetic loading interval.'
    Assert-That ($includedLoad.SplitLoadDeltaTicks -ge 800000) 'Load-included level split did not accumulate the synthetic loading interval.'
    Assert-That ($excludedLoad.LoadingState -like '*paused*loading*' -and $excludedLoad.SplitLoadingState -like '*paused*loading*') 'Load-excluded status did not explain that timers pause during loading.'
    Assert-That ($includedLoad.LoadingState -like '*includes loads*' -and $includedLoad.SplitLoadingState -like '*includes load*') 'Load-included status did not explain that load time is included.'
    Assert-That ($excludedLoad.VisitCount -eq 2 -and $includedLoad.VisitCount -eq 2 -and
        $excludedLoad.PreviousVisitCompleted -eq $true -and $includedLoad.PreviousVisitCompleted -eq $true) "Changing levels during the synthetic load did not retain and complete the prior visit. Excluded visits=$($excludedLoad.VisitCount), completed=$($excludedLoad.PreviousVisitCompleted); included visits=$($includedLoad.VisitCount), completed=$($includedLoad.PreviousVisitCompleted)."
    'Speedrun storage and load option: ordered/repeated visits, isolated reload/resume, timing-basis invalidation, and include/exclude QPC loading interval passed.'
}
finally {
    if ($null -ne $clock) { ([IDisposable]$clock).Dispose() }
    if ($null -ne $reloaded) { ([IDisposable]$reloaded).Dispose() }
    $env:GIZMO86_USER_DATA_DIR = $priorOverride
    if (Test-Path -LiteralPath $fixtureRoot -PathType Container) {
        $resolved = (Resolve-Path -LiteralPath $fixtureRoot).Path
        $parent = [IO.Path]::TrimEndingDirectorySeparator((Resolve-Path -LiteralPath ([IO.Path]::GetTempPath())).Path)
        if ((Split-Path -LiteralPath $resolved) -eq $parent -and
            [IO.Path]::GetFileName($resolved) -match '^gizmo-speedrun-fixture-[0-9a-f-]{36}$') {
            Remove-Item -LiteralPath $resolved -Recurse -Force
        }
    }
}
