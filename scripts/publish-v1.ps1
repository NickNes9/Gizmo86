[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string] $Version = '1.0.0',
    [switch] $Archive,
    [switch] $NoRestore
)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$output = Join-Path $root "artifacts/releases/Gizmo86-v$Version-win-x64"
$stage = Join-Path $root "artifacts/.release-staging/Gizmo86-v$Version-win-x64"
if ((Test-Path -LiteralPath $output) -or (Test-Path -LiteralPath $stage)) {
    throw 'Output or staging already exists. Choose an unused version.'
}
$rc = $Version -match '-rc\.(\d+)$'
if ($rc) {
    $number = $Matches[1]
    foreach ($extension in @('html','md')) {
        if (!(Test-Path -LiteralPath (Join-Path $root "docs/RC$number-PLAYTEST.$extension"))) {
            throw "Missing RC$number playtest checklist."
        }
    }
}
$releaseRoot = Join-Path $root 'artifacts/releases'
if ((Test-Path -LiteralPath $releaseRoot) -and
    (Get-ChildItem -LiteralPath $releaseRoot -Directory -Filter 'Gizmo86-v*-rc.*-win-x64' | Select-Object -First 1)) {
    & dotnet run --no-restore --project (Join-Path $root 'src/Gizmo86.Core.Tests') -- --filter-method '*RuntimeUpgradeRecognizesLatestLocalCandidateBeforeNextRelease'
    if ($LASTEXITCODE -ne 0) { throw 'Previous helper compatibility check failed.' }
}
New-Item -ItemType Directory -Path $stage | Out-Null
$desktop = Join-Path $stage 'Desktop'
$data = Join-Path $desktop 'Data'
New-Item -ItemType Directory -Path $desktop | Out-Null
$publishArgs = @('publish', (Join-Path $root 'src/Gizmo86.Next'), '-c', 'Release', '-r', 'win-x64',
    '--self-contained', 'true', '-p:DebugType=None', '-p:DebugSymbols=false', "-p:PathMap=$root=/_/", '-o', $data, "-p:Version=$Version")
if ($NoRestore) { $publishArgs += '--no-restore' }
& dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'Application publish failed.' }
& (Join-Path $root 'native/launcher/build.ps1') -OutputPath (Join-Path $desktop 'Gizmo86.exe')
$native = Join-Path $stage 'native'
& (Join-Path $root 'native/d3d9proxy/build.ps1') -OutputDir $native -OutputName 'gizmo86-d3d9-shim.dll'
Copy-Item -LiteralPath (Join-Path $native 'gizmo86-d3d9-shim.dll') -Destination $data
$readme = @"
Gizmo86 $Version â€” Windows x64

Extract the entire ZIP or open the Desktop folder. Run the root Gizmo86.exe with the Data folder beside it.
The .NET runtime is included. Select your own PC Pitfall installation in Gizmo86 and click Launch Pitfall.
Profile display overrides apply at launch and are restored on exit. Default profiles use the game's settings.
For release candidates, open PLAYTEST.html to record gameplay acceptance. Times are for local practice.
"@
[IO.File]::WriteAllText((Join-Path $desktop 'README.txt'), $readme)
Copy-Item -LiteralPath (Join-Path $root 'THIRD-PARTY-NOTICES.md') -Destination (Join-Path $desktop 'THIRD-PARTY-NOTICES.txt')
if ($rc) {
    foreach ($extension in @('html','md')) {
        Copy-Item -LiteralPath (Join-Path $root "docs/RC$number-PLAYTEST.$extension") -Destination (Join-Path $desktop "PLAYTEST.$extension")
    }
}
Get-ChildItem -LiteralPath $data -File -Filter '*.pdb' -Recurse | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName -Force
}
$manifestPath = Join-Path $desktop 'release-manifest.json'
$checksumPath = Join-Path $desktop 'checksums.sha256'
$files = @(Get-ChildItem -LiteralPath $desktop -File -Recurse | Sort-Object FullName | ForEach-Object {
    @{ path = [IO.Path]::GetRelativePath($desktop, $_.FullName).Replace('\','/'); bytes = $_.Length; sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() }
})
$manifest = @{format='gizmo86-windows-release'; schemaVersion=1; version=$Version; runtime='win-x64'; framework='net10.0-windows'; selfContained=$true; executable='Gizmo86.exe'; application='Data/Gizmo86.Desktop.exe'; builtAtUtc=[DateTime]::UtcNow.ToString('o'); files=$files}
[IO.File]::WriteAllText($manifestPath, ($manifest | ConvertTo-Json -Depth 6))
$lines = @(Get-ChildItem -LiteralPath $desktop -File -Recurse | Sort-Object FullName | ForEach-Object {
    '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), [IO.Path]::GetRelativePath($desktop, $_.FullName).Replace('\','/')
})
[IO.File]::WriteAllText($checksumPath, ($lines -join "`n") + "`n")
& (Join-Path $root 'scripts/verify-v1-release.ps1') -PackagePath $desktop
if ($Archive) {
    $zip = Join-Path $stage "Gizmo86-v$Version-win-x64.zip"
    Compress-Archive -Path (Join-Path $desktop '*') -DestinationPath $zip
    & (Join-Path $root 'scripts/verify-v1-release.ps1') -PackagePath $zip
}
New-Item -ItemType Directory -Path $output | Out-Null
Move-Item -LiteralPath $desktop -Destination $output
if ($Archive) { Move-Item -LiteralPath $zip -Destination $output }
Write-Output $output
