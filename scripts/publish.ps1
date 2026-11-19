[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string] $Version = '1.0.0'
)

$ErrorActionPreference = 'Stop'
$officialPublisher = Join-Path $PSScriptRoot 'publish-v1.ps1'
if (-not (Test-Path -LiteralPath $officialPublisher)) {
    throw "The official V1 publisher is missing: $officialPublisher"
}

& $officialPublisher -Version $Version
