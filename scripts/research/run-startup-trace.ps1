<#
.SYNOPSIS
    Installs the R03 startup-image/underline diagnostic into the disposable game copy.

.DESCRIPTION
    One command for the run described in docs/RUNTIME-STARTUP-UNDERLINE-TRACE.md:
    build the traced helper, drop it into the disposable copy, write the same
    config the accepted research run used, and leave the real installed game
    untouched.

    The disposable copy is the only folder this writes to. The script refuses to
    run against the installed game, and refuses to run if the game is running.

.PARAMETER GameDirectory
    Disposable copy. Defaults to 'D:\Games\Pitfall - TLE - disposable\Game'.

.PARAMETER Width / Height
    Window size for the run. 1280x720 is the size at which the book, fonts, HUD
    and video Fit were visually accepted.

.PARAMETER Restore
    Remove the traced helper, its config and its log, returning the disposable
    copy to the game's own behaviour.

.EXAMPLE
    .\scripts\research\run-startup-trace.ps1

.EXAMPLE
    .\scripts\research\run-startup-trace.ps1 -Restore
#>
[CmdletBinding()]
param(
    [string]$GameDirectory = 'D:\Games\Pitfall - TLE - disposable\Game',
    [int]$Width = 1280,
    [int]$Height = 720,
    # Tag for the saved log filename, so a size comparison keeps its runs apart.
    # Defaults to WxH, which is what distinguishes them.
    [string]$Tag = '',
    [switch]$Restore
)

$ErrorActionPreference = 'Stop'

$repoRoot   = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$helperSrc  = Join-Path $repoRoot 'native\d3d9proxy\out\d3d9-startup-trace.dll'
$buildScript = Join-Path $repoRoot 'native\d3d9proxy\build.ps1'
$dll        = Join-Path $GameDirectory 'd3d9.dll'
$config     = Join-Path $GameDirectory 'gizmo86-d3d9.ini'
$log        = Join-Path $GameDirectory 'gizmo86-d3d9.log'
$evidence   = Join-Path $repoRoot 'artifacts\research\startup-underline'

# The installed game, which this script must never write to. Resolved from the
# game's own registry value rather than hardcoded, then compared by folder.
$installKey = 'HKCU:\Software\Aspyr Media\PITFALL The Lost Expedition\Install'
$installedGame = $null
if (Test-Path -LiteralPath $installKey) {
    $root = (Get-ItemProperty -LiteralPath $installKey -ErrorAction SilentlyContinue).path
    if ($root) { $installedGame = Join-Path $root 'Game' }
}

function Assert-Disposable([string]$path) {
    if (-not (Test-Path -LiteralPath $path)) {
        throw "Not a folder: $path"
    }
    $exe = Join-Path $path 'PITFALL The Lost Expedition.exe'
    if (-not (Test-Path -LiteralPath $exe)) {
        throw "That folder has no game executable: $path`nPass -GameDirectory with the disposable copy's Game folder."
    }
    # The installed game is named 'Pitfall - TLE'; the disposable copy says
    # 'disposable'. Both checks matter: the name is a typo guard, and the
    # registry comparison is the real one.
    $leaf = (Get-Item -LiteralPath $path).Name
    $parent = (Get-Item -LiteralPath (Split-Path -Parent $path)).Name
    if ($installedGame) {
        $a = (Get-Item -LiteralPath $path).FullName.TrimEnd('\')
        $b = (Get-Item -LiteralPath $installedGame).FullName.TrimEnd('\')
        if ($a -ieq $b) {
            throw "Refusing to write to the installed game: $a`nThis diagnostic is for the disposable copy only."
        }
    }
    if ($leaf -notmatch '(?i)disposable' -and $parent -notmatch '(?i)disposable') {
        throw "Refusing to write to a folder that does not say it is disposable: $path`n" +
              "The installed game must never receive a traced helper."
    }
    if (Get-Process -Name 'PITFALL*', 'Start' -ErrorAction SilentlyContinue) {
        throw 'The game or its launcher is running. Close it first; the helper cannot be replaced while loaded.'
    }
}

Assert-Disposable $GameDirectory

if ($Restore) {
    $removed = @()
    foreach ($file in @($dll, $config)) {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file -Force; $removed += (Split-Path -Leaf $file) }
    }
    # The log is the evidence, so it is kept and copied rather than deleted. It is
    # only removed if the copy fails, and only after saying so.
    if (Test-Path -LiteralPath $log) {
        if (-not (Test-Path -LiteralPath $evidence)) {
            New-Item -ItemType Directory -Path $evidence -Force | Out-Null
        }
        $label = if ($Tag) { $Tag } else { "${Width}x${Height}" }
        $saved = Join-Path $evidence ('gizmo86-d3d9-{0}-{1}.log' -f $label, (Get-Date -Format 'yyyyMMdd-HHmmss'))
        try {
            Copy-Item -LiteralPath $log -Destination $saved -Force
            Remove-Item -LiteralPath $log -Force
            $removed += (Split-Path -Leaf $log)
            "Log saved to $saved"
        }
        catch {
            "The log could not be copied, so it was left in place: $($_.Exception.Message)"
        }
    }
    if ($removed.Count) { 'Removed from the disposable copy: ' + ($removed -join ', ') }
    else { 'Nothing to remove; the disposable copy already has no helper.' }
    'The game now runs with its own graphics, as it did before.'
    return
}

# Build first, so a compile error stops the run before anything is installed.
# -RenderTrace as well: command_trace.h lives behind that flag, and it is the only scope
# that can see a draw issued by a class whose own render method logs nothing. Without it the
# menu selection squiggle, the Press Esc page and the intro image are all invisible.
# -DrawTrace as well: it sits on the D3D9 device rather than at any engine boundary, so it
# sees a draw whatever issued it. The narrower scopes all missed the squiggle, the Press Esc
# page and the intro image, because each of those boundaries is chosen by whoever draws.
& $buildScript -StartupTrace -UiTrace -RenderTrace -DrawTrace -OutputName 'd3d9-startup-trace.dll' | Out-Null
if (-not (Test-Path -LiteralPath $helperSrc)) { throw "The build did not produce $helperSrc" }

if (-not (Test-Path -LiteralPath $evidence)) {
    New-Item -ItemType Directory -Path $evidence -Force | Out-Null
}

Copy-Item -LiteralPath $helperSrc -Destination $dll -Force
$hash = (Get-FileHash -LiteralPath $dll -Algorithm SHA256).Hash

# image_fit and video_fit are 1 and the crop modes are absent, which is the
# research configuration the user accepted for whole-frame video Fit. The
# shipped app config does not set these: it writes video_scaling instead, so
# this file is written by hand to match the accepted research run rather than
# reusing DisplayShim.RenderConfig. Doing the reverse - changing the accepted
# configuration - would invalidate the comparison.
#
# A size-comparison run needs the same config at a different size and nothing
# else changed, which is why Width/Height are the only variable: any difference
# between two logs is then attributable to the window size alone.
@"
# Startup/underline trace run at ${Width}x${Height}. Disposable copy only.
# Written by scripts/research/run-startup-trace.ps1; not by the app.
# Delete this file to stop.
windowed=1
fullscreen=off
width=$Width
height=$Height
log=1
engine_display=1
camera_aspect=1
fov_scale=1
ui_scale=1
image_fit=1
video_fit=1
video_scaling=fit
"@ | Set-Content -LiteralPath $config -Encoding ascii

"Installed to the disposable copy:"
"  $dll   ($([math]::Round((Get-Item -LiteralPath $dll).Length / 1KB)) KB, sha256 $($hash.Substring(0,16)))"
"  $config  (${Width}x${Height}, windowed, image_fit + video_fit)"
''
'Launch the game, let it reach the main menu, then move the selection onto the'
'underlined item and back once or twice. Press Escape to leave the menu.'
''
"Watch the log grow:"
"  $log"
''
"When you are done, close the game and run:"
"  .\scripts\research\run-startup-trace.ps1 -Restore"
''
'That removes the helper and its config, and saves the log into'
"  $evidence"
'which is where I will read it.'