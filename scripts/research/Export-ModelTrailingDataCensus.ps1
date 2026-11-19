[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$LookupPath,
    [Parameter(Mandatory)][string]$ModelPayloadDirectory,
    [Parameter(Mandatory)][string]$OutputPath,
    [ValidateRange(1,256)][int]$SuffixByteCount = 20
)

$ErrorActionPreference = 'Stop'
$lookupFile = (Resolve-Path -LiteralPath $LookupPath).Path
$payloadDirectory = (Resolve-Path -LiteralPath $ModelPayloadDirectory).Path
$lookup = Get-Content -LiteralPath $lookupFile -Raw | ConvertFrom-Json
$lookupSha256 = (Get-FileHash -LiteralPath $lookupFile -Algorithm SHA256).Hash.ToLowerInvariant()
$modelsArchive = @($lookup.archives | Where-Object name -eq 'models.arc') | Select-Object -First 1
if ($null -eq $modelsArchive) { throw "Lookup does not fingerprint models.arc: $lookupFile" }

$rows = foreach ($file in (Get-ChildItem -LiteralPath $payloadDirectory -File | Sort-Object Name)) {
    $matches = @($lookup.models | Where-Object { $_.name -eq $file.Name -or $_.name -eq $file.BaseName })
    if ($matches.Count -ne 1) { throw "Expected one lookup row for '$($file.Name)', found $($matches.Count)." }
    $model = $matches[0]
    $payload = [IO.File]::ReadAllBytes($file.FullName)
    if ($payload.LongLength -ne [long]$model.size) {
        throw "Size mismatch for '$($model.name)': lookup=$($model.size), extracted=$($payload.LongLength)."
    }
    if ($null -eq $model.trailingByteCount) { throw "Lookup lacks trailingByteCount for '$($model.name)'." }
    $tailLength = [long]$model.trailingByteCount
    if ($tailLength -lt 0 -or $tailLength -gt $payload.LongLength) {
        throw "Invalid trailing byte count for '$($model.name)': $tailLength."
    }
    $parsedByteCount = $payload.LongLength - $tailLength
    if ($tailLength -gt 0) {
        $tail = [byte[]]$payload[[int]$parsedByteCount..($payload.Length - 1)]
        $suffixLength = [Math]::Min($SuffixByteCount, $tail.Length)
        $suffix = [Convert]::ToHexString($tail[($tail.Length - $suffixLength)..($tail.Length - 1)])
        $tailSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($tail)).ToLowerInvariant()
    } else {
        $suffix = ''
        $tailSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([byte[]]@())).ToLowerInvariant()
    }
    [pscustomobject]@{
        ModelName = $model.name
        PayloadBytes = $payload.LongLength
        ParsedGeometryBytes = $parsedByteCount
        OpaqueTrailingBytes = $tailLength
        PayloadSha256 = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($payload)).ToLowerInvariant()
        TailSha256 = $tailSha256
        TailSuffixHex = $suffix
        LookupSha256 = $lookupSha256
        ModelsArcSha256 = $modelsArchive.sha256
    }
}

$outputFullPath = [IO.Path]::GetFullPath($OutputPath)
$outputDirectory = [IO.Path]::GetDirectoryName($outputFullPath)
if (-not [IO.Directory]::Exists($outputDirectory)) { [IO.Directory]::CreateDirectory($outputDirectory) | Out-Null }
$rows | Export-Csv -LiteralPath $outputFullPath -NoTypeInformation -Encoding utf8
Write-Output "Wrote $($rows.Count) fingerprint rows to $outputFullPath"