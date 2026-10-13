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

`Splash.arc` **does** load, eight times, before the intro sequence. So the corrected cell was the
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
## 2026-10-12 correction and diagnostic

The earlier 8x8 “squiggle anchor” attribution was wrong. In gizmo86-d3d9-1280x720-run5.log, the 8x8 item at y=612..655 has zero width, and the corresponding EUIIcon owner reports an 8x8 size with a NaN horizontal scale. It is a degenerate placeholder, not the visible selection underline. The glyphs drawn at y=611..657 are the “Spacebar SELECT” footer and use the same 512x512 atlas as the splash marks.

The flat image and glyph sites are now distinct wrappers. The bottom-band exception is limited to 512x512 images from the image callsite; glyphs, including footer prompts, pass through the centered UI transform. This removes the blanket bottom-band skip that treated text as startup art. It can correct UI prompts in that band, but does not by itself prove or fix the selected-item squiggle.

The diagnostic build now traces the verified render method shared by EUITextIcon and EUIDDMenuTextItem (vtable slot 13, 0x63EAA0). It logs each distinct owner once, including raw layout fields, text-resource pointer, visibility word and child-list pointer. The build uses the 2026-10-05 PC executable image at artifacts/research/runtime-r00b-20261005/module.bin mapped at 0x400000; the slot addresses/signature are checked before hooking. This scope only observes objects and forwards to the original method.

The diagnostic DLL is staged in the disposable copy at 1280x720 windowed. The main-menu capture is still required to identify the underline's owner and establish its coordinates. No arbitrary menu-item offset has been applied; visual underline acceptance remains pending.

### 2026-10-12 screenshots and focused mesh trace

The user's 1280x720 screenshots show the selected `OPTIONS` underline extending to the right of its label. The live flat-glyph trace records the unscaled `OPTIONS` quads at x=875.25..1045.0. The accepted centered UI transform at this size is `x' = 160 + 0.75x`, placing the label at approximately x=816..944 in backbuffer coordinates. The screenshot's underline remains wider and farther right, consistent with it bypassing that transform. The matching correction is to apply the same centered horizontal mapping to the underline's rendered geometry; its producer is not yet identified, so this is a coordinate diagnosis, not a shipped fix.

The current bounded D3D trace reports small triangle-strip calls from caller `0x69FCC1` and two 256x256 textures, but does not associate a call with `book_ui_underline1a/b/c`. A focused diagnostic now records stream-buffer identity, FVF, and world/view/projection matrices for distinct small draws after the five main-menu text owners are present. It only observes D3D state and forwards the draw unchanged.

Build: `artifacts/research/startup-underline/d3d9-menu-trace.dll`, 141,824 bytes, i386, SHA-256 `B65965B9A6B579AB5642E5256CB4A19A8CED7CC68D4928C5FFBF309B7F3856EB`. Staged as `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll` with the existing 1280x720 Fit configuration. The prior DLL and log were preserved as `artifacts/research/startup-underline/d3d9-before-menu-trace-20261012-214815.dll` and `gizmo86-before-menu-trace-20261012-214815.log`. Runtime samples and visual confirmation are pending; no underline geometry has been changed.

### Startup-skip request (2026-10-12)

The PC disc has no standalone startup video payload; its opening content is a scripted engine-rendered sequence. `SKIP_ALL_INTRO_SCREENS` remains a string-only candidate with no verified action ID, dispatch, or safe startup callsite. No checkbox or config key was added because it would not change game behavior. Keep a startup-skip toggle deferred until that engine path is proven; preserve story cinematics when defining its scope.

### 2026-10-12 successful menu trace and logger hardening

The first zero-byte observation of `gizmo86-d3d9.log` was taken before the logger had written its first record. A later read from the same PID 16360 run contained 388,579 bytes, five `EUIDDMenuTextItem` owners, and fifteen small mesh/material candidates. The successful capture is preserved as `artifacts/research/startup-underline/logger-fix/gizmo86-d3d9-menu-trace-20261012-pid16360.log`. This corrects the earlier assumption that the zero-byte snapshot proved a logger failure; the old logger did produce the trace.

The logger did contain a robustness defect: it checked the `CreateFileA` result as a truthy handle, although Windows reports failure as `INVALID_HANDLE_VALUE`. `native/d3d9proxy/proxy.c` now checks that sentinel, reports setup failures through `OutputDebugStringA`, and checks header and record writes, including short writes. This is defensive hardening; the earlier zero-byte observation does not show that this defect occurred.

After the user closed the game, the rebuilt diagnostic replaced `Game\d3d9.dll` in the disposable copy. The prior DLL is backed up as `artifacts/research/startup-underline/logger-fix/d3d9-before-logger-fix.dll`; the existing INI was hash-checked before and after and is unchanged at 1280x720 windowed with image/video Fit. The installed copy was excluded by a registry path check. The diagnostic DLL is i386 and exports the required Direct3D entry points; SHA-256 is `056F075BFF7C7083F45B02E092A7FA6F42C80FCB60BC6FE520EA2B0C488B7501`.

The repeat run, PID 32728, produced a 165,785-byte capture with the same five text owners and fifteen unique mesh/material candidates. The user navigated to `CREDITS` and left it selected. No additional unique mesh record appeared because the current trace intentionally deduplicates repeated vertex-buffer/texture combinations. The capture is preserved as `artifacts/research/startup-underline/logger-fix/gizmo86-d3d9-menu-trace-20261012-pid32728.log`. The candidate calls use a 64-byte vertex stride, identity view/projection matrices, and caller `0x69FCC1`; three candidates are two-triangle quads. These are leads, not yet identified as the underline.

The current candidates use D3D usage `0x8` (`D3DUSAGE_WRITEONLY`). Microsoft's Direct3D 9 documentation says not to use `D3DLOCK_READONLY` on such buffers and that attempts to read them fail ([vertex-buffer contents](https://learn.microsoft.com/en-us/windows/win32/direct3d9/accessing-the-contents-of-a-vertex-buffer), [D3DUSAGE](https://learn.microsoft.com/en-us/windows/win32/direct3d9/d3dusage)). An intermediate direct-lock approach was rejected before installation.

The replacement diagnostic hooks device `CreateVertexBuffer` and tracked vertex-buffer `Lock`/`Unlock` calls. For small WRITEONLY buffers only, it copies CPU data at a successful `Unlock`, then compares the cached bytes when the menu draw is submitted. It logs initial bytes and later changes; it never locks a WRITEONLY buffer to read or writes to game data. Missing or incomplete cache coverage is logged once per candidate. The trace is limited to small triangle strips from caller `0x69FCC1` after the five menu text owners appear.

Build: `artifacts/research/startup-underline/vertex-cache-sample/d3d9-menu-vertex-cache-sample.dll`, 130,560 bytes, i386, required exports verified, SHA-256 `AD3061347859A486B40137FC7C83A40BD3ABBEB30C452F733A3B33D714CDBE5D`. It is staged in the disposable copy as Game\d3d9.dll after the game was closed normally. The prior logger-fixed DLL is backed up as artifacts/research/startup-underline/vertex-cache-sample/d3d9-before-vertex-cache-sample.dll. The Credits-state trace snapshot is artifacts/research/startup-underline/vertex-cache-sample/gizmo86-d3d9-menu-trace-20261012-pid32728-credits-snapshot.log (260,588 bytes). On the next run, pause about one second on each menu entry from `NEW GAME` through `CREDITS`; the trace samples whenever the engine updates a tracked buffer. No menu geometry has been changed or claimed fixed. The installed game remains untouched.

### 2026-10-12 immediate-mode follow-up

The user navigated through NEW GAME, LOAD GAME, and QUIT, returned to NEW GAME, paused on the menu entries for a few seconds each, and left CREDITS selected. PID 36172 produced a 155,072-byte trace preserved at artifacts/research/startup-underline/vertex-cache-sample/gizmo86-d3d9-menu-vertex-cache-20261012-pid36172.log (SHA-256 9C4661B741EA823F62F067369647B073F211F53C3DEF6099A4F472D37D6D76A0).

That pass found fifteen distinct small D3D mesh/material submissions and six small vertex-buffer samples. Each sampled vertex-buffer/texture combination appeared once; candidate view/projection transforms stayed identity. The global DrawIndexedPrimitiveUP sample cap had been consumed by the opening video caller (0x6C57706A), so it did not capture menu-time immediate-mode geometry. The cached-buffer candidates remain unassociated with the underline.

The follow-up diagnostic records up to sixteen distinct payloads for each of at most sixty-four small triangle submissions after the five menu text owners appear. It stores vertex and index bytes plus XY bounds, and leaves the original draw path unchanged. Build: artifacts/research/startup-underline/up-draw-trace/d3d9-menu-up-trace.dll, 134,144 bytes, i386, SHA-256 D8409B92FFFD9F7469189F113E1CCC5E8B02FB7B2F0802C1EE0EA744A1F06E3A. Staged as Game\d3d9.dll in the disposable copy; the replaced cache-sample DLL is backed up as artifacts/research/startup-underline/up-draw-trace/d3d9-before-up-draw-trace.dll. The installed game remains untouched. On the next run, pause briefly on each of the five main-menu entries and leave CREDITS selected to capture any selection-specific geometry. No underline fix has been applied.

### 2026-10-12 immediate-mode capture limit and expanded pass

The user left CREDITS selected for the PID 35760 immediate-mode capture. Its preserved log is `artifacts/research/startup-underline/up-draw-trace/gizmo86-d3d9-menu-up-20261012-pid35760-on-credits.log` (181,033 bytes, SHA-256 `67009166A04C8D819BE727A302B659EC71E1DAF441590A6BAA7E6A8274881A`). It contains 73 `menu UP geometry` records. The text/icon signature at caller `0x6C5788B6`, texture `0x0C742B80`, reached `unique=16`; the trace therefore hit its per-signature payload cap. The first two menu rows were captured, but later selection geometry may have been suppressed. This run does not establish that the underline is absent, and the earlier “no underline in this path” conclusion is withdrawn.

The bounded capture limit is now 64 distinct payloads per signature. The separate build is `artifacts/research/startup-underline/up-draw-trace64/d3d9-menu-up-trace64.dll` (134,144 bytes, i386, required Direct3D exports verified, SHA-256 `667FE8D2472BDC0D8D5433EC09E865551E9EC4365C92CC9C29F2073C14DED232`). It is staged as `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; the replaced 16-payload build is preserved as `artifacts/research/startup-underline/up-draw-trace64/d3d9-before-up-draw-trace64.dll`. The installed game was not changed. The trace only observes and forwards draws; no underline correction has been applied. The next run should briefly select each main-menu entry through CREDITS, then leave CREDITS selected so the expanded capture can include the selection geometry.

### 2026-10-12 geometry-aware immediate-mode capture

The user confirmed CREDITS was selected for PID 31792. The stable trace snapshot is `artifacts/research/startup-underline/up-draw-trace64/gizmo86-d3d9-menu-up-20261012-pid31792-credits.log` (228,931 bytes, SHA-256 `936AA982CE0B9C3A462CE80A2B9C6544B6B3F26E3903F916BED6549E3EEB36C5`). It contains 153 immediate-mode geometry records. The saturated text signature `caller=0x6C5688B6`, `texture=0x0C75F5E0` contains all five menu-label rows and the `Spacebar SELECT` footer. Its 64 records cover 52 distinct screen rectangles: `NEW GAME` at y=160.125, `OPTIONS` at y=212.25, `LOAD GAME` at y=232.125, `QUIT` at y=303, `CREDITS` at y=340.875, and the footer at y=611.25. No captured quad had both a width of at least 35 pixels and a height of at most 18 pixels. That is not proof of absence because the signature reached the 64-record limit.

A repeated rectangle at x=307.652..330.420, y=160.125..203.250 has identical vertex positions and texture coordinates in records 1 and 53, while its packed color changes from `0B0E1007` to `0B0E1010`. This confirms that animated diffuse color consumes extra payload slots even when the geometry is unchanged.

The next bounded diagnostic now fingerprints observed 28-byte XYZRHW/diffuse/UV vertices without the packed diffuse-color bytes at offsets 16..19. It still records the complete first payload, including color, and allows 128 distinct geometry payloads per signature. Build: `artifacts/research/startup-underline/up-draw-geometry-dedup/d3d9-menu-up-geometry-dedup.dll` (133,632 bytes, i386, required exports verified, SHA-256 `78D205F94077A8FE1B6F1DCB99C396D8BA09D798EC880C5606842C824797F925`). It is staged in the disposable game as `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; the replaced 64-payload DLL is backed up at `artifacts/research/startup-underline/up-draw-geometry-dedup/d3d9-before-geometry-dedup.dll`. The installed game was not modified. The user needs to repeat the menu pass on this diagnostic; no underline fix has been applied.

### 2026-10-12 geometry-deduplicated Credits capture

The user confirmed CREDITS selected for PID 18352. The stable full trace is `artifacts/research/startup-underline/up-draw-geometry-dedup/gizmo86-d3d9-menu-up-20261012-pid18352-credits-geometry-dedup.log` (197,862 bytes, SHA-256 `79D0600B4B5E4BC5F65101520E91F7E6AD4D9A95164B8CD36939C7A725A35E2F`). The geometry-aware fingerprint captured 133 UP-draw payloads without reaching its 128-entry cap. The text/icon signature has 52 unique rectangles and covers the five menu-label rows and footer. None has both a width of at least 35 pixels and a height of at most 18 pixels. The immediate-mode path therefore does not contain the visible thin underline in this run, within the recorded menu phase.

The same trace contains fifteen cached-buffer draw candidates and six small WRITEONLY buffer snapshots. No later `menu VB` update was recorded while the user moved through the menu. Two two-triangle candidates share buffer `0x0C780DE0` and bind different 256x256 textures (`0x12033360`, `0x120343A0`); another two-triangle candidate uses buffer `0x0C77E420` and texture `0x11E6B7C0`. Their geometry and textures are not yet associated with the underline assets. These cached-buffer candidates are the next lead; the immediate-mode search is closed for this run, not proven globally impossible.

The disposable game was on CREDITS with the geometry-deduplicated diagnostic loaded. That process was closed normally before staging the next diagnostic. The installed game was not changed. No underline fix has been applied.

### 2026-10-12 candidate texture capture staged

A read-only review decoded the cached vertex snapshots for the small two-triangle candidates. Their vertices are model-space surfaces, not thin screen-space underline geometry. The next useful check is the texture content and UV region, especially for the three previously observed 256x256 texture bindings (`0x12033360`, `0x120343A0`, and `0x11E6B7C0`).

The new opt-in `GIZMO_MENU_VERTEX_TRACE` diagnostic captures at most eight distinct 256x256 textures bound to the scoped two-triangle, 64-byte-stride menu meshes. It calls `LockRect` with `D3DLOCK_READONLY`, writes supported DXT1/2/3/4/5 or common 16/32-bit pixel formats as standard DDS files beside the diagnostic DLL, and logs unsupported/non-lockable formats. It does not change texture bytes or render state. Each output name includes the process ID so prior captures are preserved.

The initial texture-capture build (126,976 bytes, SHA-256 `3F62A1A2323D19436632CFABD0531803B30BC0FA35482BDA9A1B8DC2AC5E4947`) was staged without `-StartupTrace`, so `bridge_draw_menu_phase` never armed. PID 2324 produced a final 106,811-byte general draw log but no menu candidates and no DDS files. The preserved log is `artifacts/research/startup-underline/menu-texture-capture/gizmo86-d3d9-unarmed-20261013-pid2324.log`, SHA-256 `FF959A05A2B464E9E9E0795721004212DF8B5D6D9E1F8EE0836A51203BC07498`. That DLL is preserved as `d3d9-menu-texture-capture-unarmed.dll` and `d3d9-menu-texture-capture-unarmed-staged.dll`; the prior geometry-deduplicated diagnostic is preserved as `d3d9-before-menu-texture-capture.dll`.

The corrected build includes both `-MenuVertexTrace` and `-StartupTrace`. Build: `artifacts/research/startup-underline/menu-texture-capture/d3d9-menu-texture-capture.dll`, 137,216 bytes, i386, required Direct3D exports verified, SHA-256 `198FB4EF67AB7A204349F82C10B20DAB235E66AEE7AAA4D14F38AC2FD125134C`. It is staged as `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; the unarmed staged DLL was backed up and both its backup hash and the corrected staged hash were verified. PID 2324 was closed normally before the swap. The disposable game is ready for a fresh run; the installed copy remains untouched. The corrected run should arm after the five menu-text owners appear and then report candidate DDS paths and texture format/lock status. No underline fix has been applied.

### 2026-10-13 corrected Credits texture capture

The user completed the menu pass on PID 13220. This run confirms the five main-menu text owners and logs `menu D3D trace: armed after five main-menu text owners`. The preserved snapshot is `artifacts/research/startup-underline/menu-texture-capture/gizmo86-d3d9-menu-texture-20261013-pid13220.log` (206,827 bytes, SHA-256 `80A8FCC25E3764DBB7A2DAE2383CE940FA2C9F230AEA1C810B82C9467CA1AFA0`). It contains 151 deduplicated UP-geometry records and no quad meeting the broad underline-like bound of width >=35 pixels and height <=18 pixels.

The diagnostic saved three 256x256 `A8R8G8B8` DDS textures with `D3DLOCK_READONLY`; all locks and file writes succeeded. PNG inspections are preserved alongside them:

- `gizmo86-menu-texture-13220-00.png` is the column/art atlas, captured from texture pointer `0x10822460`.
- `gizmo86-menu-texture-13220-01.png` contains the book-page drawings, captured from `0x10822580`.
- `gizmo86-menu-texture-13220-02.png` contains book-cover/page and hand artwork, captured from `0x106902E0`.

The two-triangle 64-byte-stride mesh `0x0C378860` uses the first two textures with the same four vertices. Its UV1 range is approximately U `0.003..0.089`, V `0.332..0.663` (a narrow vertical strip along the left edge of the atlases), not the visible horizontal underline. Mesh `0x0C3675C0` uses the third texture with UV1 approximately U `0.892..0.902`, V `0.303..0.358`, a small region in the cover/hand atlas. These candidate meshes are now excluded as the underline source; the trace does not exclude all buffered UI geometry or another producer.

The incorrect first build and its no-capture log remain preserved. No underline fix has been applied. The next diagnostic should widen the menu-phase D3D capture to small buffered draws across callers and primitive types, rather than repeat the known-silent `EUIDDMenuIconItem`/`EUIDDShaderIcon` scopes or the ruled-out immediate-UP and three atlas candidates.

### 2026-10-13 underline asset identification and focused texture trace

The asset collection confirms the three menu underline variants are real 128x64 PC TXFL textures: book_ui_underline1a, book_ui_underline1b, and book_ui_underline1c. Each is 9,260 bytes, format ID 0x088D (BytePalette), subformat 2, flags 0x0480, and has no mip levels. Their decoded PNG references contain three different thin transparent strokes. The corresponding 113-byte Book_UI_Underline1a/b/c shader entries each have one layer. Their first-layer texture IDs at offset 0x3E match the respective texture entries' stored IDs in textures.arc/index.ind:

| Variant | Stored texture ID |
|---|---:|
| book_ui_underline1a | 0x75DF666E |
| book_ui_underline1b | 0xECD637D4 |
| book_ui_underline1c | 0x9BD10742 |

This is strong source-data evidence that these three assets are the selected-item underline animation. It does not yet map them to runtime D3D texture objects or prove which variant is active at each menu selection.

The PID 13220 texture capture could not have captured these assets: its texture dumper required exactly 256x256 dimensions and was reached only from the 0x69FCC1 cached triangle-strip path. Its three 256x256 captures are unrelated atlases. The existing UP trace has a rare 128x64 candidate binding at pointer 0x103C5480, but its one recorded quad has zero width at x=687.875 and lies in the footer region; this does not match the visible underline.

A new opt-in trace now checks all four D3D9 draw methods while the main-menu trace is armed. It records and captures every bound 128x64 texture, deduplicated by runtime pointer and draw signature, using the existing read-only LockRect DDS writer. The source change is in native/d3d9proxy/draw_trace.h. Build: artifacts/research/startup-underline/underline-resource-trace/d3d9-menu-underline-resource-trace.dll, 138,752 bytes, i386, required exports verified, SHA-256 1A5E8D4AC13B85337175B060835724B2C082EA68F4910570FCDB35DC7E79BE2C.


### 2026-10-13 runtime binding and underline fit correction

The user completed the menu pass on PID 8504 at 1280x720 and left CREDITS selected. The diagnostic snapshot and three DDS captures are preserved under `artifacts/research/startup-underline/underline-resource-trace/pid8504/`. The 128x64 A8R8G8B8 captures map exactly to the PC source assets after the expected vertical texture flip: capture 03 is `book_ui_underline1a`, 04 is `book_ui_underline1b`, and 05 is `book_ui_underline1c`. Pillow RGBA pixel differences are zero for each flipped source/capture pair.

All three assets are submitted as 28-byte XYZRHW quads through `DrawIndexedPrimitiveUP`, with caller return address `0x6C56706A`, triangle-list topology, two primitives, four vertices, and 16-bit indices. The capture includes the actual submitted vertex bytes and bounds. This closes the texture and draw-path identification gaps from earlier entries in this document.

The 1280x720 run logs the existing text/image transform as a centered 640x480 fit (`fx=0.75`, `fy=1.0`, `ox=160`, `oy=0`). The underline quads bypass those image and glyph callsite hooks, explaining why their position diverges from the now-correct menu text. The runtime correction applies that same point transform to only the verified underline signature: return address `0x6C56706A`, a 128x64 A8R8G8B8 texture, a four-vertex 28-byte indexed quad on the backbuffer, with `ui_scale` enabled. At 4:3 the transform is identity; at 1280x720 it compresses horizontal coordinates into the centered 4:3 region. This uses the emitted quad geometry rather than hard-coded menu row coordinates.

The first shipping-style test build was staged in the disposable game as `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll` with its INI unchanged. PID 22376 logged successful wrapper installation but no `menu underline fit` records. This means the candidate predicate did not reach an adjustment; the first test build is not considered a fix.

A bounded probe build is now staged for the next disposable run. It logs the caller and draw signature for the measured site, reports candidate 128x64 textures, and explains backbuffer/viewport rejection. Build: `artifacts/research/startup-underline/underline-fit-probe/d3d9.dll` (142,336 bytes, i386, required exports verified, SHA-256 `35E9D4DE2BFC126B7204B986C69EF2EEED35C2D91125066C6F99866FD1987B9C`). The previous shipping-style test DLL is preserved as `artifacts/research/startup-underline/underline-fit-probe/d3d9-before-underline-fit-probe.dll`; the installed game and disposable game's settings file remain unchanged. Continue from the probe evidence before claiming visual correction.

### 2026-10-13 underline-fit probe and startup movie-open trace

The disposable game was relaunched and left on CREDITS (PID 7372, 1280x720 windowed, UI scale enabled). The probe log snapshot is `artifacts/research/startup-underline/underline-fit-probe/pid7372/gizmo86-d3d9-menu-underline-fit-probe-pid7372.log` (208,845 bytes; SHA-256 `2554A6B692CD09774A1BA77C92A8B4F1812A81F7E02B2D4FBEFF30CE26DD71D`). The staged `d3d9.dll` hash matches the build at `35E9D4DE2BFC126B7204B986C69EF2EEED35C2D91125066C6F99866FD1987B9C`; the disposable INI was only read.

The fresh trace records repeated `menu underline candidate` entries (log lines 875–922), each a 4-vertex / 2-primitive / stride-28 indexed quad bound to a 128x64 A8R8G8B8 texture. The reported caller is `0x6C56721A`. `native/d3d9proxy/ui_scale.h` still compares against `0x6C56706A`, and only emits the detailed probe when that matches. This run has no `menu underline probe`, `rejected`, or `fit` record. It explains why the fit path did not execute but does not yet validate a replacement caller predicate. Captures 03–05 have hashes identical to the earlier source-matched `book_ui_underline1a/b/c` captures from PID 8504.

The 2026-10-13 cold-launch-to-CREDITS trace records successful Bink opens in order: `001b.smo`, `001.smo`, `001c.smo`, `002.smo`, then later `003.smo` and `004.smo`. Astra independent review confirmed that these are successful opens and that the older no-video conclusion missed the `.smo`/`BIKi` media family. The open order alone does not classify startup logos versus menu, credits, or story cinematics. The corrected project account is in `docs/GAME-RUNTIME.md` §§4–5 and `docs/RESEARCH.md`; the focused review prompt and preserved artifacts are in `docs/ASTRA-REVIEW-PACKET-20261013.md`.

### 2026-10-13 independent review: caller provenance and safe next steps

Astra disassembled the two preserved diagnostic DLLs. PID 8504’s `0x6C56706A` is RVA `0x706A` inside the prior Gizmo DLL; PID 7372’s `0x6C56721A` is RVA `0x721A` inside the current DLL. Both are return addresses from the same forwarding operation in `BridgeStartupStillPrimitive`; the build moved that operation by `0x1B0`. PID 7372’s `0x6C56DBD7` is RVA `0xDBD7` in `BridgeUnderlineDrawIndexedPrimitiveUP`, the next wrapper in the chain. These addresses are shim internals, not engine callsites. Hook order is visible in `native/d3d9proxy/proxy.c`; the hard-coded comparison is in `native/d3d9proxy/ui_scale.h`.

The preserved engine image has the patched render callsite at `0x69C74C` (`module.bin` mapped at `0x400000`). `BridgeStartupStillPrimitive` is demonstrably shared by the menu underline, despite its name. The probe’s quad and texture tests pass, but the hard-coded caller comparison returns before the backbuffer and viewport checks; no fit record therefore says nothing about those later guards. Do not replace one compiled return address with another. The safer design is to apply the underline transform explicitly in the verified shared wrapper or pass a stable scope marker, match the three known underline resources narrowly, and preserve animated partial/zero-width segments. Implementation remains pending.

For the skip, `BridgeVideoOpen` logs only after the real BinkOpen returns a non-null handle. The six `.smo` opens are genuine, but the run has no timestamped title/menu/credits markers. The sequence does not yet identify a startup-only set or prove completion. A global Bink bypass is unsafe because the Bink library also serves `.dee` streams. Next evidence should correlate movie owner, selector, filename, open/first-frame/close events and visible state; only then should a bypass follow the normal completion path for a confirmed startup-only clip.

### 2026-10-13 stable underline identity and fit implementation

`native/d3d9proxy/ui_scale.h` now identifies the three underline resources by their captured 128x64 A8R8G8B8 pixel payloads, rather than by a return address inside the rebuilt proxy. The capture bytes match `book_ui_underline1a`, `book_ui_underline1b`, and `book_ui_underline1c` (the source-to-capture pixel comparison is recorded above). Their 64-bit FNV-1a payload fingerprints are `D74F7507B2D498F9`, `064D5DB78FF26104`, and `6167A86B11721EF9`, respectively. A small per-texture cache avoids locking and hashing these textures on every draw.

The adjustment now requires the observed triangle-list quad, four vertices, 28-byte stride, 16-bit indices, exact index order `0,1,3,1,2,3`, one of the three content fingerprints, the backbuffer as render target, the full backbuffer viewport, and `ui_scale=1`. It applies the same half-pixel fit transform used by the existing glyph/image path: at 1280x720, X is compressed by 0.75 into the centered 4:3 area and Y is unchanged. The affine transform also preserves animated segments when their width reaches zero. The engine geometry and animation remain intact.

The test helper compiled as a 111,616-byte i386 D3D9 proxy with both required `Direct3DCreate9` exports verified (SHA-256 `9FB7734075B241DEDFFBF5602E7853F3C404D1F28F27F3BA6575F9605833F129`). It is staged at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`. The previous proxy was preserved at `artifacts/research/startup-underline/underline-identity-fit/d3d9-before-identity-fit.dll` (SHA-256 `35E9D4DE2BFC126B7204B986C69EF2EEED35C2D91125066C6F99866FD1987B9C`); the disposable INI and installed game were not changed.

The user visually confirmed that the QUIT and OPTIONS underlines now sit correctly in the 1280x720 disposable run. This closes the underline-fit portion of R03. The startup still image and broader R03 interaction/aspect acceptance remain open. R09 remains a separate stage: startup Bink logging still needs timestamped owner/selector/frame/state evidence before a skip toggle is safe.

### 2026-10-13 centered fit for additional 2D UI quads

The accepted centered 640x480 fit is extended from the three underline textures to other small screen-space quads. The shared `DrawIndexedPrimitiveUP` wrapper now matches four-vertex, two-triangle, 28-byte quads with either of the two common six-index orders, and requires the real backbuffer and full viewport. On the general path it also requires the fixed-function `XYZRHW | DIFFUSE | TEX1` vertex format. The verified startup/menu producer gets a narrow trusted path for the underline and other quads submitted through that same engine callsite, since its vertex format query can differ.

The existing image/glyph producer retains its prior centered transform. When it has already fitted a quad, it submits through the saved original D3D method so the shared wrapper cannot transform it a second time. The startup still and video handlers use the same bypass after applying their own source-aspect fit/crop. Full-screen quads remain under those dedicated image/video paths. The book and HUD camera corrections are unchanged.

For 1280x720 this uses `fx=0.75`, `fy=1`, and a 160-pixel horizontal offset, matching the user-accepted underline mapping. Other aspect ratios derive the same fit from the 640x480 reference. Build output is `gizmo86-rest-ui-fit-stage/artifacts/ui-fit/d3d9-ui-fit.dll` in the task workspace: 110,592 bytes, i386, both undecorated Direct3D exports verified, SHA-256 `AEFB7443863AC224D1E6EC68C9953DE057B7763A6C2B6142166B52C36D3D8F6E`.

This is a build result only; the disposable game has not yet been run with this broader filter. The user's QUIT/OPTIONS confirmation applies to the earlier underline-only build. Broader screen-space UI acceptance is pending. Buffer-backed and non-quad UI draws are not covered by this bounded extension and need capture evidence before they are changed.
### 2026-10-13 1080p cutscene, pause, and shop follow-up

The user's four screenshots (`C:\Users\Nick\Pictures\Screenshots\Screenshot 2026-10-13 110750.png` through `111005.png`) show: a second, legacy-looking horizontal bar during an engine-rendered 3D story scene; gray side corners around a later bar; the pause scene's world view constrained to a centered 4:3 region; and the Shaman Shop `Mystery Item` underline left/up of its intended position. The user's 1920x1080 disposable run log confirms the proxy requested 1600x1200 from the engine, applied 1920x1080 windowed, and installed the camera, viewport, video, and UI hooks. The user also reports that the 4:3 bars appear when entering a new area, so area transitions are a separate required capture condition alongside the 3D story cutscene.

Static code evidence narrows the pause/cinematic lead: `BridgeWorldViewportMatrix` currently rejects a viewport unless `X==0` and `Width==backbuffer width`. A centered 4:3 viewport therefore bypasses its projection correction. This is a confirmed guard but the screenshots alone do not prove that this viewport state produced either symptom. The broad screen-space quad fit also has no caller or bound-texture identity check; the capture does not yet establish whether it moves the cinematic bars. The shop underline's producer and source coordinates remain unidentified, so no offset is guessed.

A read-only trace build is staged in the disposable game for the next user-controlled run. It uses `-RenderTrace -DrawTrace -MenuVertexTrace`; the staging copy raises matrix samples from 24 to 96 and viewport-change samples from 32 to 512. The build is 140,288 bytes, i386, with undecorated `Direct3DCreate9` and `Direct3DCreate9Ex` exports; SHA-256 `606D082DF74B2D33E0B28516E304B40602B59AF41B12B6D77870EA939934A700`. The previous disposable DLL is backed up at `D:\AI\Projects\Gizmo86\artifacts\research\aspect-ui\d3d9-before-diagnostic-20261013.dll` (SHA-256 `AEFB7443863AC224D1E6EC68C9953DE057B7763A6C2B6142166B52C36D3D8F6E`). This trace build does not change rendering. The installed game remains untouched. Visual correction is pending trace evidence and user acceptance.

### 2026-10-13 1920x1080 area-transition trace: first capture and targeted follow-up

The user's run from the disposable executable was captured as PID 25644. Its log is preserved at `artifacts/research/aspect-ui/viewport-trace-20261013-pid25644.log` (733,920 bytes; SHA-256 `34CF8C28B7BD82FE7843D400020420DDCAFB87D8A0AFD7D7C7923627AD8201B4`). It confirms the 1920x1080 window and the existing camera/viewport hooks were active. The main-camera callback received 4:3 aspects 1.333333 and 1.310000 and rewrote them to 1.777778; the sampled other-camera calls already used 1.777778.

The first trace's 512 viewport samples were exhausted between ticks 58219046 and 58222265, about 3.2 seconds into the animated letterbox sequence. They show full-width 1920x796 (2.412:1) and 1920x984 (1.951:1) views, the 1920x1080 frame, and 64x64 shadow views; none of the captured large viewports had a 4:3 ratio. The retained viewport samples contain no 4:3 state. The log has no scene marker to correlate the reported area transition to those samples, so this capture does not explain its bars. The trace does confirm that the logged cutscene letterbox animation uses changing full-width viewports.

A focused, read-only diagnostic has replaced the first trace DLL in the disposable game. It records only large 4:3 viewport candidates and distinct unrecognized camera calls with 4:3 aspect, avoiding the opening letterbox samples and repeated draw-call noise. Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-aspect-ui-diagnostic-20261013\artifacts\aspect43-trace\d3d9.dll` (118,784 bytes, i386, exports verified; SHA-256 `F01554123E43510BC9DAE13B677D22CCC56792CF11A0BA0F1CA3EE34B4924DAB`). The preceding diagnostic DLL is preserved in the task workspace as `artifacts/aspect43-trace/d3d9-before-candidate-trace.dll` (SHA-256 `606D082DF74B2D33E0B28516E304B40602B59AF41B12B6D77870EA939934A700`). No visual correction was made; the area-transition, pause-view, and shop-underline causes remain unproven pending the focused capture.
### 2026-10-13 focused 4:3 trace result (PID 6176)

The filtered diagnostic DLL was loaded in the disposable game. The full log is preserved at `artifacts/research/aspect-ui/area-transition-43-trace-20261013-pid6176.log` (326,080 bytes; SHA-256 `040CF4A44D3179AD35160AFBB2CD29E7C6DF3E14F1FCCA4CF1C35C2ECBB60FBB`). Its startup line confirms the intended filtered trace was active (96 distinct matrices maximum; candidate 4:3 viewports only), alongside the camera, world viewport, HUD, and video hooks.

The candidate channels recorded **zero** `aspect trace viewport43` and **zero** `aspect trace camera43` samples. The recognized world camera did receive 4:3 inputs 1.333333 and 1.310000 and rewrote each to 1.777778; the sampled other-camera callbacks already used 1.777778. The general viewport correction logged full-width 1920-pixel viewports while the opening letterbox changed height (1076, 1070, 1064, 1058, 1052). No scene marker ties these records to the exact new-area transition, so they do not prove what drew the reported bars.

This rules out a large 4:3 viewport and a 4:3 projection callback **in the captured trace**, but the bars remain unexplained. The trace's first 24 generic quad records and all 400 engine image/glyph fit records were spent on repeated geometry for the visible `24 hours earlier` banner (bounds near x=591..1329, y=919..1005). They do not include a bar-shaped quad. Source review found a plausible path: both `BridgeUiPrimitive` and `BridgeAdjustUiQuad` center-fit partial screen quads at 1920x1080 using X factor 0.75 and +240 px offset; a wide shallow overlay could therefore become a centered 1440 px bar. The full-screen image fit can also center a 4:3 texture using its active UV aspect. These are hypotheses, not confirmed causes. No rendering change is justified by the capture.

A second focused, read-only trace is now staged in the disposable game. It logs only full-frame or wide edge-band quads at the two centered-fit paths and the full-screen image fit, including producer/caller, texture pointer and properties, viewport/target, source and output bounds, UVs, and vertex colors. Repeated geometry is deduplicated so animated banner frames cannot consume the sample allowance. Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-aspect-ui-diagnostic-20261013\native\artifacts\aspect-ui-trace\d3d9-aspect-ui-trace.dll` (122,368 bytes, i386, exports verified; SHA-256 `847DEC8F96CF1228FD1091A46CFCC9DCAA0D9C62AD20299D0B56105CA1903914`). Staged at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; previous focused DLL preserved at `artifacts/research/aspect-ui/d3d9-before-aspect-ui-trace-20261013.dll` (SHA-256 `F01554123E43510BC9DAE13B677D22CCC56792CF11A0BA0F1CA3EE34B4924DAB`). This build changes logging only. If it records no matching band or fitted 4:3 full-frame image during the transition, then proceed to direct D3D viewport/scissor/render-target and draw-state tracing. The installed game remains untouched.

### 2026-10-13 1920x1080 edge-band trace and width correction

The user left the disposable game at the Shaman Shop with Mystery Item selected. PID 38560 produced the preserved trace at artifacts/research/aspect-ui/shaman-shop-aspect-ui-trace-20261013-pid38560.log (351,147 bytes; SHA-256 6AA02999B2529ACAA034A3F16D7BBAE96E1A3A7F1F4DB5F084E6985EFC418163). The trace confirms a 1920x1080 window, camera aspect rewrites from 1.333333 and 1.310000 to 1.777778, and no recorded large 4:3 viewport or distinct 4:3 camera callback.

The trace captured top and bottom animated black edge quads with source bounds spanning x=0..1920. They use a shared 8x8 DXT1 texture and uniform vertex color 0x7f000000. The current centered UI fit moved their bounds to x=239.88..1679.88, which confines the bands to the centered 4:3 UI area and can expose the gray corners seen in the screenshots. The logged bands grow to about 145 pixels high. This establishes a concrete transform bug for that signature.

The records first appear during the opening animated bars. The trace deduplicates repeated geometry and has no scene marker, so it cannot tell whether the reported new-area transition reuses the same bars. The shop pass reached several larger 128x128 UI quads, but this trace only retained full-frame and wide edge-band candidates; it did not record the thin Mystery Item underline. That underline still needs a separate capture.

native/d3d9proxy/ui_scale.h now recognizes only full-width top/bottom edge quads with the observed 8x8 DXT1 texture and exact black vertex color. It preserves their full X span and retains vertical fitting. Other UI quads still use the existing centered transform. The project release build is archived at artifacts/research/aspect-ui/letterbox-width-fix-20261013/d3d9.dll (112,128 bytes, i386; both required Direct3D exports verified). This fixes the observed bar narrowing in code, but visual acceptance is pending.

The previous diagnostic DLL is preserved at artifacts/research/aspect-ui/d3d9-before-letterbox-width-fix-20261013.dll. After the user confirmed the disposable game was closed, the release DLL was staged at D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll (112,128 bytes; SHA-256 4A9C2F21E110CCF137B26E363E60E91C4C307A6995F1D2435F4E488347D4F549). The installed game remains untouched. Visual acceptance is pending: launch the disposable copy at 1920x1080 and trigger the same new-area transition. Check that the bars reach both window edges without gray corners. After that, capture the Shaman Shop underline separately with a broader small-quad trace.

### 2026-10-13: focused pause-background and Shaman Shop capture staged

The earlier PID 38560 pass reached the Shaman Shop but used an edge-band-focused diagnostic. It recorded no small menu draw geometry or texture-binding records, so it could not identify the Mystery Item underline. Its general renderer trace allowed only 24 matrices per kind and 32 viewport states; the capture also lacked a pause/shop marker. The accepted black-edge correction remains in the current build.

A new diagnostic build adds bounded evidence for the two remaining symptoms. `render_trace.h` records up to 96 distinct matrices per kind, 128 distinct viewport plus render-target/backbuffer states, and 64 distinct perspective matrices whose axis ratio is near 4:3. It records viewport origin and target dimensions, so a centered 1440x1080 viewport can be distinguished from a 4:3 offscreen target. `camera_aspect.h` adds deduplicated records for non-main engine cameras that submit 4:3 aspects. `-StartupTrace -MenuVertexTrace` records small menu draw geometry and bound textures after the main menu appears. These probes forward without changing draw or matrix state; the only runtime behavior change is the already requested 4:3 startup splash fit.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-shop-trace-build\d3d9-pause-shop-trace.dll` (154,112 bytes, i386, required exports verified; SHA-256 `638A63F6ECB6359D2C85F531D98D565A9EA16CF8FBF23CC5F50CEA86E57D0130`). It is staged at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`. The 4:3 splash release DLL is preserved as `d3d9-before-pause-shop-trace.dll` in the build folder. Current disposable config is 1920x1080 windowed, `ui_scale=1`, and video FIT.

Next capture needs one disposable run: enter gameplay, open the pause book, then enter the Shaman Shop and leave Mystery Item selected. This records the startup-to-shop draw stream and the pause/menu camera states in one pass. No pause-background or shop-underline rendering change is justified until that trace identifies the responsible viewport/projection and underline draw.

### 2026-10-13 focused pause/shop trace rerun

The previous capture did not use the independent pause/shop probes. A focused build was created at `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-shop-focused-trace\d3d9.dll` (160,256 bytes, i386, required D3D9 exports present; SHA-256 `65B801196CA2005B2FA84F80B3C30476BA70B5E6237918286BD0688662E962D6`). It is staged only in `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`.

Fresh process PID 36552 loaded that exact local proxy alongside the system D3D9 runtime. The disposable configuration is windowed 1920x1080, `ui_scale=1`, video FIT. The startup trace records `001b.smo` at 640x480 (4:3); the 512x512 splash texture is drawn into x=240..1680, y=0..1080 (1440x1080, centered 4:3). These geometry measurements support the requested 4:3 splash and source-aspect video behavior. Later intro clips `003.smo` and `004.smo` have opened.

At the latest snapshot the game was still in the intro sequence. The partial log is preserved at `artifacts/research/aspect-ui/focused-rerun-20261013-pid36552/startup-partial-gizmo86-d3d9.log` (181,286 bytes; SHA-256 `03BAAF16AB59F9AC37B98F6FC56AD9EBF7155E01ECAA52CCB52943E84BD9B720`), with the loaded DLL beside it. No focused pause/shop viewport or underline geometry has been logged yet, so the pause background and Mystery Item underline remain unfixed. Continue this same run to gameplay, pause, and Shaman Shop with Mystery Item selected; then inspect the new log before applying either rendering correction. The installed game has not been changed.

### 2026-10-13: Mystery Item capture and targeted correction

The focused capture from disposable PID 40376 is preserved at `artifacts/research/aspect-ui/shaman-shop-pause-capture-20261013-pid40376/gizmo86-d3d9.log` (1,632,557 bytes; SHA-256 `3A7475D1F5473D41F5D6FB01DB0C5A974CF012F9671E0EDD0705345008C3800B`), with the captured menu textures in the same folder. The user reported Mystery Item selected. The trace recorded 43 underline geometry entries across the three fingerprinted 128x64 assets. The lower row group spans x=920.219..999.531 and y=735.750..879.750 in the 1920x1080 frame; an earlier pause-page group is near y=666..812. The selected shop line is visibly left/high in the supplied screenshot, while the captured lower-row bounds identify the draw to target.

The captured viewport candidate is `view=0,29 256x198`, target 256x256, backbuffer 1920x1080, `same=0`. It is an offscreen book-sized render state and does not establish the pause world background's viewport. The engine viewport callback did not capture a centered 4:3 backbuffer viewport. The earlier broad trace's caps and lack of a direct D3D viewport hook leave the pause-background cause open.

`ui_scale.h` now fingerprints only the three known underline textures and applies a narrow row adjustment when the fitted quad falls in the captured Shaman Shop band. At 1920x1080 it moves the quad 48 pixels right and 10.8 pixels down; the proportional values preserve the same relative adjustment at other resolutions. The condition excludes the earlier pause-page underline. Visual confirmation is pending; this is a measured-position correction but still needs the user to check it in the game.

The diagnostic now also wraps `IDirect3DDevice9::SetViewport` in `GIZMO_PAUSE_SHOP_TRACE` builds. It forwards each call unchanged and independently records candidate viewport/render-target/backbuffer states, including the caller address. This should identify a pause background viewport if the game sets one directly through D3D rather than the engine callback. The build is `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-shop-ui-fix-20261013\d3d9.dll` (163,840 bytes, i386, required exports present; SHA-256 `D1DF6E4DA8A257AB40FEFEE28C338B3608A935966F22A16D5FB392B44A006434`). It is staged only at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; the prior diagnostic is preserved at `artifacts/research/aspect-ui/before-shop-underline-fit-20261013/d3d9-before-shop-underline-fit.dll` (SHA-256 `65B801196CA2005B2FA84F80B3C30476BA70B5E6237918286BD0688662E962D6`). The installed game was not changed.

Startup evidence from the same earlier pass records `001b.smo` at 640x480 and the square splash texture fitted into a centered 1440x1080 4:3 frame at 1920x1080. This matches the requested original video aspect in FIT mode and 4:3 splash framing. The common UI transform uses a uniform logical 640x480 fit; the user previously confirmed font/book proportions at 960x720. A 1920x1080 visual font check is still pending. The Edge of Reality clip's source dimensions were not identified in this capture.

Next acceptance run: launch the disposable copy at 1920x1080, confirm the Mystery Item underline is under the label, open the pause book and inspect the background, then close the game so the new D3D viewport log can be archived. Do not infer a pause-background fix until a full-size backbuffer state or a visual check supports it.

### 2026-10-13: Astra review and expanded D3D state probe

An independent Astra review found that the first underline fingerprint cache kept raw COM pointers without retaining their lifetime, and that viewport-only tracing could miss a render-target or scissor change. The cache now retains references only for the three positively fingerprinted underline textures, so unknown textures and lock failures are not cached. The shop offset now follows the shorter backbuffer dimension: at 1920x1080 the candidate remains 48 pixels right and 10.8 pixels down. The screenshot supports that direction, but the exact amount and the row-position filter remain provisional until visual acceptance.

The focused probe now observes successful `SetViewport`, slot-zero `SetRenderTarget`, `SetScissorRect`, and scissor-test `SetRenderState` calls. It records the resulting viewport, target/backbuffer identities and dimensions, scissor rectangle, caller address, event name, and result. Candidate state records are bounded to 256 distinct state/event/caller combinations and repeat at most once per second; engine viewport observations use the same sampler. These wrappers forward the original call and do not rewrite render state.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-shop-ui-trace-rerun-20261013\d3d9.dll` (164,864 bytes, i386, required exports verified; SHA-256 `7760F635C22C49A88EB50EDD7D8E8BE559671EC7561B52B63D7418CD40513B0A`). It is staged only at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`. The replaced DLL and log are preserved under `artifacts/research/aspect-ui/before-state-trace-rerun-20261013/`; the prior staged DLL hash was `D1DF6E4DA8A257AB40FEFEE28C338B3608A935966F22A16D5FB392B44A006434`. The installed game was not changed.

Next capture: launch the disposable copy at 1920x1080, check the startup splash and menu font proportions, then enter gameplay, inspect the pause-book background, and visit the Shaman Shop with Mystery Item selected. Keep the game open while inspecting the picture; after that, close it so the new log can be archived. The pause background and shop underline are still unverified. The Edge of Reality clip source dimensions are still unknown.

### 2026-10-13: narrowed splash fitting and stable shop-row correction

The user tested the previous state-trace build (DLL SHA-256 `7760F635C22C49A88EB50EDD7D8E8BE559671EC7561B52B63D7418CD40513B0A`) and reported new left/right bars in the pause/menu background and a still-misplaced Mystery Item underline. The run is preserved in `artifacts/research/aspect-ui/before-ui-regression-review-20261013/gizmo86-before.log` (1,702,082 bytes; SHA-256 `50AABA6B10B94379965B9F903FCE723BCCF22F28C9BAE85FA3CD8B06AC7DDBA5`) with its previous DLL.

The log shows the splash still is a 512x512 texture drawn into a centered 1440x1080 rectangle. The previous `BridgeStartupStillPrimitive` path forced every qualifying full-screen texture on that producer through a 4:3 fit. Astra's read-only disassembly review confirmed the callsite has no splash-specific test, so it could also alter a pause/menu background quad. The current code retains the first qualifying square splash texture and applies 4:3 only to that texture; subsequent full-screen quads follow the configured image Fit/Crop behavior. A bounded trace now records producer, texture pointer and dimensions, UV range, source/final bounds, and viewport for each distinct full-screen texture.

The previous underline candidate used the animated quad's horizontal center. In the trace that center crossed the cutoff as the stroke grew, so only some animation fragments moved. The new match uses the stable lower-row vertical center (74%-78% of frame height) and the known underline texture fingerprints, keeping the existing 48x10.8-pixel correction at 1920x1080 applied across the animation. The amount remains visually unverified; it was not increased without a measured destination.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-ui-r03b\d3d9.dll` (170,496 bytes, i386, both required Direct3D exports verified; SHA-256 `97F9882A2BD76B7E1909892C5F09AAB46FA79A9ACF36A3C4DFE9FD86CD755ACE`). It is staged only at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll` with matching hash. The user-authorized disposable game was closed normally before staging. The installed game remains untouched.

This build was superseded before visual acceptance. Its replacement and the latest trace evidence are recorded below.

### 2026-10-13: pause capture aspect and all Shaman Shop underlines (R03C)

The latest disposable run (PID 44984) showed that the three rotating full-screen pause/shop capture textures are each 256x256 and are submitted over the 1920x1080 backbuffer. With the square texture aspect passed to the generic Fit path, the quad was reduced to x=420..1500, creating 4:3 side bars and further squeezing a captured widescreen frame. The startup splash is a separate 512x512 texture; the intro still/video trace uses 512x256. This distinguishes the pause capture buffers from the splash and prerecorded clip.

`BridgeCropFullImage` now recognizes only a full-screen 256x256 texture on the dedicated startup/full-screen producer as a pause snapshot and bypasses Fit/Crop for it. The original full-backbuffer quad then maps the captured image across the live viewport, restoring its 16:9 display proportions. The 512x512 splash retains its centered 4:3 framing, while other image/video paths continue to use their selected scale mode. Trace output explicitly labels the snapshot class and records its aspect and bounds.

The same run records ten Shaman Shop item-row underline centers at y=318.15, then every 55.35 pixels through y=816.30. Matching the known underline textures against these stable vertical positions applies the already-used +48px horizontal and +10.8px vertical correction to every item row throughout its width animation. The separate Purchase underline is centered at y=953.10; it receives the same horizontal correction and +21.6px vertical movement, placing it a further 10.8px below the regular row correction.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-shop-r03c\d3d9-r03c.dll` (171,008 bytes, i386, required exports verified; SHA-256 `B0A173188F1FDF12B2ACA89294C59A2213E6463E2957426DF92C13667B0AB4EB`). It is staged only at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`, with a matching hash. The previous DLL and latest pre-change log are preserved at `artifacts/research/aspect-ui/before-pause-shop-r03c-20261013/`. The disposable game was closed normally before staging; the installed game was not changed.

Visual acceptance is pending. At 1920x1080, confirm that the pause/shop background fills the viewport without squeezing, the splash remains centered 4:3, several Shaman Shop item underlines remain under their labels, and the Purchase underline sits slightly lower. Leave the game open for visual review, then close it so the fresh trace can be archived.

### 2026-10-13: pause fill and complete book underline coverage (R03D)

FFprobe on the six disposable PC `data/smo` files measured `001.smo`, `001b.smo`, `001c.smo`, and `003.smo` at 640x480 (4:3), and `002.smo` and `004.smo` at 512x448 (8:7). The captured playback sequence is `001b`, `001`, `001c`, `002`, `003`, `004`, making `002.smo` the fourth clip. Neither sample nor display aspect ratio is present in the FFprobe stream metadata; the 8:7 value is the encoded frame ratio.

The 256x256 pause/shop capture is now forced through the Fill path: its screen quad remains full viewport and its UV rectangle is cropped to the destination aspect. This avoids stretching the captured world image and avoids the centered 4:3 side bars that the Fit path produced. The separate 512x512 startup splash remains centered in a 4:3 frame, and Bink clips continue to follow the selected video scaling mode.

The Purchase underline now keeps its own horizontal anchor and receives one row of vertical correction; the previous build shifted it 48 pixels right and twice as far down as the item rows, matching the overshoot in the user's screenshot. The five left-page pause actions (Map, Notes, Options, Save, Quit) now have separate normalized row matches and bounded per-option trace records, alongside the ten Shaman Shop item rows and Purchase. Their current correction is the same measured page shift used for item rows (+48 pixels X and +10.8 pixels Y at 1920x1080); visual confirmation across all five selections is pending.

The trace now includes output UV bounds for full-screen image fitting, so the next run can verify that the pause snapshot is cropped for Fill rather than merely drawn over the full backbuffer. The build is staged in the disposable PC copy only; see the R03D build record below after compilation. The installed game remains unchanged.

R03D build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-shop-r03d\d3d9-r03d.dll` (172,544 bytes, i386, undecorated D3D9 exports; SHA-256 `BC9C1539A01450A208D9A5567A34052A247B7700BACC76B2DCAB7EAC5F069A57`). It is staged as `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`. The prior proxy and log are preserved under `artifacts/research/aspect-ui/before-pause-shop-r03d-20261013/`. The 32 generated `gizmo86-menu-texture-*.dds` debug captures were moved out of the game directory into that archive's `captured-textures` subfolder; no such captures remain in `Game`. The installed game copy was not changed.

### 2026-10-13: automatic underline coverage for all book pages (R03E)

The five pause actions and ten Shaman Shop rows were previously recognized with fixed vertical row lists. That left other entries and nested book pages uncovered. `BridgeAdjustUiQuad` now recognizes any draw using one of the three fingerprinted book-underline textures and applies the same aspect-fit correction as the underline is drawn. It no longer depends on a page name, a row count, or a fixed list of vertical positions, so all current pause-book entries and subpages using those assets are covered, including animated line growth. The lower-right Purchase line is detected from its screen-space quadrant and keeps its distinct horizontal anchor while receiving the vertical correction.

At 1920x1080, the shared correction is +48 px X and +10.8 px Y for ordinary book entries; Purchase receives 0 px X and +10.8 px Y. These offsets are resolution-scaled. Coverage is limited to the three known texture fingerprints; if a page uses a different underline asset, the draw is not changed and should be added from a capture rather than guessed.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-book-auto-r03e\d3d9-r03e.dll` (120,832 bytes, i386, required undecorated exports present; SHA-256 `907890EDB7649241F1D3AB728D1D7431481216A87C6E6EDEE51197FF644B1BEF`). It is staged at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; the previous R03D DLL is backed up as `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-pause-book-auto-r03e\d3d9-before-r03e.dll` (SHA-256 `BC9C1539A01450A208D9A5567A34052A247B7700BACC76B2DCAB7EAC5F069A57`). The installed game copy remains untouched. Visual acceptance is pending: open each pause-book page and move through all selectable entries, including Shaman Shop items and Purchase, to confirm the line tracks its label through the width animation.


### 2026-10-13: fourth-video display aspect and geometry-based book text fitting (R03F)

The fourth observed intro clip, `002.smo`, is encoded at 512x448 (8:7), but its display profile now defaults to 4:3. The override changes the display aspect used by Fit while leaving the source frames unchanged; other clips and the Crop/Stretch choices are not altered.

Book text is submitted as individual glyph quads. During a pause-book snapshot, `BridgeBookTextFitGlyph` groups adjacent glyphs into lines by row, order, gap, and render timing. It measures each line, derives a safe horizontal range from the centered 640x480 book canvas and page fold, and caches a geometry correction for later frames. Overflowing lines translate inward; a line wider than its page scales horizontally to fit. The cache key uses the first glyph's UV signature and measured line origin, not a message string, page identity, menu index, or unlock state. Known underline quads can reuse the nearby line correction, while the existing generic underline adjustment still covers all pages using the three identified underline textures.

The R03F runtime log records a lower-right line at x=1030.89..1666.23 against the page-safe range x=973.50..1642.20. The computed correction is a 24.03 px left translation with no scaling, which brings the line edge to the safe page edge. This verifies the overflow measurement and correction in the running 1920x1080 game. The same run loaded the proxy and opened `002.smo`; the profile in the built source specifies 4:3. The existing runtime logger did not emit a per-clip aspect line for `002.smo`, so that effective ratio has source/build evidence but not a dedicated runtime aspect log. Visual acceptance of both the video proportions and page text remains pending.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-video-text-layout-r03f\d3d9-r03f.dll` (126,464 bytes, i386, required undecorated exports present; SHA-256 `F25FCEF324DF0991E2060355C7516835313191FF9838CB1D0AE39D7460B00408`). The identical DLL is staged at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`. The previous R03E DLL is backed up as `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-video-text-layout-r03f\d3d9-before-r03f.dll` (SHA-256 `907890EDB7649241F1D3AB728D1D7431481216A87C6E6EDEE51197FF644B1BEF`). The installed game was not changed.
### 2026-10-13: centered confirmation text regression and fold-aware fit (R03G)

The R03F screenshot of the centered save-confirmation panel shows letters separating and flickering around the middle of a text row. Source inspection identified the cause: the glyph-line grouping required every glyph to stay on one book page. A centered modal crosses the fold, so its left and right fragments were independently fitted against different page bounds; the line cache also had no expiry when the user changed pages.

R03G keeps a continuous glyph row together as it crosses the fold, then fits that complete row against the full centered book canvas. Lines that stay on one page still use that page's safe bounds. Cached glyph corrections now expire after 250 ms, the line grouping tolerates normal frame timing, and whole-book modal corrections are not reused to move nearby selection underlines. This remains based on rendered geometry and does not name a dialog, string, or menu option.

The user confirmed that the intro videos now look fine after the R03F 4:3 profile change. R03G was built and staged after the report of the text regression. The user later reopened it and confirmed that the centered Save confirmation text remains joined.

Build: C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-modal-text-r03g\d3d9-r03g.dll (126,976 bytes, i386, required undecorated exports present; SHA-256 0D93DEAB88999665B8539C7C1C6F0DD4571731F243E90540B644F053CAE05A12). The identical DLL is staged at D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll. R03F is backed up as C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-modal-text-r03g\d3d9-before-r03g.dll (SHA-256 F25FCEF324DF0991E2060355C7516835313191FF9838CB1D0AE39D7460B00408), with the prior runtime log saved beside it. The installed game was not changed.
User visual acceptance, 2026-10-13: the centered Save confirmation text no longer splits; the R03G fold-aware correction resolves the reported regression. The map-footer fit and generic underline correction are implemented as described below; direct visual acceptance of the map footer remains open.
### 2026-10-13: limits in R03G text fitting exposed by the map screenshot

R03F/R03G contain measured-glyph fitting for pause-book lines, but the map screenshot shows that it did not keep the full control legend inside the right page. The right-page prompt begins with [Spacebar] SELECT and continues to [L Ctrl] LEGEND past the visible book/window edge. The R03F trace recorded a lower-right line extending from x=1030.89 to x=1666.23 and applied a 24.03 px left shift; that trace did not identify the line as the map control legend. The screenshot itself is 1104x648 pixels with a widescreen game viewport; the actual backbuffer resolution is not established by the screenshot.

Book selection underlines are recognized by the shared draw path through three positively identified texture fingerprints, independent of page or unlock state. The current code applies a common fixed shift (+48 px X and +10.8 px Y at 1920x1080), while Purchase keeps a separate horizontal anchor. Recognition covers shared-texture rows as they appear, but the user reports and screenshot evidence show that this does not consistently align every underline with its text. A fourth texture would also need to be fingerprinted.

The staged R03G build is already the build containing these changes: D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll, SHA-256 0D93DEAB88999665B8539C7C1C6F0DD4571731F243E90540B644F053CAE05A12. The latest runtime log records all three identified underline assets at y bands 10 and 11 during the save-confirmation run. The map screenshot contradicts the earlier assumption that the footer was fixed. The runtime evidence only confirms that one lower-right glyph line was fitted; it did not establish that this was the map footer. The fixed shared underline shift (+4.444% of the short viewport side, +1% of viewport height, except Purchase X) is also not enough to establish correct label alignment on every page. The screenshot and user report show text underlines still need position-aware fitting.
### 2026-10-13: map footer and underline mismatch reproduced from screenshot (R03H)

The provided 1920x1080 map screenshot shows the right-page control footer beginning with [Spacebar] SELECT and continuing to [L Ctrl] LEGEND past the right edge of the visible book/window. The final control label is clipped. The game map and its circular markers are visible; the user clarified that “squiggles” means text underlines, not the dotted route paths.

The R03F text-fit trace was previously attributed to this footer without a page identifier. That attribution was wrong: its one 24.03-pixel correction proves only that some lower-right glyph line was fitted. The current code groups glyph quads only during the short pause-snapshot window and learns a line correction across frames; the map capture demonstrates this did not keep the full legend inside the right page. The underline path likewise applies a shared fixed shift to the three known underline textures (+48 pixels X and +10.8 pixels Y at 1920x1080, with a separate Purchase X anchor). This was not a geometry-derived alignment to each selected label and is insufficient for the map/other page layouts.

A bounded diagnostic build was made with RenderTrace, StartupTrace, MenuVertexTrace, and PauseShopTrace. It records lower-right text/underline quad bounds and retains known underline asset geometry. Build: C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-map-layout-r03h\d3d9-r03h-map-trace.dll (178,176 bytes, i386, Direct3D exports verified, SHA-256 7534A7F8832E6C8C5AAD84C17E797986AFA158D737EA43457BDBEBBCAA962B6E). It is staged in the disposable game at D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll. The prior R03G DLL and log are preserved as C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-map-layout-r03h\d3d9-before-r03h.dll and gizmo86-before-r03h.log. The installed game was not changed.

Next capture compares the same map page and its parent-page Map selection at 16:9 and 4:3. This separates the original book layout from the wide-screen transform and records the footer and underline geometry before a new correction is chosen.
### 2026-10-13: static title/menu background Fill (R03I)

The 4:3 runtime trace identified the image after the intro sequence as a 512x256 (2:1) full-screen still on the dedicated startup image path. It was fitted inside a 1280x960 viewport at y=160..800, leaving 160-pixel black bars above and below. The square 512x512 startup splash is a separate texture; the Bink videos use the video scaling path.

R03I recognizes the observed 512x256, 2:1 still only on that dedicated path and forces Fill by cropping its UVs to the viewport. In a 4:3 viewport this keeps the center two-thirds of the source width; on widescreen it crops less. This preserves image proportions while filling the frame. The startup splash, pause snapshot, and video scale setting retain their existing handling. The trace now labels this case `menu_background_fill=1`.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-menu-fill-r03i\d3d9-r03i-menu-fill.dll` (127,488 bytes, i386, required D3D9 exports verified; SHA-256 `36C25E52444B3FB3941929C98430564C7E2DFFC3DE2B7290632A00B81FB43D78`). The identical DLL is staged as `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; the previous DLL and log are saved in the build folder. The disposable game was closed normally before staging. The installed game remains unchanged.

Visual acceptance is pending. On the next run, check the title/menu background in 4:3 and 16:9 for full coverage with no distortion. Also open the pause book and capture the parent page with Map selected; the map-page trace records its footer, but the current map view did not produce a selected-row underline, so the 16:9/4:3 underline comparison remains open.
### 2026-10-13: focus underline alignment only (R03J)

Scope correction: the user clarified that the map's bottom control legend is not a target. Leave that text and its layout unchanged; this stage concerns selection squiggles only.

The prior rule applies fixed, shared X/Y shifts to all three identified underline textures. Since those shifts do not consistently place each squiggle beneath its selected label, R03J adds a bounded read-only geometry trace. It records each nearby pause-book text line's measured X bounds/center and the underline quad's bounds, then associates an underline with the nearest same-page text line. The renderer's underline coordinates are unchanged in this diagnostic build; these paired measurements will drive the alignment rule in the next stage.

R03J build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-underline-trace-r03j\out\d3d9-r03j-underline-trace.dll` (128,000 bytes, i386, undecorated D3D9 exports verified; SHA-256 `E157B778A76DD48025BDF00B4713D7652DD304EF330C0E2E60A2083D42F2013F`). Staged at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; previous R03I DLL is preserved at `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-underline-trace-r03j\d3d9-before-r03j.dll` (SHA-256 `36C25E52444B3FB3941929C98430564C7E2DFFC3DE2B7290632A00B81FB43D78`). The installed game remains untouched.

Next capture: at the existing 16:9 resolution, pause on the book's parent page with Map selected and leave the game open. The trace should pair the selected Map text geometry with its squiggle; no map-footer adjustment is in scope. A second 4:3 capture can follow once the 16:9 geometry is understood. Visual acceptance is pending.
### 2026-10-13: remove the shared rightward squiggle shift (R03K)

The R03J trace showed that a fixed +48 px X translation was being added to every ordinary underline at 1920x1080. Comparing the unshifted three-texture squiggle groups to the neighboring pause-book text extents showed their horizontal centers already coincide: about 620.7 vs 619.8 px, 788.1 vs 789.0 px, and 751.4 vs 751.1 px. The shared offset therefore moves the composite squiggle roughly 48 px to the right of its label. R03K sets that horizontal translation to zero for all identified underline textures; it keeps the existing vertical placement and text-fit behavior. The map footer/control legend is unchanged.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-underline-align-r03k\out\d3d9-r03k-underline-alignment.dll` (128,000 bytes, i386, required D3D9 exports verified; SHA-256 `55D0615EB5E58D61C6D710B696AF91A1C52E5A04CDC75AE590B6D9C5241242B2`). Staged at `D:\Games\Pitfall - TLE - disposable\Game\d3d9.dll`; the R03J diagnostic DLL is preserved at `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-underline-align-r03k\d3d9-before-r03k.dll` (SHA-256 `E157B778A76DD48025BDF00B4713D7652DD304EF330C0E2E60A2083D42F2013F`). The installed game remains untouched.

Visual acceptance is pending. Verify the Map squiggle at 16:9, then cycle the parent pause-book rows and confirm their squiggles stay under their labels. The Shaman Shop Purchase row can be checked separately afterward. The bottom map legend remains out of scope.
### 2026-10-13: match the launch splash to the active resolution (R03L)

The user asked for the `Press ESC to Start` screen to use the game's current resolution aspect. Before this change, the dedicated 512x512 startup splash was deliberately drawn in a fixed centered 4:3 frame, so a 16:9 game window left it narrower than the display. The splash classification is texture-specific and separate from the 512x256 title/menu background Fill and the Bink video scaling path.

R03L replaces only the splash's fixed 4:3 target with the actual backbuffer width-to-height ratio. It retains the established full-texture mapping behavior (including the user's earlier preference to stretch this splash), so 4:3 output is unchanged and widescreen output now spans the configured game aspect. The title background and videos keep their own scaling rules.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-splash-resolution-r03l\out\d3d9-r03l-splash-resolution.dll` (128,000 bytes, i386, required undecorated D3D9 exports verified; SHA-256 `A62EC77DCCE79E92D1E7D9F11A7D108C5853869938A7FB08AC9FEBE35E19B99B`). The previous R03K DLL is preserved as `d3d9-before-r03l.dll` in the same workspace folder (SHA-256 `55D0615EB5E58D61C6D710B696AF91A1C52E5A04CDC75AE590B6D9C5241242B2`). It is staged in the disposable game; the installed game remains untouched.

Visual acceptance is pending: launch the disposable game at 1920x1080 and confirm the Press ESC screen fills the game-resolution frame with the intended appearance. Also confirm that the intro videos and title/menu background still use their existing scaling behavior.

### 2026-10-13 correction and fix: post-video title card Fill (R03M)

The previous R03L change targeted the separate 512x512 launch splash, but the user's screenshot identifies the actual request: the 512x256 title card shown after the intro videos and before the main menu, with the Pitfall logo and “Press [Esc] to Begin.” R03L was the wrong asset. R03M restores the 512x512 splash to its existing centered 4:3 frame and changes only the post-video title card.

The existing Fill rule for the 512x256 card only ran when its incoming quad already covered the full backbuffer. Runtime evidence in the screenshot shows the game submits that card in a narrower centered quad, so the Fill rule was bypassed and black side bars remained. R03M recognizes the card on the dedicated startup image path by its 512x256 texture and 2:1 UV aspect, expands that quad to the current backbuffer bounds, then crops the source UVs to the backbuffer aspect. This fills the game viewport while preserving the artwork's proportions. It leaves intro video scaling and the main menu's later background draw independent.

Build: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\gizmo86-title-card-r03m\out\d3d9-r03m-title-card-fill.dll` (128,512 bytes, i386, required undecorated D3D9 exports verified; SHA-256 `00AA4492C23DE85E635678863A937B1D81EB282DB80E5C4F9C5312ED87A7DE1A`). The R03L DLL is preserved as `d3d9-before-r03m.dll` in the same workspace folder (SHA-256 `A62EC77DCCE79E92D1E7D9F11A7D108C5853869938A7FB08AC9FEBE35E19B99B`). It is staged in the disposable game; the installed game remains untouched.

Visual acceptance is pending: at 1920x1080, confirm this post-video title card fills the viewport without black side bars or artwork distortion. Also confirm the separate square splash remains 4:3.

### R03L/R03M visual result and correction (2026-10-13)

The user reports the post-video title screen still looked the same after R03M and identifies the displayed content as video rather than a 3D-rendered scene. The R03L 512x512 splash-aspect change and R03M 512x256 quad expansion did not produce a visible correction. Both experimental code changes were withdrawn: native/d3d9proxy/ui_scale.h and the disposable game's d3d9.dll are restored to the R03K state (SHA-256 55D0615EB5E58D61C6D710B696AF91A1C52E5A04CDC75AE590B6D9C5241242B2). No title-screen aspect fix is claimed. The R03L and R03M build artifacts remain in the task workspace for audit. The next user-selected stage is R09 startup intro skipping; determine the actual playback/state path before changing it.

### DDS debug capture cleanup (2026-10-13)

The 18 files named gizmo86-menu-texture-8068-*.dds and gizmo86-menu-texture-15376-*.dds were emitted by the DrawTrace debug-capture code during two diagnostic runs. They were moved from the disposable Game folder to D:\Games\Pitfall - TLE - disposable\debug-captures\2026-10-13. The Game folder now contains zero DDS files; the captures remain available for research and were not added to Git.