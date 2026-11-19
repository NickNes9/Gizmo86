param(
    [string]$LookupPath,
    [string]$OutputPath
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($LookupPath)) {
    $LookupPath = Join-Path $repoRoot 'artifacts\research\game-asset-lookup-20261025-script-resource-keys\asset-function-lookup.json'
}
if ([string]::IsNullOrWhiteSpace($OutputPath)) {
    $OutputPath = Join-Path $repoRoot 'docs\data\pc-script-function-usage-summary.json'
}

$LookupPath = (Resolve-Path -LiteralPath $LookupPath).Path
$lookup = Get-Content -LiteralPath $LookupPath -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable -Depth 100
if ($lookup.schemaVersion -lt 19 -or $null -eq $lookup.scripts -or $null -eq $lookup.scriptFunctions) {
    throw 'Expected a schema-19 unified PC lookup with decoded scripts and function metadata.'
}

$knownFunctions = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($function in $lookup.scriptFunctions) {
    $key = '{0}:{1}' -f [int]$function.table, [int]$function.index
    if (-not $knownFunctions.Add($key)) { throw "Duplicate function-table key $key." }
}

$usage = @{}
$references = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$callPattern = [regex]'(?m)^\s*\d{4}\s+@0x[0-9A-Fa-f]+\s+call .*? \[table (?<table>\d+), function (?<function>\d+)\]'
foreach ($script in $lookup.scripts) {
    $scriptName = [string]$script.name
    $storedCrc = '0x{0:X8}' -f [long]$script.storedCrc
    foreach ($match in $callPattern.Matches([string]$script.disassembly)) {
        $table = [int]$match.Groups['table'].Value
        $index = [int]$match.Groups['function'].Value
        $key = '{0}:{1}' -f $table, $index
        if (-not $knownFunctions.Contains($key)) { throw "Call in $scriptName targets missing function-table entry $key." }
        if (-not $usage.ContainsKey($key)) {
            $usage[$key] = [pscustomobject]@{
                TableIndex = $table
                FunctionIndex = $index
                CallSites = 0
                ScriptReferences = 0
            }
        }
        $usage[$key].CallSites++
        $references.Add("$key`:$scriptName`:$storedCrc") | Out-Null
    }
}

foreach ($reference in $references) {
    $separator = $reference.IndexOf(':')
    $secondSeparator = $reference.IndexOf(':', $separator + 1)
    $key = $reference.Substring(0, $secondSeparator)
    $usage[$key].ScriptReferences++
}

$rows = @($usage.Values | Sort-Object TableIndex, FunctionIndex | ForEach-Object {
    # Compact tuple order is [tableIndex, functionIndex, callSites, scriptReferences].
    ,@([int]$_.TableIndex, [int]$_.FunctionIndex, [int]$_.CallSites, [int]$_.ScriptReferences)
})
$callSites = [int](($usage.Values | Measure-Object -Property CallSites -Sum).Sum)
$scriptReferences = $references.Count
$archive = @($lookup.archives | Where-Object { $_.name -ceq 'scripts.arc' } | Select-Object -First 1)
$manifest = [ordered]@{
    schemaVersion = 1
    sourceLookup = [System.IO.Path]::GetFileName($LookupPath)
    sourceLookupSha256 = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    sourceSchemaVersion = [int]$lookup.schemaVersion
    scriptsArchiveSha256 = if ($archive.Count -eq 1) { [string]$archive[0].sha256 } else { $null }
    scriptFunctionTableSha256 = [string]$lookup.scriptFunctionTableSha256
    scriptEntries = @($lookup.scripts).Count
    functionEntries = @($lookup.scriptFunctions).Count
    calledFunctions = $usage.Count
    callSites = $callSites
    scriptFunctionReferences = $scriptReferences
    tupleFields = @('tableIndex', 'functionIndex', 'callSites', 'scriptReferences')
    functions = $rows
}

$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)
$outputDirectory = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($outputDirectory)) {
    [System.IO.Directory]::CreateDirectory($outputDirectory) | Out-Null
}
$json = ConvertTo-Json -InputObject $manifest -Depth 8 -Compress
[System.IO.File]::WriteAllText($OutputPath, ($json + "`n"), [System.Text.UTF8Encoding]::new($false))
Write-Output ("Wrote usage for {0:N0} called functions, {1:N0} script references and {2:N0} exact call sites across {3:N0} table entries." -f $usage.Count, $scriptReferences, $callSites, @($lookup.scriptFunctions).Count)
Write-Output "Summary: $OutputPath"
