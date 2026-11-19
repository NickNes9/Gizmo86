param(
    [string]$LookupPath,
    [string]$OutputPath,
    [string]$ManifestPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($LookupPath)) {
    $LookupPath = Join-Path $repoRoot 'artifacts\research\game-asset-lookup-20261025-script-resource-keys\asset-function-lookup.json'
}
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repoRoot 'docs\data\pc-gameplay-function-callers.csv'
}
if ([string]::IsNullOrWhiteSpace($ManifestPath)) {
    $ManifestPath = Join-Path $repoRoot 'docs\data\pc-gameplay-function-callers.manifest.json'
}

$LookupPath = (Resolve-Path -LiteralPath $LookupPath).Path
$lookup = Get-Content -LiteralPath $LookupPath -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable -Depth 100
if ($lookup.schemaVersion -lt 19 -or $null -eq $lookup.scripts -or $null -eq $lookup.scriptFunctions) {
    throw 'Expected a schema-19 unified PC asset/function lookup with scripts and scriptFunctions.'
}

$categoryByFunction = @{
    HarryBlockAction = 'Player actions'
    HarryUnBlockAction = 'Player actions'
    SetGameSpeed = 'Player actions'
    IsHarryJumping = 'Player actions'
    IsHarryStriking = 'Player actions'
    HarryTogglePowerGloves = 'Player actions'
    HarryAddInventoryItem = 'Inventory and abilities'
    HarryRemoveInventoryItem = 'Inventory and abilities'
    HarryQueueInventoryItem = 'Inventory and abilities'
    HarrySetQuickItem = 'Inventory and abilities'
    HarryAddHeroic = 'Inventory and abilities'
    HarryRemoveHeroic = 'Inventory and abilities'
    IncHarryIdolCount = 'Inventory and abilities'
    LoadLevel = 'Level and map'
    StartLevel = 'Level and map'
    GetCurLevel = 'Level and map'
    SetMapIconState = 'Level and map'
    SetMapConnectionState = 'Level and map'
    TriggerMapEvent = 'Level and map'
    SetBeastDead = 'Combat and survival'
    SetBeastDying = 'Combat and survival'
    HitHarry = 'Combat and survival'
    SetInstanceFlags = 'Objects and camera'
    GetInstancePos = 'Objects and camera'
    SetInstanceAlpha = 'Objects and camera'
    SetInstanceVisible = 'Objects and camera'
    SetInstanceCollidable = 'Objects and camera'
    SetInstanceUpdate = 'Objects and camera'
    SetBeastPosition = 'Objects and camera'
    SetCameraPos = 'Objects and camera'
    UseableSetState = 'Objects and camera'
}

$functionById = @{}
foreach ($function in $lookup.scriptFunctions) {
    $functionById[('{0}:{1}' -f [int]$function.table, [int]$function.index)] = $function
}

$callPattern = [regex]'(?m)^\s*(?<instruction>\d{4})\s+@0x(?<offset>[0-9A-Fa-f]+)\s+call (?<signature>.*?) \[table (?<table>\d+), function (?<function>\d+)\](?<tail>.*)$'
$rows = [System.Collections.Generic.List[object]]::new()
foreach ($script in $lookup.scripts) {
    if ([string]::IsNullOrWhiteSpace([string]$script.disassembly)) { continue }
    foreach ($match in $callPattern.Matches([string]$script.disassembly)) {
        $table = [int]$match.Groups['table'].Value
        $index = [int]$match.Groups['function'].Value
        $function = $functionById[('{0}:{1}' -f $table, $index)]
        if ($null -eq $function) { continue }
        $name = [string]$function.name
        if (-not $categoryByFunction.ContainsKey($name)) { continue }
        $staticInputs = ''
        if ($match.Groups['tail'].Value -match '\[static inputs:\s*(?<inputs>.*)$') {
            $staticInputs = $Matches['inputs'].Trim()
        }
        $offsetValue = [long]::Parse($match.Groups['offset'].Value, [Globalization.NumberStyles]::HexNumber)
        $rows.Add([pscustomobject][ordered]@{
            Category = [string]$categoryByFunction[$name]
            Table = $table
            FunctionIndex = $index
            FunctionName = $name
            CallSignature = $match.Groups['signature'].Value.Trim()
            StaticInputs = $staticInputs
            ScriptName = [string]$script.name
            StoredCrc = '0x{0:X8}' -f [long]$script.storedCrc
            Instruction = [int]$match.Groups['instruction'].Value
            ByteOffset = '0x{0:X8}' -f $offsetValue
        })
    }
}

if ($rows.Count -eq 0) { throw 'No selected gameplay-function call sites were found; refusing to write an empty index.' }
$groupedRows = @($rows | Group-Object { '{0}{1}{2}{1}{3}{1}{4}{1}{5}{1}{6}{1}{7}' -f $_.Table, [char]31, $_.FunctionIndex, $_.FunctionName, $_.CallSignature, $_.StaticInputs, $_.ScriptName, $_.StoredCrc } |
    ForEach-Object {
        $calls = @($_.Group | Sort-Object Instruction)
        $first = $calls[0]
        [pscustomobject][ordered]@{
            Category = $first.Category
            Table = $first.Table
            FunctionIndex = $first.FunctionIndex
            FunctionName = $first.FunctionName
            CallSignature = $first.CallSignature
            StaticInputs = $first.StaticInputs
            ScriptName = $first.ScriptName
            StoredCrc = $first.StoredCrc
            CallCount = $calls.Count
            InstructionOffsets = ($calls | ForEach-Object { '{0}@{1}' -f $_.Instruction, $_.ByteOffset }) -join '; '
        }
    } | Sort-Object Category, FunctionName, ScriptName, StoredCrc)

$outputDirectory = Split-Path -Parent $OutputPath
$manifestDirectory = Split-Path -Parent $ManifestPath
[System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
[System.IO.Directory]::CreateDirectory($manifestDirectory) | Out-Null
$csvLines = @($groupedRows | ConvertTo-Csv -NoTypeInformation)
[System.IO.File]::WriteAllText($OutputPath, (($csvLines -join "`n") + "`n"), [System.Text.UTF8Encoding]::new($false))

$archive = @($lookup.archives | Where-Object { $_.name -ceq 'scripts.arc' } | Select-Object -First 1)
$archiveHash = if ($archive.Count -eq 1) { [string]$archive[0].sha256 } else { $null }
$manifest = [ordered]@{
    schemaVersion = 1
    sourceLookup = [System.IO.Path]::GetFileName($LookupPath)
    sourceLookupSha256 = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    sourceSchemaVersion = [int]$lookup.schemaVersion
    scriptsArchiveSha256 = $archiveHash
    scriptFunctionTableSha256 = [string]$lookup.scriptFunctionTableSha256
    scriptEntries = @($lookup.scripts).Count
    selectedFunctions = @($categoryByFunction.Keys | Sort-Object)
    categories = @($categoryByFunction.Values | Sort-Object -Unique)
    exactCallSites = $rows.Count
    callSitesWithResolvedInputs = @($rows | Where-Object { -not [string]::IsNullOrWhiteSpace($_.StaticInputs) }).Count
    groupedReferences = $groupedRows.Count
    outputCsv = [System.IO.Path]::GetFileName($OutputPath)
}
$manifestJson = ConvertTo-Json -InputObject $manifest -Depth 10
[System.IO.File]::WriteAllText($ManifestPath, ($manifestJson + "`n"), [System.Text.UTF8Encoding]::new($false))

Write-Output ("Wrote {0:N0} grouped gameplay references covering {1:N0} exact call sites across {2:N0} functions; {3:N0} calls have resolved static inputs." -f $groupedRows.Count, $rows.Count, $categoryByFunction.Count, $manifest.callSitesWithResolvedInputs)
Write-Output "CSV: $OutputPath"
Write-Output "Manifest: $ManifestPath"
