[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$LookupPath,
    [Parameter(Mandatory = $true)][string]$EventMapPath,
    [Parameter(Mandatory = $true)][string]$OutputPath
)

$ErrorActionPreference = 'Stop'
$LookupPath = [IO.Path]::GetFullPath($LookupPath)
$EventMapPath = [IO.Path]::GetFullPath($EventMapPath)
$OutputPath = [IO.Path]::GetFullPath($OutputPath)
foreach ($path in @($LookupPath, $EventMapPath)) {
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Required input not found: $path" }
}
$lookup = Get-Content -LiteralPath $LookupPath -Raw | ConvertFrom-Json
$eventMap = Get-Content -LiteralPath $EventMapPath -Raw | ConvertFrom-Json
if ($lookup.schemaVersion -lt 17) { throw 'Use a schema-17-or-newer asset lookup.' }
$lookupHash = (Get-FileHash -LiteralPath $LookupPath -Algorithm SHA256).Hash
$matchedSource = @($eventMap.sourceArtifacts | Where-Object { $_.sha256 -ieq $lookupHash })
if ($matchedSource.Count -ne 1) { throw 'The event map does not fingerprint this exact asset lookup; refresh its sourceArtifacts first.' }

$rows = foreach ($candidate in $eventMap.candidates) {
    foreach ($evidence in $candidate.staticEvidence) {
        $callers = @($evidence.scriptCallers | Where-Object { -not [string]::IsNullOrWhiteSpace($_) })
        if ($callers.Count -eq 0) { $callers = @('') }
        foreach ($callerName in $callers) {
            $script = if ($callerName) {
                $lookup.scripts | Where-Object { $_.name -ieq $callerName } | Select-Object -First 1
            } else { $null }
            $literals = if ($script) { @($script.initialStackStrings) } else { @() }
            $matchingCalls = if ($script) {
                @($script.calls | Where-Object { $_.IndexOf($evidence.symbol, [StringComparison]::OrdinalIgnoreCase) -ge 0 })
            } else { @() }
            [pscustomobject][ordered]@{
                EventKind = $candidate.eventKind
                EventLabel = $candidate.label
                CandidateSymbol = $evidence.symbol
                CallerScript = $callerName
                CallerFoundInLookup = [bool]$script
                MatchingCallRows = $matchingCalls.Count
                MatchingCallText = ($matchingCalls -join ' | ')
                InitialStackStringCount = $literals.Count
                InitialStackStringsJson = ConvertTo-Json -InputObject $literals -Compress -Depth 4
                EvidenceScope = 'Script-wide context only; strings are not mapped to call operands.'
            }
        }
    }
}

$parent = Split-Path -Parent $OutputPath
if (-not [string]::IsNullOrWhiteSpace($parent)) { New-Item -ItemType Directory -Path $parent -Force | Out-Null }
$csv = @($rows | ConvertTo-Csv -NoTypeInformation)
[IO.File]::WriteAllLines($OutputPath, $csv, [Text.UTF8Encoding]::new($false))
Write-Output "Wrote $OutputPath"
Write-Output "Evidence rows: $($rows.Count); lookup SHA-256: $lookupHash"
Write-Output "Every string is labeled script-wide context, not a resolved VM call argument."
