# Startup still image and menu underline trace (2026-10-07)

Both R03 items are unresolved, and both are unresolved for the same reason: **no producer has
been identified for either.** `native/d3d9proxy/startup_trace.h` is the bounded read-only
diagnostic added to find them. It changes no geometry and replaces no native D3D vtable entry;
it forwards to the original and logs.

## Run 1 result (2026-10-07, disposable copy, 1280x720)

`startup-underline/gizmo86-d3d9-20261007-174658.log`, 83 lines. **The stretch hypothesis is
refuted.**

| Prediction | Result |
| --- | --- |
| `EUIMenu` (`0x63D3E0`) renders the startup splash, dividing per axis | **Zero `startup EUIMenu` samples.** The producer that does the dividing is not the producer that draws the splash. |
| `Splash.arc` loader scoped at cell `0x8AD264` | **Failed**: `cell 0x8ad264 does not hold 0x696f00; not scoped`. |
| `EUIDDMenuIconItem` / `EUIDDShaderIcon` draw the underline | **Zero entries**, third confirmed negative. |
| Some scope fires during main-menu navigation | **Nothing logged at all.** The underline's draw path is outside every scope installed. |

Two of these are worth keeping for what they cost.

### The trace caught a bug in itself

The header comment of `startup_trace.h` had the table right — `0x6973E0` at `0x8AD264`,
`0x696F00` at `0x8AD26C` — and the code wired `0x8AD264`. So the splash callbacks were **never
scoped**, which is exactly the fallback built for "`EUIMenu` doesn't fire". Fixed to `0x8AD26C`,
and `0x8AD264` is now scoped too as a counter.

The lesson generalises past this bug: a diagnostic that reports its own failure to install is
worth more than one that silently does nothing. Every scope in this file now logs the address it
checked and what it found there.

### Seven quads outside the 640x480 logical space

```
UI uniform scale: factors 0.750000 1.000000 offsets 160.000 0.000; quad 1120.000 592.800..1184.000 640.800
UI uniform scale: ... quad 872.571 602.250..911.143 648.000
   (six more, x 872 -> 1103, all y 602.250..648.000)
```

`BridgeUiPrimitive` derives its uniform factors from a 640×480 logical space
(`fminf(width/640, height/480)`). These seven quads sit at **y 602–648**, outside that space
entirely, and were scaled by the 640×480 rule anyway. Two readings, both unproven:

- they are already screen-space, in which case scaling them by 0.75 is wrong, or
- they belong to a layer that is not 640×480 UI at all.

Seven separate images in a row is also roughly what "logo plus publisher marks" from
`Splash.arc` would look like. That is a coincidence of shape, not evidence.

### The baseline is sound here

The engine bridge ran with **no fingerprint mismatch** on the disposable executable
(`0CD03152…`, dated 22-Oct-04), camera aspect went 1.333→1.778, and book and HUD producers both
installed. The disposable copy is a valid measurement target.

By contrast the **installed** copy's executable (`1EEF7C5C…`, dated 06-Oct-26, same size) fails
`BridgeFingerprint`, so every engine-side helper silently no-ops there:
`engine bridge: executable fingerprint mismatch; no engine changes`. Runs against that copy
cannot measure anything engine-side. **The installed copy's helpers are inert until that
difference is explained.**

### `Start.exe` resolves the game from the registry

`Start.exe` is byte-identical in both trees (`D9783063…`, 487,424 bytes). It looks the game up
under `HKCU\...\Install\path`, which points at `D:\Games\Pitfall - TLE\`, so launching the
*disposable* `Start.exe` still starts the *installed* game. A diagnostic helper placed in the
disposable `Game` folder is never loaded that way. **Launch
`Game\PITFALL The Lost Expedition.exe` directly**, not `Start.exe`.

## Run 2 result (2026-10-07) — the startup image is identified and the defect is a placement bug

`startup-underline/gizmo86-d3d9-20261007-175321.log`, 252 lines. Both new scopes installed:

```
startup trace: Splash.arc loader 0x696f00 scoped at cell 0x8ad26c (8 samples)
startup trace: FB_texture loader 0x6973e0 scoped at cell 0x8ad264 (counter only)
```

`Splash.arc` **does** load, eight times, before the intro videos. So the corrected cell was the
right fix — that path was genuinely dead in run 1, and `EUIMenu`'s silence was a true negative.

### The startup image: a 512×512 sheet, cut into eight small marks

```
startup splash load sample1: owner=0453E748 arg=1080FC2C result_slot=00000000
   (eight, one per splash object)

ui quad 2: texture=512x512 quad=872.571,602.250..911.143,648.000 size=38.571x45.750
           uv=0.5508,0.1641..0.5898,0.2441 outside_640x480=1 viewport=1280x720
ui quad 3: texture=512x512 quad=911.429,602.250..941.429,648.000 size=30.000x45.750
           uv=0.8477,0.2461..0.8789,0.3262 outside_640x480=1
   (six more, x 872 -> 1103, all y 602.250..648.000)
```

**512×512** is the size `Splash.arc` is loaded at. The UV ranges — `0.55–0.59 × 0.16–0.24` and
so on — are small sub-rectangles of that sheet: individual glyphs or marks, drawn ~30–38 px wide
and 46 px tall, in a row across x 872→1103 at y 602–648. That is the startup logo and publisher
marks, now measured rather than inferred from the archive's name.

### The defect: the marks were scaled by a rule that does not describe them

`outside_640x480=1` on every one of them. `BridgeUiPrimitive` derives its uniform factors from
a 640×480 logical space, and applies them to every quad it is given. These sit at **y 602–648**
— outside a space that ends at y 480 — and were scaled `fx=0.75, fy=1.0`: **squashed 25%
horizontally, untouched vertically.**

`image_fit` cannot rescue them either. `BridgeCropFullImage` requires `coversScreen`, and these
are small marks near the bottom edge, so the fullscreen-artwork path never saw them.

**This is a placement bug, not an aspect-ratio bug.** Nothing is wrong with the 512×512 source
and nothing is wrong with the source's aspect. The marks were correct and were damaged by a
transform applied outside its own domain.

**Fix applied:** `ui_scale.h` now scales a quad only when it at least partly overlaps the
640×480 logical space, and logs the ones it leaves alone. A partly-overlapping quad is still
scaled, because deciding which region of a straddling quad belongs in the logical space would be
a guess. Skipping is the correction chosen over fitting: it renders the marks where the engine
put them, at the size it authored, and touches nothing else. The log's `skipped quad outside
640x480` lines report what it declined to touch, so the alternative can be evaluated on the same
run rather than argued about.

### The underline is still not in the log

`EUIMenu`, `EUIDDMenuIconItem` and `EUIDDShaderIcon` were all silent through main-menu
navigation again. **The run also starved the log:** all 160 quad samples were spent on eight
publisher marks redrawn roughly twenty times each, so the main menu never reached it. The
deduplication in run 3 exists for that reason — see below.

## Run 3 scope: fingerprint normalisation, scaler fix, deduplicated quad log

Three changes, all built and verified:

1. **The fingerprint accepts the 4 GB RAM patch.** `BridgeFingerprint` normalises the COFF
   `Characteristics` field at file offset 318 before hashing, so both RAM states hash
   identically. Verified directly: clearing `0x20` from the installed executable's `0x2F` gives
   field `0x010F` and SHA-256 `0cd03152…`, exactly the expected digest. The guard is on the whole
   field rather than the single bit, so a build differing in any other `Characteristics` bit is
   still refused.
2. **The scaler skips quads outside the logical space** (above).
3. **The quad log is deduplicated** by quantised rectangle and UV range. A repeat bumps a counter
   and returns silently; the first sighting logs in full. Bounded at 128 distinct quads.

Shipping helper: 104,960 bytes, no `-D` flags. Traced build: 120,832 bytes. Both i386 with
`Direct3DCreate9`/`Direct3DCreate9Ex` undecorated.

## Run 2 scope: generic quad log

Three named-class scopes have come back empty, so the next run stops guessing classes and logs
the boundary every flat UI quad must cross. `BridgeStartupLogQuad` is called from
`BridgeUiPrimitive` for every 4-vertex triangle-list quad, and records kind, format, texture
size, quad rectangle, UV range, `outside_640x480` and the backbuffer size.

Unconditional by design: `BridgeUiPrimitive`'s own log fires only when it *changes* a quad, so
a path that should be corrected but is not produces no line at all. That silence is the shape of
the bug being chased.

Compiled only under `GIZMO_STARTUP_TRACE`, so the shipping helper is unaffected — verified at
103,936 bytes with no `-D` flags, against 121,344 for the traced build.

## What was ruled out before this, and why it matters

The existing `ui_graphics_trace.h` scopes `EUIDDMenuIconItem` (vtable `0x89D8D8`) and
`EUIDDShaderIcon` (vtable `0x89E3F0`). The pause capture recorded in
[RUNTIME-HUD-TRACE.md](RUNTIME-HUD-TRACE.md) shows **zero entries for both**, and the
`EUIInventoryMenu` Render hook also had zero entries. So those three classes are not the
underline producer. Re-running the same scopes would only confirm that again, so this trace
measures the boundaries those classes share instead.

## New static findings, from `module.bin` (base `0x400000`)

All read out of `artifacts/research/runtime-r00b-20261005/module.bin` this session.

### The splash callbacks are in one table, and the string references are unique

| String | VA | Referenced from | Inside |
| --- | --- | --- | --- |
| `Data/Splash.arc` | `0x8AD224` | `0x696F62` | callback `0x696F00` |
| `FB_texture%d.bmp` | `0x8AD234` | `0x6973F6` | callback `0x6973E0` |
| `SplashBig` | `0x87D208` | `0x4BA6E0` | — |

Each string has exactly **one** reference in the module. That is worth recording: it means these
are reached through a table rather than from a call site, which is why a plain xref sweep finds
nothing and why the trace patches a table cell.

Both splash callbacks sit in the same resource-method table:

| Cell | Holds | Callback |
| --- | --- | --- |
| `0x8AD248`–`0x8AD278` | twelve pointers | — |
| `0x8AD264` | `0x6973E0` | `FB_texture%d.bmp` loader |
| `0x8AD26C` | `0x696F00` | `Splash.arc` loader |

### The startup image is stretched per-axis, and this is the mechanism

`EUIMenu` vtable `0x8A6398`, slot 13 (`+0x34`) is cell `0x8A63CC` → `0x63D3E0`. Confirmed:
prologue `55 8b ec 83 ec 7c 89 4d a8`.

At `0x63D3E0`:

1. It early-outs when `[this+0xB4]` is null, so that field is the bound resource.
2. It reads the screen descriptor global `0x920DF0`, taking `+0x0C` and `+0x10`.
3. It reads the stored image dimensions at `[this+0xB8]` and `[this+0xBC]`.
4. It **divides the two, independently per axis** — the x scale comes from
   `descriptor->0x0C / imageWidth` and the y scale from `descriptor->0x10 / imageHeight`.

That per-axis divide is the stretch. A square `Splash.arc` member loaded at 512×512 gets
`screenWidth/512` on x and `screenHeight/512` on y; at 16:9 those differ by 1.78, so the image
is drawn at the window's aspect instead of its own. This is the same shape of bug the video
path already had, and it explains why a whole-frame *video* fit is accepted while the startup
still image is not.

`BridgeStartupMenuImage` logs both stored dimensions and both screen dimensions and prints the
two resulting per-axis factors, so a run either confirms this division is what stretches the
splash or shows it is not the path in use.

### What is still not proven

- **That `EUIMenu` renders the startup splash.** The splash archive callbacks and the menu image
  producer are separate code paths. `Splash.arc` being 512×512 and `EUIMenu` dividing by the
  stored dimensions are two facts that fit together; nothing yet shows the splash reaches this
  producer. If the trace shows `EUIMenu` firing during startup, the fix is a per-axis
  correction at this boundary. If it never fires, the splash arrives by another route and the
  splash callbacks need the scope instead — which is why both are instrumented in one build.
- **The underline producer.** Unidentified, and still unidentified after this trace's scopes.
  The candidates from static reading are exhausted; the next step depends on whether
  `EUIDDMenuIconItem` fires at all on a live main menu.
- **`SplashBig`/`SplashMedium`/`SplashSmall`** are three separately-named splash variants
  referenced once each. Which one a given run uses, and whether the choice is resolution-driven,
  is unexamined.

## The build

```powershell
.\native\d3d9proxy\build.ps1 -StartupTrace -UiTrace -OutputName d3d9-startup-trace.dll
```

`build.ps1` grew `-UiTrace`, `-RenderTrace` and `-StartupTrace` switches. Each adds one bounded,
read-only scope; the shipping build is compiled with none of them and is now built with no
`-D` flag at all. A traced build must be given a distinct `-OutputName`, so a diagnostic DLL
cannot be mistaken for the shipping one beside it.

Verified:

| Build | Size | Traces |
| --- | --- | --- |
| `d3d9.dll` (shipping) | 103,936 | none |
| `d3d9-startup-trace.dll` | 117,248 | `GIZMO_UI_TRACE`, `GIZMO_STARTUP_TRACE` |

Both are i386 (`0x14C`) and export `Direct3DCreate9`/`Direct3DCreate9Ex` undecorated, checked
by the existing post-build verification in `build.ps1`.

## How to run it

```powershell
.\scripts\research\run-startup-trace.ps1          # build, install, write the config
# ... launch the game, reach the main menu, move the selection ...
.\scripts\research\run-startup-trace.ps1 -Restore # remove it, save the log
```

The install step builds the traced helper, copies it into the **disposable** copy as
`d3d9.dll`, and writes `gizmo86-d3d9.ini` beside it. The log is written beside the DLL as
`gizmo86-d3d9.log` while the game runs; `-Restore` removes the helper and its config and
copies the log to `artifacts/research/startup-underline/`.

Two guards, both verified this session:

- It refuses any folder that is not named `disposable`, **and** refuses the folder the game's
  own `Install\path` registry value points at. The name check is a typo guard; the registry
  comparison is the real one. Confirmed: pointing `-GameDirectory` at the installed game is
  rejected, and the installed copy's own Gizmo-written helper is left alone.
- It refuses to run while the game or its launcher is running, because the helper cannot be
  replaced while loaded.

The config written is the **research** configuration the user accepted for whole-frame video
Fit — `image_fit=1`, `video_fit=1`, `windowed=1`, the accepted camera helpers, 1280x720. That
is deliberately *not* `DisplayShim.RenderConfig`, which the app uses: the shipped app config
writes `video_scaling=fit` and leaves the image modes alone. Reusing the app's renderer would
have changed the configuration the accepted run was measured against and made the comparison
worthless, so this file is written by hand.

One run through the startup sequence answers both items:

1. **Startup image** — if `startup EUIMenu sample` appears with `image_dims` and the per-axis
   factors, the stretch mechanism is confirmed and the fix is bounded. If only
   `startup splash load sample` appears, the image arrives via `Splash.arc` instead and needs a
   different boundary.
2. **Underline** — `startup EUIMenu sample` entries on the **main menu**, after startup,
   identify which owner draws menu imagery. `EUIDDMenuIconItem` and `EUIDDShaderIcon` are
   already scoped by `GIZMO_UI_TRACE`, so their silence again is a confirmed negative.

The user has to reach the main menu and move the selection to the underlined item. That is the
only step in this that cannot be automated: the fields draw themselves, so a synthetic keypress
does not register, which is the same limitation that ended the U04 capture attempts.

Until a run produces this log, both items stay open. Neither is reported as fixed.