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
    $OutputPath = Join-Path $repoRoot 'docs\data\pc-script-stack-operand-bounds.json'
}
$LookupPath = (Resolve-Path -LiteralPath $LookupPath).Path
$lookup = Get-Content -LiteralPath $LookupPath -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable -Depth 100
if ($lookup.schemaVersion -lt 19 -or $null -eq $lookup.scripts) {
    throw 'Expected a schema-19 unified PC lookup with decoded scripts.'
}

$stackCountPattern = [regex]'Initial stack \((?<count>\d+)\):'
$operandPattern = [regex]'(?m)^\d{4}\s+@0x(?<offset>[0-9A-Fa-f]+)\s+(?<opcode>copy|condition) stack\[(?<operand>\d+)\]'
$rows = [System.Collections.Generic.List[object]]::new()
foreach ($script in $lookup.scripts) {
    $disassembly = [string]$script.disassembly
    $stackMatch = $stackCountPattern.Match($disassembly)
    $stackCount = if ($stackMatch.Success) { [int]$stackMatch.Groups['count'].Value } else { 0 }
    foreach ($match in $operandPattern.Matches($disassembly)) {
        $operand = [int]$match.Groups['operand'].Value
        $rows.Add([pscustomobject][ordered]@{
            ScriptName = [string]$script.name
            StoredCrc = '0x{0:X8}' -f [long]$script.storedCrc
            InitialStackCount = $stackCount
            Opcode = $match.Groups['opcode'].Value
            Operand = $operand
            ByteOffset = '0x{0:X8}' -f [long]::Parse($match.Groups['offset'].Value, [Globalization.NumberStyles]::HexNumber)
            AtOrAboveInitialStackCount = $operand -ge $stackCount
        })
    }
}

$atOrAbove = @($rows | Where-Object AtOrAboveInitialStackCount)
$perOpcode = @($rows | Group-Object Opcode | Sort-Object { if ($_.Name -eq 'copy') { 0 } else { 1 } } | ForEach-Object {
    [ordered]@{
        opcode = $_.Name
        occurrences = $_.Count
        atOrAboveInitialStackCount = @($_.Group | Where-Object AtOrAboveInitialStackCount).Count
    }
})
$summary = [ordered]@{
    schemaVersion = 1
    sourceLookup = [System.IO.Path]::GetFileName($LookupPath)
    sourceLookupSha256 = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
    scriptsArchiveSha256 = [string](@($lookup.archives | Where-Object { $_.name -ceq 'scripts.arc' } | Select-Object -First 1)[0].sha256)
    scriptFunctionTableSha256 = [string]$lookup.scriptFunctionTableSha256
    sourceSchemaVersion = [int]$lookup.schemaVersion
    scriptEntries = @($lookup.scripts).Count
    operandOccurrences = $rows.Count
    scriptEntriesWithOperandAtOrAboveInitialStackCount = @($atOrAbove | ForEach-Object { '{0}/{1}' -f $_.ScriptName, $_.StoredCrc } | Sort-Object -Unique).Count
    operandOccurrencesAtOrAboveInitialStackCount = $atOrAbove.Count
    perOpcode = $perOpcode
    interpretation = 'Numeric comparison only. The Copy reference describes a slot in the active VM stack counted from its top. This census does not emulate stack changes, resolve call arguments, or measure runtime frequency.'
}
$json = ConvertTo-Json -InputObject $summary -Depth 12
$OutputPath = [System.IO.Path]::GetFullPath($OutputPath)
$parent = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($parent)) { [System.IO.Directory]::CreateDirectory($parent) | Out-Null }
[System.IO.File]::WriteAllText($OutputPath, ($json + "`n"), [System.Text.UTF8Encoding]::new($false))
Write-Output $json
