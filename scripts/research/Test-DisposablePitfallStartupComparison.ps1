<#
.SYNOPSIS
Checks a clean disposable Pitfall stock/helper comparison without launching either game.
.DESCRIPTION
The manifest is read only as a set of expected hashes and data totals. Paths in it
are not used; the two folders must be siblings of the manifest under verification
artifacts. Keep previous results before creating a fresh comparison. This checks
disk contents only, not module initialization, startup, focus, or clean exit.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$FixtureRoot,
    [switch]$CheckDataHashes
)
$ErrorActionPreference = 'Stop'
function RegularItem([string]$Path, [bool]$Directory) {
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -ne $Directory -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected ordinary fixture item: $Path"
    }
    return $item
}
function Inventory([IO.DirectoryInfo]$Directory) {
    $map = [Collections.Generic.Dictionary[string,IO.FileInfo]]::new([StringComparer]::OrdinalIgnoreCase)
    $pending = [Collections.Generic.Stack[IO.DirectoryInfo]]::new()
    $pending.Push($Directory)
    while ($pending.Count -gt 0) {
        foreach ($item in (Get-ChildItem -LiteralPath $pending.Pop().FullName -Force)) {
            if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Link in fixture data: $($item.FullName)" }
            if ($item.PSIsContainer) { $pending.Push($item); continue }
            $relative = [IO.Path]::GetRelativePath($Directory.FullName, $item.FullName)
            if ($item.Name -match '(?i)\.(sav|save|dmp)$') { throw "Player data or dump in fixture: $relative" }
            $map.Add($relative, $item)
        }
    }
    return ,$map
}
function MatchHash([string]$Path, [string]$Expected) {
    if ($Expected -notmatch '^[A-Fa-f0-9]{64}$') { throw "Missing expected hash for $Path" }
    $actual = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash
    if ($actual -ne $Expected) { throw "SHA-256 mismatch: $Path" }
    return $actual
}

$parent = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../artifacts/verification')).ProviderPath
$root = RegularItem ((Resolve-Path -LiteralPath $FixtureRoot).ProviderPath) $true
if ($root.Parent.FullName -ne $parent) { throw 'Fixture must be an immediate child of this source tree verification directory.' }
$manifest = RegularItem (Join-Path $root.FullName 'fixture-manifest.json') $false
$m = Get-Content -LiteralPath $manifest.FullName -Raw | ConvertFrom-Json
if ($m.format -ne 'rc170-kbhook-ab-fixture') { throw 'Unrecognized fixture manifest format.' }
$exe = 'PITFALL The Lost Expedition.exe'
$shared = @($exe,'KBhook.dll','binkw32.dll','data')
$extras = @('d3d9.dll','gizmo86-d3d9.ini')
$trees = @{}
$bink = $null
foreach ($variant in @('Game-stock','Game-helper')) {
    $base = (RegularItem (Join-Path $root.FullName $variant) $true).FullName
    $names = @(Get-ChildItem -LiteralPath $base -Force | ForEach-Object Name)
    $expected = if ($variant -eq 'Game-stock') { $shared } else { $shared + $extras }
    $delta = @(Compare-Object -ReferenceObject $expected -DifferenceObject $names)
    if ($delta.Count) { throw "Non-matching $variant root: $(($delta | ForEach-Object { $_.SideIndicator + $_.InputObject }) -join ', ')" }
    foreach ($file in ($expected | Where-Object { $_ -ne 'data' })) { $null = RegularItem (Join-Path $base $file) $false }
    $null = MatchHash (Join-Path $base $exe) $m.gameExeSha256
    $null = MatchHash (Join-Path $base 'KBhook.dll') $m.kbhookSha256
    $b = (Get-FileHash -LiteralPath (Join-Path $base 'binkw32.dll') -Algorithm SHA256).Hash
    if ($bink -and $bink -ne $b) { throw 'Bink differs between variants.' }
    $bink = $b
    if ($variant -eq 'Game-helper') {
        $null = MatchHash (Join-Path $base 'd3d9.dll') $m.helperShimSha256
        $null = MatchHash (Join-Path $base 'gizmo86-d3d9.ini') $m.helperConfigSha256
    }
    $trees[$variant] = Inventory (RegularItem (Join-Path $base 'data') $true)
}
$a = $trees['Game-stock']; $b = $trees['Game-helper']
if ($a.Count -le 0 -or $a.Count -ne $m.stockDataFiles -or $b.Count -ne $m.helperDataFiles -or $a.Count -ne $b.Count) { throw 'Data inventory count does not match the manifest.' }
$bytes = 0L
foreach ($rel in $a.Keys) {
    if (!$b.ContainsKey($rel) -or $a[$rel].Length -ne $b[$rel].Length) { throw "Data path/size differs: $rel" }
    $bytes += $a[$rel].Length
    if ($CheckDataHashes) {
        $actual = (Get-FileHash -LiteralPath $a[$rel].FullName).Hash
        $null = MatchHash $b[$rel].FullName $actual
    }
}
if ($bytes -ne $m.stockDataBytes -or $bytes -ne $m.helperDataBytes) { throw 'Data total bytes do not match the manifest.' }
$mode = if ($CheckDataHashes) { 'matching names, sizes, and per-file SHA-256' } else { 'matching names and sizes (data hashes not checked)' }
"PASS disk-only preflight: $($a.Count) data files in each case, $mode; game, KBhook, and Bink match, exact helper and config only in helper case. Nothing launched."
