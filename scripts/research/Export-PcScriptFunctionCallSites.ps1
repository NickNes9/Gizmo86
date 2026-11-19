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
    $OutputPath = Join-Path $repoRoot 'docs\data\pc-script-function-call-sites.csv'
}
if ([string]::IsNullOrWhiteSpace($ManifestPath)) {
    $ManifestPath = Join-Path $repoRoot 'docs\data\pc-script-function-call-sites.manifest.json'
}

$LookupPath = (Resolve-Path -LiteralPath $LookupPath).Path
$lookup = Get-Content -LiteralPath $LookupPath -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable -Depth 100
if ($lookup.schemaVersion -lt 19 -or $null -eq $lookup.scripts -or $null -eq $lookup.scriptFunctions) {
    throw 'Expected a schema-19 unified PC asset/function lookup with scripts and scriptFunctions.'
}

$functionById = @{}
foreach ($function in $lookup.scriptFunctions) {
    $functionById[('{0}:{1}' -f [int]$function.table, [int]$function.index)] = $function
}

$callPattern = [regex]'(?m)^\s*(?<instruction>\d{4})\s+@0x(?<offset>[0-9A-Fa-f]+)\s+call (?<signature>.*?) \[table (?<table>\d+), function (?<function>\d+)\]'
$rows = [System.Collections.Generic.List[object]]::new()
foreach ($script in $lookup.scripts) {
    if ([string]::IsNullOrWhiteSpace([string]$script.disassembly)) { continue }
    foreach ($match in $callPattern.Matches([string]$script.disassembly)) {
        $table = [int]$match.Groups['table'].Value
        $index = [int]$match.Groups['function'].Value
        $function = $functionById[('{0}:{1}' -f $table, $index)]
        $rows.Add([pscustomobject][ordered]@{
            Table = $table
            FunctionIndex = $index
            FunctionName = if ($null -ne $function) { [string]$function.name } else { '(unresolved function-table entry)' }
            CallSignature = $match.Groups['signature'].Value.Trim()
            ScriptName = [string]$script.name
            StoredCrc = '0x{0:X8}' -f [long]$script.storedCrc
            Instruction = [int]$match.Groups['instruction'].Value
            ByteOffset = '0x{0:X8}' -f [long]::Parse($match.Groups['offset'].Value, [Globalization.NumberStyles]::HexNumber)
        })
    }
}

if ($rows.Count -eq 0) { throw 'No function call sites were found; refusing to write an empty index.' }
$sortedRows = @($rows | Sort-Object Table, FunctionIndex, ScriptName, Instruction)
$outputDirectory = Split-Path -Parent $OutputPath
$manifestDirectory = Split-Path -Parent $ManifestPath
[System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
[System.IO.Directory]::CreateDirectory($manifestDirectory) | Out-Null

$csvLines = @($sortedRows | ConvertTo-Csv -NoTypeInformation)
[System.IO.File]::WriteAllText($OutputPath, (($csvLines -join "`n") + "`n"), [System.Text.UTF8Encoding]::new($false))

$archive = @($lookup.archives | Where-Object { $_.name -ceq 'scripts.arc' } | Select-Object -First 1)
$archiveHash = if ($archive.Count -eq 1) { [string]$archive[0].sha256 } else { $null }
$functionKeys = @($sortedRows | ForEach-Object { '{0}:{1}' -f $_.Table, $_.FunctionIndex } | Sort-Object -Unique)
$scriptReferenceKeys = @($sortedRows | ForEach-Object { '{0}:{1}:{2}:{3}' -f $_.Table, $_.FunctionIndex, $_.ScriptName, $_.StoredCrc } | Sort-Object -Unique)
$manifest = [ordered]@{
    schemaVersion = 1
    sourceLookup = [System.IO.Path]::GetFileName($LookupPath)
    sourceLookupSha256 = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    sourceSchemaVersion = [int]$lookup.schemaVersion
    scriptsArchiveSha256 = $archiveHash
    scriptFunctionTableSha256 = [string]$lookup.scriptFunctionTableSha256
    scriptEntries = @($lookup.scripts).Count
    callSites = $sortedRows.Count
    calledFunctions = $functionKeys.Count
    functionScriptReferences = $scriptReferenceKeys.Count
    outputCsv = [System.IO.Path]::GetFileName($OutputPath)
}
$manifestJson = ConvertTo-Json -InputObject $manifest -Depth 10
[System.IO.File]::WriteAllText($ManifestPath, ($manifestJson + "`n"), [System.Text.UTF8Encoding]::new($false))

Write-Output ("Wrote {0:N0} exact script call sites across {1:N0} functions from {2:N0} script entries." -f $sortedRows.Count, $functionKeys.Count, @($lookup.scripts).Count)
Write-Output "CSV: $OutputPath"
Write-Output "Manifest: $ManifestPath"
