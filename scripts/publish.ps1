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
    [string] $RuntimeIdentifier = 'win-x64',
    # Payload version, used as the output subfolder so builds sit side by side instead of
    # overwriting each other. Defaults to the contents of the VERSION file at the repo root.
    [string] $Version = '',
    # Clears the output folder before publishing. Off by default: leaving the folder in place
    # is what lets an update replace only the files it actually changes. Pass this when a
    # dependency has been removed and its old copy would otherwise linger.
    [switch] $Clean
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

# The payload lives in its own versioned subfolder: artifacts/publish/<name>/<rid>/<version>/.
#
# This is the subfoldering that is actually available to us, and it is worth being precise about
# why the obvious alternative is not. The .NET host resolves assemblies through the paths listed
# in <app>.deps.json, which for a self-contained build names every one of the ~174 framework
# files. Shuffling those into tidy subfolders after publish would break the host, so the files
# stay flat in the payload root. What we can control is the layer above: a build lands in its own
# folder, builds sit side by side, and an update is a new folder rather than an overwrite.
#
# Nothing here is packaging yet. It just means packaging, when it arrives, has a layout to build
# on and an update has somewhere to go.
if (-not $Version) {
    $versionFile = Join-Path $repoRoot 'VERSION'
    if (-not (Test-Path -LiteralPath $versionFile)) {
        throw "No -Version was given and there is no VERSION file at $versionFile."
    }
    $Version = ([IO.File]::ReadAllText($versionFile)).Trim()
}
# The version becomes a directory name, so it must not be able to escape the output root.
if ($Version -notmatch '^[0-9A-Za-z][0-9A-Za-z._+-]*$') {
    throw "Refusing to use '$Version' as a folder name; expected something like 0.4.0."
}

$published = foreach ($name in $targets) {
    $projectDirectory = Join-Path (Join-Path $repoRoot 'src') "Gizmo86.$name"
    $project = Join-Path $projectDirectory "Gizmo86.$name.csproj"
    if (-not (Test-Path -LiteralPath $project)) {
        throw "Project not found for target '$name': $project"
    }

    # Not named $target: PowerShell variable names are case-insensitive, so that would overwrite
    # the -Target parameter this loop switches on.
    $publishTarget = Join-Path (Join-Path (Join-Path $repoRoot 'artifacts') 'publish') $name
    $ridRoot = Join-Path $publishTarget $runtimeIdentifier
    $output = Join-Path $ridRoot $Version
    # Not cleaned by default. Publishing over the top of the previous build is the whole point:
    # only files whose content actually changed get rewritten, so an update is small and it is
    # obvious what changed. Use -Clean when a stale file would be left behind.
    if ($Clean -and (Test-Path -LiteralPath $output)) {
        # Verify the resolved target stays under this repository's generated publish directory.
        $publishRoot = [IO.Path]::GetFullPath((Join-Path $repoRoot 'artifacts/publish')) + [IO.Path]::DirectorySeparatorChar
        $resolvedOutput = [IO.Path]::GetFullPath($output)
        if (-not $resolvedOutput.StartsWith($publishRoot, [StringComparison]::OrdinalIgnoreCase)) {
            throw "Refusing to clear output outside artifacts/publish: $resolvedOutput"
        }
        Remove-Item -LiteralPath $output -Recurse -Force
    }

    # Structured output, deliberately not single-file. A single-file publish is one opaque blob:
    # every build rewrites every byte of it, so there is no such thing as a partial update and
    # no way to see which files changed. A folder keeps Gizmo86.Core.dll and each dependency
    # separate, so a change to the core replaces one DLL and leaves the rest of the runtime alone.
    # Packaging for distribution can be layered on later without changing this layout.
    $arguments = @(
        'publish', $project
        '--configuration', 'Release'
        '--runtime', $runtimeIdentifier
        '--self-contained', 'true'
        # Native symbol files for reference assemblies are pruned after publish
        # instead; see below.
        '-p:DebugType=none'
        '-p:AllowedReferenceRelatedFileExtensions=none'
        '--output', $output
        '--nologo'
    )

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

    # The display shim has to sit BESIDE the executable under a name the game is not looking for.
    # It is loaded by name by the game, from the game's own folder, so it is staged under a
    # different name than the one the game expects, and the app copies it into place with the
    # name d3d9.dll only when the user switches modern graphics on.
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

    # A folder publish is expected to produce many files, so there is nothing to assert here.
    # What is worth reporting is the total and the core assembly on its own, because the core
    # is the file that changes on a typical update and the rest is the runtime it rides on.
    $all = @(Get-ChildItem -LiteralPath $output -File)
    $totalBytes = ($all | Measure-Object -Property Length -Sum).Sum
    $core = Get-Item -LiteralPath (Join-Path $output 'Gizmo86.Core.dll') -ErrorAction SilentlyContinue

    [pscustomobject]@{
        Target = $name
        Payload = $output
        Files = $all.Count
        SizeMB = [math]::Round($totalBytes / 1MB, 2)
        CoreKB = if ($core) { [math]::Round($core.Length / 1KB, 1) } else { 0 }
        PrunedSymbols = $symbols.Count
        ShimStaged = $shimStaged
    }
}

# A plain-text pointer, so whatever eventually launches the app has one unambiguous place to read
# to find the current payload. A junction would also work but needs elevation to replace.
foreach ($row in $published) {
    $ridRoot = Split-Path -Parent $row.Payload
    [IO.File]::WriteAllText((Join-Path $ridRoot 'latest.txt'), "$Version`n")
}

$published | Format-Table -AutoSize

Write-Output ''
Write-Output "Version            : $Version"
Write-Output "Runtime identifier : $runtimeIdentifier"
Write-Output 'Layout             : <name>/<rid>/<version>/ - each build gets its own folder, payload flat inside.'
Write-Output 'Requires           : none - the .NET 10 runtime ships alongside the exe (self-contained).'
Write-Output "Rebuilt in place  : $((-not $Clean)) - pass -Clean to clear the folder first."
Write-Output 'Current payload    : latest.txt in the runtime folder.'
