[CmdletBinding()]
param(
    [ValidateRange(1, 3)]
    [int]$Keep = 3
)

$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../artifacts/releases'))
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
foreach ($path in @($repo, (Join-Path $repo 'artifacts'), $root)) {
    $directory = Get-Item -LiteralPath $path
    if (-not $directory.PSIsContainer -or ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Release retention requires an ordinary local directory: $path"
    }
}

$candidates = @(
    foreach ($folder in Get-ChildItem -LiteralPath $root -Directory) {
        if ($folder.Name -cmatch '^Gizmo86-v(\d+\.\d+\.\d+)-rc\.(\d+)-win-x64$') {
            [pscustomobject]@{ Folder = $folder; Version = [version]$Matches[1]; Candidate = [int]$Matches[2] }
        }
    }
)
$ordered = @($candidates | Sort-Object -Property Version, Candidate -Descending)
$expired = @($ordered | Select-Object -Skip $Keep)
foreach ($entry in $expired) {
    $target = [IO.Path]::GetFullPath($entry.Folder.FullName)
    if ([IO.Path]::GetDirectoryName($target) -ne $root -or
        ($entry.Folder.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Release candidate is outside the expected folder or is a link: $target"
    }
}
foreach ($entry in $expired) {
    Remove-Item -LiteralPath $entry.Folder.FullName -Recurse -Force
}
Write-Output "Removed $($expired.Count) older release candidates. Kept $([Math]::Min($Keep, $ordered.Count))."
