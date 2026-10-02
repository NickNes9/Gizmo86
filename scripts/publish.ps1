<# .SYNOPSIS
    Publishes a single-file, self-contained executable into artifacts/.

.DESCRIPTION
    The Desktop app cannot be copied out of bin\ on its own: Avalonia needs ~35
    managed assemblies plus native Skia libraries under runtimes\. This bundles
    them into one file so the exe can be moved somewhere and run.

    Self-contained by default so the exe runs on any supported PC with no
    separate .NET runtime install (the runtime is packed into the single file).
    Framework-dependent publish is a one-flag change to the arguments below.

.PARAMETER Target
    Cli, Desktop, or All (default).
    All publishes Cli first, then Desktop.
#>
[CmdletBinding()]
param(
    [ValidateSet('Cli', 'Desktop', 'All')]
    [string] $Target = 'All',
    [ValidateSet('win-x64', 'win-arm64')]
    [string] $RuntimeIdentifier = 'win-x64'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot 'Gizmo86.sln'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'dotnet was not found on PATH. Install the SDK matching the target framework first.'
}

# Stage 1 supports Windows only. Use an explicit RID so the result is reproducible.
if ([Environment]::OSVersion.Platform -ne [PlatformID]::Win32NT) {
    throw 'This release publishes Windows executables only.'
}

# Desktop needs its native libraries extracted at runtime or Skia fails to load.
$targets = switch ($Target) {
    'Cli' { @('Cli') }
    'Desktop' { @('Desktop') }
    'All' { @('Cli', 'Desktop') }
}

$published = foreach ($name in $targets) {
    $projectDirectory = Join-Path (Join-Path $repoRoot 'src') "Gizmo86.$name"
    $project = Join-Path $projectDirectory "Gizmo86.$name.csproj"
    if (-not (Test-Path -LiteralPath $project)) {
        throw "Project not found for target '$name': $project"
    }

    $output = Join-Path (Join-Path (Join-Path (Join-Path $repoRoot 'artifacts') 'publish') $name) $runtimeIdentifier
    if (Test-Path -LiteralPath $output) {
        # Verify the resolved target stays under this repository's generated publish directory.
        $publishRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts/publish')) + [IO.Path]::DirectorySeparatorChar
        $resolvedOutput = [IO.Path]::GetFullPath($output)
        if (-not $resolvedOutput.StartsWith($publishRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clear output outside artifacts/publish: $resolvedOutput"
        }
        Remove-Item -LiteralPath $output -Recurse -Force
    }

    $arguments = @(
        'publish', $project
        '--configuration', 'Release'
        '--runtime', $runtimeIdentifier
        '--self-contained', 'true'
        '-p:PublishSingleFile=true'
        # Native symbol files for reference assemblies are pruned after publish
        # instead; see below.
        '-p:DebugType=none'
        '-p:AllowedReferenceRelatedFileExtensions=none'
        '--output', $output
        '--nologo'
    )
    if ($name -eq 'Desktop') {
        $arguments += '-p:IncludeNativeLibrariesForSelfExtract=true'
    }

    # Captured rather than streamed: dotnet's build chatter would otherwise land in
    # this script's output pipeline and corrupt the summary table below. It is only
    # interesting when the publish fails.
    $publishOutput = & dotnet @arguments 2>&1 | Out-String
    if ($LASTEXITCODE -ne 0) {
        throw "Publish failed for '$name' with exit code $LASTEXITCODE.`n$publishOutput"
    }

    $exe = Join-Path $output "Gizmo86.$name.exe"
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "Publish reported success but no executable was produced at $exe"
    }

    $file = Get-Item -LiteralPath $exe

    # The SkiaSharp and HarfBuzz packages ship native .pdb symbol files as runtimes/
    # assets, which the SDK copies regardless of DebugType or
    # AllowedReferenceRelatedFileExtensions. They are never loaded at runtime, and
    # together they are larger than the executable, so they are pruned here rather
    # than published.
    $symbols = @(Get-ChildItem -LiteralPath $output -Filter '*.pdb' -File)
    foreach ($symbol in $symbols) {
        Remove-Item -LiteralPath $symbol.FullName -Force
    }

    # The display shim has to sit BESIDE the executable, not inside it. It is loaded by
    # name by the game, from the game's own folder, and a single-file bundle cannot
    # provide that - so it is staged after publish under a different name than the one the
    # game expects, and the app copies it into place with the name d3d9.dll only when the
    # user switches modern graphics on.
    $shimStaged = $false
    if ($name -eq 'Desktop') {
        $shimBuild = Join-Path $repoRoot 'native/d3d9proxy'
        $shimDll = Join-Path $shimBuild 'out/d3d9.dll'
        if (-not (Test-Path -LiteralPath $shimDll)) {
            $shimScript = Join-Path $shimBuild 'build.ps1'
            if (-not (Test-Path -LiteralPath $shimScript)) {
                throw "The display shim is not built and native/d3d9proxy/build.ps1 is missing: $shimBuild"
            }
            Write-Output "Building the display shim first (native/d3d9proxy/build.ps1)…"
            & $shimScript | Out-Null
        }
        if (-not (Test-Path -LiteralPath $shimDll)) {
            throw "The display shim build did not produce $shimDll. See native/d3d9proxy/build.ps1."
        }
        # Verify it is the 32-bit binary: it loads into a 32-bit game, and an x64 build
        # would be rejected by the loader at the worst possible moment.
        $shimBytes = [IO.File]::ReadAllBytes($shimDll)
        $shimPe = [BitConverter]::ToInt32($shimBytes, 0x3C)
        $shimMachine = [BitConverter]::ToUInt16($shimBytes, $shimPe + 4)
        if ($shimMachine -ne 0x14C) {
            throw ("The display shim is not 32-bit (PE machine 0x{0:X}). It loads into a " +
                   "32-bit game and would fail to load.") -f $shimMachine
        }

        Copy-Item -LiteralPath $shimDll -Destination (Join-Path $output 'gizmo86-d3d9-shim.dll') -Force
        $shimStaged = $true
    }

    # Anything else beside the exe means the bundle did not fully collapse. The shim is the
    # one deliberate exception, so it is excluded by name rather than by loosening the check.
    $shimName = 'gizmo86-d3d9-shim.dll'
    $strays = @(Get-ChildItem -LiteralPath $output -File |
        Where-Object { $_.FullName -ne $file.FullName -and $_.Name -ne $shimName })

    [pscustomobject]@{
        Target = $name
        Executable = $file.FullName
        SizeMB = [math]::Round($file.Length / 1MB, 2)
        PrunedSymbols = $symbols.Count
        ShimStaged = $shimStaged
        StrayFiles = $strays.Count
    }
}

$published | Format-Table -AutoSize

$strayTotal = ($published | Measure-Object -Property StrayFiles -Sum).Sum
Write-Output ''
Write-Output "Runtime identifier : $runtimeIdentifier"
Write-Output 'Requires           : none - the .NET 10 runtime is packed into the executable (self-contained).'
if ($strayTotal -gt 0) {
    Write-Warning "$strayTotal unexpected file(s) beside the executable; the bundle did not fully collapse."
}
