[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$')]
    [string]$Version = '1.0.0',
    [switch]$Archive,
    [switch]$CutsceneTrace
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$releaseRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts/releases'))
$packageName = "Gizmo86-v$Version-win-x64"
$packageRoot = Join-Path $releaseRoot $packageName
$archivePath = Join-Path $packageRoot "$packageName.zip"
$desktopPath = Join-Path $packageRoot 'Desktop'
$packageForDistribution = $Archive -or $Version -notmatch '-rc\.'
$stageRoot = [IO.Path]::GetFullPath((Join-Path (Join-Path $repoRoot 'artifacts/.release-staging') $packageName))
$payload = Join-Path $stageRoot 'payload'
$shimOutput = Join-Path $stageRoot 'shim'
$buildOutput = Join-Path $stageRoot 'build-output'

if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    throw 'The V1 release package must be built on Windows.'
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'The .NET SDK pinned in global.json is required.'
}
if (Test-Path -LiteralPath $packageRoot) {
    throw "Release output already exists; choose a new version or inspect it first: $packageRoot"
}
if (Test-Path -LiteralPath $stageRoot) {
    throw "Release staging already exists; preserve it for inspection: $stageRoot"
}

New-Item -ItemType Directory -Path $releaseRoot -Force | Out-Null
New-Item -ItemType Directory -Path $payload -Force | Out-Null
New-Item -ItemType Directory -Path $shimOutput -Force | Out-Null
$completed = $false
try {
    $shimBuild = Join-Path $repoRoot 'native/d3d9proxy/build.ps1'
    if ($CutsceneTrace) {
        & $shimBuild -OutputDir $shimOutput -OutputName 'gizmo86-d3d9-shim.dll' -ShadowTrace -StClaireSceneTrace | Out-Null
    } else {
        & $shimBuild -OutputDir $shimOutput -OutputName 'gizmo86-d3d9-shim.dll' | Out-Null
    }
    $shimPath = Join-Path $shimOutput 'gizmo86-d3d9-shim.dll'
    if (-not (Test-Path -LiteralPath $shimPath)) { throw 'The 32-bit display helper was not built.' }

    $project = Join-Path $repoRoot 'src/Gizmo86.Next/Gizmo86.Next.csproj'
    $publishArguments = @(
        'publish', $project,
        '--configuration', 'Release',
        '--runtime', 'win-x64',
        '--self-contained', 'true',
        '--output', $payload,
        "-p:Version=$Version",
        "-p:BaseOutputPath=$($buildOutput.TrimEnd('\') + '\')",
        '-p:PublishSingleFile=false',
        '-p:PublishTrimmed=false',
        '-p:DebugType=none',
        "-p:DisplayHelperPath=$shimPath",
        '--nologo'
    )
    $publishOutput = & dotnet @publishArguments 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) { throw "Windows publish failed:`n$publishOutput" }
    if (-not (Test-Path -LiteralPath (Join-Path $payload 'Gizmo86.exe'))) {
        throw 'Publish succeeded but did not produce the official Gizmo86.exe.'
    }
    if (-not (Test-Path -LiteralPath (Join-Path $payload 'gizmo86-d3d9-shim.dll'))) {
        throw 'Publish did not include the optional display helper.'
    }

    @'
Gizmo86 V1 — Windows x64

Extract this complete folder, then run Gizmo86.exe. Do not move individual DLLs out of the folder.
This package includes the .NET runtime and does not need a separate .NET installation.

The Files > Assets model viewport uses OpenGL hardware rendering when a supported GPU driver is
available. If OpenGL cannot be initialized, it falls back to the software preview. Model bounds
and a few diagnostic overlays still use the software renderer.

Select your PC Pitfall installation and click Launch Pitfall. Gizmo applies your settings
and prepares the included 32-bit display helper before starting the game. The Apply now
button is available if you want to save settings without launching.

Gameplay statistics are observational. Jump and strike entries can be missed if shorter than the
read interval. Hit and health changes are sampled and do not prove cause. Enemy defeats are
counted from dead-flag transitions on recognized combat enemy types; scripted or environmental
deaths may be included, and a short-lived transition can be missed between scans.
'@ | Set-Content -LiteralPath (Join-Path $payload 'README.txt') -Encoding utf8

    $nugetRoot = Join-Path $env:USERPROFILE '.nuget/packages'
    $licenseInputs = @(
        @{ Name = 'NAudio 2.2.1 (MIT)'; Path = 'naudio/2.2.1/license.txt' },
        @{ Name = 'OpenTK 4.9.3 (MIT)'; Path = $null },
        @{ Name = 'SkiaSharp 3.119.4 (MIT)'; Path = 'skiasharp/3.119.4/LICENSE.txt' },
        @{ Name = 'SkiaSharp native assets (MIT)'; Path = 'skiasharp.nativeassets.win32/3.119.4/LICENSE.txt' },
        @{ Name = 'SkiaSharp native assets (third-party notices)'; Path = 'skiasharp.nativeassets.win32/3.119.4/THIRD-PARTY-NOTICES.txt' }
    )
    $notice = [Text.StringBuilder]::new()
    [void]$notice.AppendLine('THIRD-PARTY NOTICES')
    [void]$notice.AppendLine('')
    foreach ($licenseSpec in $licenseInputs) {
        [void]$notice.AppendLine("===== $($licenseSpec.Name) =====")
        if ($licenseSpec.Path) {
            $licensePath = Join-Path $nugetRoot $licenseSpec.Path
            if (-not (Test-Path -LiteralPath $licensePath)) { throw "Required third-party license is missing: $licensePath" }
            [void]$notice.AppendLine([IO.File]::ReadAllText($licensePath))
        } else {
            [void]$notice.AppendLine(@'
MIT License

Copyright (c) 2025 Team OpenTK

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
'@)
        }
        [void]$notice.AppendLine('')
    }
    [IO.File]::WriteAllText((Join-Path $payload 'THIRD-PARTY-NOTICES.txt'), $notice.ToString(), [Text.UTF8Encoding]::new($false))

    # Native SkiaSharp packages carry a very large PDB that is not loaded by the
    # app. Remove symbols recursively before manifest/checksum generation so the
    # downloadable package contains only runtime files.
    $symbols = @(Get-ChildItem -LiteralPath $payload -File -Recurse -Filter '*.pdb')
    foreach ($symbol in $symbols) { Remove-Item -LiteralPath $symbol.FullName -Force }

    if ($Version -match '-rc\.([0-9]+)$') {
        $checklist = Join-Path $repoRoot "docs/RC$($Matches[1])-PLAYTEST.md"
        if (Test-Path -LiteralPath $checklist -PathType Leaf) {
            Copy-Item -LiteralPath $checklist -Destination (Join-Path $payload 'PLAYTEST.md')
        }
        $interactiveChecklist = Join-Path $repoRoot "docs/RC$($Matches[1])-PLAYTEST.html"
        if (Test-Path -LiteralPath $interactiveChecklist -PathType Leaf) {
            Copy-Item -LiteralPath $interactiveChecklist -Destination (Join-Path $payload 'PLAYTEST.html')
        }
    }

    $files = @(Get-ChildItem -LiteralPath $payload -File -Recurse | Sort-Object FullName | ForEach-Object {
        [pscustomobject]@{
            path = [IO.Path]::GetRelativePath($payload, $_.FullName).Replace('\', '/')
            bytes = $_.Length
            sha256 = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    })
    $manifest = [ordered]@{
        format = 'gizmo86-windows-release'
        schemaVersion = 1
        version = $Version
        runtime = 'win-x64'
        framework = 'net10.0-windows'
        selfContained = $true
        executable = 'Gizmo86.exe'
        builtAtUtc = [DateTimeOffset]::UtcNow.ToString('O')
        files = $files
    }
    $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $payload 'release-manifest.json') -Encoding utf8

    $checksums = @(Get-ChildItem -LiteralPath $payload -File -Recurse | Sort-Object FullName | ForEach-Object {
        $relative = [IO.Path]::GetRelativePath($payload, $_.FullName).Replace('\', '/')
        "$( (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() )  $relative"
    })
    $checksums | Set-Content -LiteralPath (Join-Path $payload 'checksums.sha256') -Encoding ascii

    New-Item -ItemType Directory -Path $packageRoot | Out-Null
    if (-not $packageForDistribution) {
        # The payload is already complete. Place it directly in the runnable folder.
        Move-Item -LiteralPath $payload -Destination $desktopPath
        $completed = $true
        Write-Output "Created $(Join-Path $desktopPath 'Gizmo86.exe')"
        Write-Output "Included files: $((Get-ChildItem -LiteralPath $desktopPath -File -Recurse).Count)"
        return
    }
    Compress-Archive -Path (Join-Path $payload '*') -DestinationPath $archivePath -CompressionLevel Optimal
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        if ($null -eq $zip.GetEntry('Gizmo86.exe') -or $null -eq $zip.GetEntry('release-manifest.json') -or
            $null -eq $zip.GetEntry('checksums.sha256')) {
            throw 'The release archive is missing a required root file.'
        }
        if ($zip.Entries | Where-Object { $_.FullName.EndsWith('.pdb', [StringComparison]::OrdinalIgnoreCase) }) {
            throw 'The release archive unexpectedly contains debug-symbol files.'
        }
    }
    finally { $zip.Dispose() }

    $completed = $true
    Write-Output "Created $archivePath"
    Write-Output "Included files: $((Get-ChildItem -LiteralPath $payload -File -Recurse).Count)"
}
finally {
    if ($completed -and (Test-Path -LiteralPath $stageRoot)) {
        $stagePrefix = [IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts/.release-staging')) + [IO.Path]::DirectorySeparatorChar
        $resolvedStage = [IO.Path]::GetFullPath($stageRoot)
        if (-not $resolvedStage.StartsWith($stagePrefix, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to remove staging outside artifacts/.release-staging: $resolvedStage"
        }
        Remove-Item -LiteralPath $resolvedStage -Recurse -Force
    }
    if ($completed -and $Version -match '-rc\.\d+$') {
        try { & (Join-Path $PSScriptRoot 'prune-release-candidates.ps1') }
        catch { Write-Warning "Could not prune older release candidates: $($_.Exception.Message)" }
    }
}
