# Builds the 32-bit d3d9 proxy with LLVM-MinGW.
#
#   .\build.ps1
#
# Produces d3d9.dll (i386) and the two measurement tools.
#
# The toolchain is LLVM-MinGW, because no MSVC or Windows SDK is installed on
# this machine. It cross-compiles to i686 and ships d3d9.h / d3d9types.h.
#
#   winget install --id MartinStorsjo.LLVM-MinGW.UCRT

[CmdletBinding()]
param(
    [string]$OutputDir = (Join-Path $PSScriptRoot 'out'),
    # Diagnostic builds. The shipped helper is built with none of these, so a trace
    # cannot reach the published output by accident. Each one adds a bounded scope;
    # see the option description for whether that scope observes or suppresses work.
    #   -UiTrace          EUIMenu/EUIIcon/EUIDDMenuIconItem/EUIDDShaderIcon/HUD owners
    #   -RenderTrace      engine matrix commands 13/14/15 and the viewport
    #   -StartupTrace     the startup still image and menu underline producers
    [switch]$UiTrace,
    [switch]$RenderTrace,
    #   -HudCacheTrace    bounded forwarding trace for cached HUD lists and replayed matrices.
    [switch]$HudCacheTrace,
    #   -InventoryWheelTrace bounded owner/matrix trace with empty-inventory wheel suppression; keeps HUD positioning active.
    [switch]$InventoryWheelTrace,
    # Bounded native player state-switch observations; no action/state changes.
    [switch]$PlayerStateTrace,
    [switch]$StartupTrace,
    #   -R09Trace         timestamped Bink movie opens/draws and main-menu marker
    [switch]$R09Trace,
    #   -PauseShopTrace    retain centered 4:3 render states and shop-row geometry.
    [switch]$PauseShopTrace,
    #   -DrawTrace         all four D3D9 device draw families, whatever issued them.
    #                      Captures indexed and UP submissions alongside vertex-buffer draws.
    [switch]$DrawTrace,
    #   -MenuVertexTrace   sample small menu vertex buffers and bounded UP-draw payloads.
    [switch]$MenuVertexTrace,
    #   -DrawTraceIndexedUpOnly hooks only DrawIndexedPrimitiveUP for a narrow test.
    [switch]$DrawTraceIndexedUpOnly,
    [switch]$BinkDisplayTrace,
    #   -ShadowTrace     bounded forwarding probe for all EIDY model draw submissions
    [switch]$ShadowTrace,
    #   -StClaireSceneTrace log up to 128 distinct EIDY components, including scene rigs
    [switch]$StClaireSceneTrace,
    #   -RetargetTrace    bounded source/target root and pelvis pose samples
    [switch]$RetargetTrace,
    #   -RetargetHandoffTrace per-frame discontinuity capture; diagnostic-only and
    #                         bypasses the experimental dynamic sole correction.
    [switch]$RetargetHandoffTrace,
    #   -GhostCaptureTrace   bounded read-only final player draw/QPC/matrix probe;
    #                        does not enable capture or ghost rendering.
    [switch]$GhostCaptureTrace,
    # Output name for a traced build, so a diagnostic DLL can never be mistaken for
    # the shipping one sitting next to it.
    [string]$OutputName = 'd3d9.dll'
)

$ErrorActionPreference = 'Stop'

function Find-Clang {
    $onPath = Get-Command 'i686-w64-mingw32-clang' -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }

    $pkgRoot = Join-Path $env:LOCALAPPDATA 'Microsoft\WinGet\Packages'
    if (Test-Path -LiteralPath $pkgRoot) {
        $found = Get-ChildItem -LiteralPath $pkgRoot -Directory -ErrorAction SilentlyContinue |
                 Where-Object { $_.Name -match '(?i)llvm.*mingw' } |
                 ForEach-Object {
                     Get-ChildItem -LiteralPath $_.FullName -Recurse -Filter 'i686-w64-mingw32-clang.exe' -ErrorAction SilentlyContinue
                 } |
                 Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    throw "i686-w64-mingw32-clang not found. Install with: winget install --id MartinStorsjo.LLVM-MinGW.UCRT"
}

$clang = Find-Clang
$root  = Split-Path -Parent $clang
$readobj = Join-Path $root 'llvm-readobj.exe'

Write-Host "clang : $clang"

if (-not (Test-Path -LiteralPath $OutputDir)) { New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null }

# -DCINTERFACE        : makes IDirect3D9 use the real COM lpVtbl layout.
# -static             : avoid a CRT DLL dependency beside the game executable.
# -Wl,--kill-at       : CRITICAL. Without it the exports come out stdcall
#                       decorated (Direct3DCreate9@4) and GetProcAddress for the
#                       real name "Direct3DCreate9" returns NULL. The DLL would
#                       load and then every call would fail.
# -shared             : build a DLL.
$common = @('--target=i686-w64-windows-gnu', '-DCINTERFACE', '-static', '-Wl,--kill-at')

# Trace flags are opt-in and additive, so a traced build differs from the shipping
# one in exactly the scopes that were asked for and nothing else.
$defines = @()
if ($BinkDisplayTrace) { $defines += '-DGIZMO_BINK_DISPLAY_TRACE' }
if ($ShadowTrace) { $defines += '-DGIZMO_SHADOW_TRACE' }
if ($StClaireSceneTrace) { $defines += '-DGIZMO_STCLAIR_SCENE_TRACE' }
if ($RetargetTrace) { $defines += '-DGIZMO_RETARGET_TRACE' }
if ($RetargetHandoffTrace) {
    if (-not $RetargetTrace) { throw '-RetargetHandoffTrace requires -RetargetTrace.' }
    $defines += '-DGIZMO_RETARGET_HANDOFF_TRACE'
}
if ($GhostCaptureTrace) { $defines += '-DGIZMO_GHOST_CAPTURE_TRACE' }
if ($PlayerStateTrace) { $defines += '-DGIZMO_PLAYER_STATE_TRACE' }
if ($UiTrace)     { $defines += '-DGIZMO_UI_TRACE' }
if ($RenderTrace) { $defines += '-DGIZMO_RENDER_TRACE' }
if ($HudCacheTrace) {
    if (-not $RenderTrace) { throw '-HudCacheTrace requires -RenderTrace.' }
    $defines += '-DGIZMO_HUD_CACHE_TRACE'
}
if ($InventoryWheelTrace) { $defines += '-DGIZMO_INVENTORY_WHEEL_TRACE' }
if ($StartupTrace -or $R09Trace) { $defines += '-DGIZMO_STARTUP_TRACE' }
if ($R09Trace) { $defines += '-DGIZMO_R09_TRACE' }
if ($MenuVertexTrace -and $DrawTraceIndexedUpOnly) {
    throw '-MenuVertexTrace needs the DrawPrimitive hook; do not combine it with -DrawTraceIndexedUpOnly.'
}
if ($MenuVertexTrace) {
    $defines += '-DGIZMO_DRAW_TRACE'
    $defines += '-DGIZMO_MENU_VERTEX_TRACE'
}
if ($PauseShopTrace) {
    if (-not $RenderTrace -or -not $StartupTrace -or -not $MenuVertexTrace) {
        throw '-PauseShopTrace requires -RenderTrace, -StartupTrace, and -MenuVertexTrace.'
    }
    $defines += '-DGIZMO_PAUSE_SHOP_TRACE'
}
if ($DrawTraceIndexedUpOnly) {
    $defines += '-DGIZMO_DRAW_TRACE'
    $defines += '-DGIZMO_DRAW_TRACE_INDEXED_UP_ONLY'
} elseif ($DrawTrace -and -not $MenuVertexTrace) { $defines += '-DGIZMO_DRAW_TRACE' }
if ($defines.Count) {
    Write-Host ("traces: {0}" -f (($defines | ForEach-Object { $_.TrimStart('-D') }) -join ' '))
} else {
    Write-Host "traces: none (shipping build)"
}

$dllPath = Join-Path $OutputDir $OutputName
& $clang @common @defines -shared -O2 -o $dllPath (Join-Path $PSScriptRoot 'proxy.c') '-ladvapi32'
if ($LASTEXITCODE -ne 0) { throw "proxy build failed ($LASTEXITCODE)" }

& $clang @common -O1 -o (Join-Path $OutputDir 'slotscan.exe') (Join-Path $PSScriptRoot 'slotscan.c')
if ($LASTEXITCODE -ne 0) { throw "slotscan build failed ($LASTEXITCODE)" }

& $clang @common -O1 -o (Join-Path $OutputDir 'control.exe') (Join-Path $PSScriptRoot 'control.c')
if ($LASTEXITCODE -ne 0) { throw "control build failed ($LASTEXITCODE)" }

# Verify what we shipped rather than trusting the build succeeding.
$dll = $dllPath
$bytes = [System.IO.File]::ReadAllBytes($dll)
$pe = [BitConverter]::ToInt32($bytes, 0x3C)
$machine = [BitConverter]::ToUInt16($bytes, $pe + 4)

Write-Host ""
Write-Host ("{0}  {1} bytes, machine=0x{2:X}" -f $OutputName, $bytes.Length, $machine)
if ($machine -ne 0x14C) { throw "expected i386 (0x14C) for a 32-bit game; got 0x$('{0:X}' -f $machine)" }
Write-Host "          machine is i386 as required"

if (Test-Path -LiteralPath $readobj) {
    Write-Host ""
    Write-Host "exports:"
    $names = & $readobj --coff-exports $dll 2>&1 |
             Select-String -Pattern 'Name:' |
             ForEach-Object { ($_.Line -replace '.*Name:\s*', '').Trim() }
    $names | ForEach-Object { Write-Host "  $_" }

    if ($names -contains 'Direct3DCreate9' -and $names -contains 'Direct3DCreate9Ex') {
        Write-Host "          Direct3DCreate9 / Direct3DCreate9Ex present and undecorated"
    }
    else {
        throw "Direct3DCreate9 exports are missing or stdcall-decorated (see -Wl,--kill-at)"
    }

    Write-Host ""
    Write-Host "imports:"
    & $readobj --coff-imports $dll 2>&1 |
        Select-String -Pattern 'Name:' |
        ForEach-Object { Write-Host "  " + $_.Line.Trim() }
}

Write-Host ""
Write-Host "built into $OutputDir"
