[CmdletBinding()]
param(
    [string]$LookupPath,
    [string]$OutputDirectory
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
if ([string]::IsNullOrWhiteSpace($LookupPath)) {
    $LookupPath = Join-Path $repoRoot 'artifacts\research\game-asset-lookup-20261025-script-resource-keys\asset-function-lookup.json'
}
if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot 'docs\data'
}
$LookupPath = [System.IO.Path]::GetFullPath($LookupPath)
$OutputDirectory = [System.IO.Path]::GetFullPath($OutputDirectory)
if (-not (Test-Path -LiteralPath $LookupPath -PathType Leaf)) {
    throw "Asset lookup snapshot not found: $LookupPath"
}

$lookup = Get-Content -Raw -LiteralPath $LookupPath | ConvertFrom-Json
if ($null -eq $lookup.scripts -or $lookup.scripts.Count -eq 0) {
    throw "Lookup has no decoded script records: $LookupPath"
}
$lookupHash = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash.ToLowerInvariant()
$lookupRelativePath = if ($LookupPath.StartsWith($repoRoot.TrimEnd('\') + '\', [System.StringComparison]::OrdinalIgnoreCase)) {
    $LookupPath.Substring($repoRoot.TrimEnd('\').Length + 1).Replace('\', '/')
} else {
    $LookupPath
}

function Write-Utf8Csv([string]$Path, [object[]]$Rows) {
    $csv = @($Rows | ConvertTo-Csv -NoTypeInformation) -join "`r`n"
    [System.IO.File]::WriteAllText($Path, $csv + "`r`n", [System.Text.UTF8Encoding]::new($false))
}

$labels = @(
    'Exit', 'Copy', 'Create', 'Global', 'GlobalExt', 'Pop', 'Cond', 'Jump',
    'Call', 'Unknown 0x9', 'Unknown 0xA', 'Unknown 0xB', 'NopC reference label',
    'Unknown 0xD', 'Unknown 0xE', 'Unknown 0xF'
)
$logicalCounts = [long[]]::new(16)
$extensionCounts = [long[]]::new(16)
$logicalInstructionCount = 0L
$encodedWordCount = 0L
$instructionPattern = [regex]::new(
    '^\s*\d{4}\s+@0x[0-9A-Fa-f]{8}\s+.*?\[raw (?<first>[0-9A-Fa-f]{8})(?: (?<second>[0-9A-Fa-f]{8}))?',
    [System.Text.RegularExpressions.RegexOptions]::CultureInvariant)

foreach ($script in $lookup.scripts) {
    foreach ($line in ([string]$script.disassembly -split "`r?`n")) {
        $matchRecord = $instructionPattern.Match($line)
        if (-not $matchRecord.Success) { continue }

        $firstWord = $matchRecord.Groups['first'].Value
        $opcode = [Convert]::ToInt32($firstWord.Substring(7, 1), 16)
        $logicalCounts[$opcode]++
        $logicalInstructionCount++
        $encodedWordCount++

        if ($matchRecord.Groups['second'].Success) {
            $extensionWord = $matchRecord.Groups['second'].Value
            $extensionOpcode = [Convert]::ToInt32($extensionWord.Substring(7, 1), 16)
            $extensionCounts[$extensionOpcode]++
            $encodedWordCount++
        }
    }
}

$rows = for ($opcode = 0; $opcode -lt 16; $opcode++) {
    $logical = $logicalCounts[$opcode]
    $extensions = $extensionCounts[$opcode]
    [pscustomobject][ordered]@{
        opcode = ('0x{0:X}' -f $opcode)
        label = $labels[$opcode]
        logicalInstructionCount = $logical
        extensionWordCount = $extensions
        encodedWordCount = $logical + $extensions
        observedInCorpus = (($logical + $extensions) -gt 0)
        scope = 'Logical instruction rows; Global continuation words counted separately.'
        sourceSnapshot = $lookupRelativePath
        sourceSha256 = $lookupHash
    }
}

if (-not (Test-Path -LiteralPath $OutputDirectory -PathType Container)) {
    New-Item -ItemType Directory -Path $OutputDirectory -Force | Out-Null
}
$csvPath = Join-Path $OutputDirectory 'pc-script-opcode-census.csv'
$manifestPath = Join-Path $OutputDirectory 'pc-script-opcode-census-manifest.json'
Write-Utf8Csv $csvPath @($rows)

$manifest = [ordered]@{
    schemaVersion = 1
    generatedAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
    platform = 'PC'
    sourceSnapshot = $lookupRelativePath
    sourceSha256 = $lookupHash
    decodedScriptCount = $lookup.scripts.Count
    logicalInstructionCount = $logicalInstructionCount
    encodedInstructionWordCount = $encodedWordCount
    opcodeRows = $rows.Count
    extensionWordsAreNotLogicalInstructions = $true
    csv = 'pc-script-opcode-census.csv'
}
[System.IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 5) + "`r`n", [System.Text.UTF8Encoding]::new($false))

Write-Output "Decoded scripts: $($manifest.decodedScriptCount)"
Write-Output "Logical instruction rows: $logicalInstructionCount"
Write-Output "Encoded instruction words including extensions: $encodedWordCount"
Write-Output "Wrote: $csvPath"
Write-Output "Wrote: $manifestPath"
