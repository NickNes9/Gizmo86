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
    [string] $Target = 'All'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$solution = Join-Path $repoRoot 'Gizmo86.sln'

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'dotnet was not found on PATH. Install the SDK matching the target framework first.'
}

function Get-HostPlatform {
    # RuntimeInformation.RuntimeIdentifier returns empty under Windows PowerShell
    # 5.1, which is .NET Framework rather than .NET Core. Deriving the RID from the
    # OS and architecture works on every edition and avoids handing an empty value
    # to -r, where it silently swallows the following argument.
    #
    # $IsWindows and friends only exist in PowerShell 6+, and under StrictMode
    # touching them on 5.1 is a terminating error rather than an undefined-variable
    # test, so probe for them instead of reading them directly.
    if ($null -ne (Get-Variable -Name 'IsWindows' -ErrorAction SilentlyContinue)) {
        return [pscustomobject]@{
            Windows = [bool] (Get-Variable -Name 'IsWindows' -ValueOnly)
            MacOS = [bool] (Get-Variable -Name 'IsMacOS' -ValueOnly)
            Linux = [bool] (Get-Variable -Name 'IsLinux' -ValueOnly)
        }
    }

    $isWindows = $env:OS -eq 'Windows_NT'
    return [pscustomobject]@{ Windows = $isWindows; MacOS = $false; Linux = -not $isWindows }
}

function Get-RuntimeIdentifier {
    $platform = Get-HostPlatform

    $architecture = switch ($env:PROCESSOR_ARCHITECTURE) {
        'ARM64' { 'arm64' }
        'x86' { 'x86' }
        default { 'x64' }
    }
    # A 32-bit PowerShell on 64-bit Windows reports x86 but can still address the
    # 64-bit OS; PROCESSOR_ARCHITEW6432 is set only in that case.
    if ($platform.Windows -and $env:PROCESSOR_ARCHITEW6432) { $architecture = 'x64' }

    if ($platform.Windows) { return "win-$architecture" }
    if ($platform.MacOS) { return "osx-$architecture" }
    if ($platform.Linux) { return "linux-$architecture" }
    throw "Unsupported host platform: OS='$($env:OS)' architecture='$($env:PROCESSOR_ARCHITECTURE)'."
}

$runtimeIdentifier = Get-RuntimeIdentifier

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
        # Generated output only, scoped to this exact target/rid directory.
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

    # Anything else beside the exe means the bundle did not fully collapse.
    $strays = @(Get-ChildItem -LiteralPath $output -File | Where-Object { $_.FullName -ne $file.FullName })

    [pscustomobject]@{
        Target = $name
        Executable = $file.FullName
        SizeMB = [math]::Round($file.Length / 1MB, 2)
        PrunedSymbols = $symbols.Count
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
