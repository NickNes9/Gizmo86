# The game process at runtime

Everything here was measured on **2026-10-02** against the installed PC game at
`D:\Games\Pitfall - TLE`. Nothing was inferred from documentation, and nothing is
carried over from a previous session without a measurement attached.

The rule that made these findings safe: **the installed game was never written
to.** Every run used a disposable copy, and both the registry and the install
were proved unchanged afterwards. The verification is recorded in
[Â§ Safety](#safety) because "we were careful" is not a check.

---

## 1. The EXE is packed; a full-source rebuild is unavailable

`Game\PITFALL The Lost Expedition.exe`, 1,850,880 bytes.

| Evidence | Value | What it means |
| --- | --- | --- |
| PE sections | `.text` + `.rsrc` only | No separate import table section worth the name, no `.rdata`, no `.data` |
| Import table | **`kernel32.dll` only** | No `d3d9`, no `user32`, no `gdi32` â€” a D3D9 game that imports none of them |
| `.text` entropy | **7.943** of 8.0 | Indistinguishable from random data; compressed or encrypted |

Three signals agree: the engine is a packed container that decompresses itself
into memory at load. **Consequences:**

- **A full-source rebuild is unavailable from the inspected material.** No
  complete original engine source, build inputs, or dependency implementations
  were found. Decompiler pseudocode is not a complete buildable source tree.
- **Targeted modification remains possible.** A reversible exact-build proxy or
  plugin can alter selected behavior while the original x86 engine remains in
  place. Direct on-disk engine patches and in-memory changes require build
  fingerprints, address/ABI validation, and disposable-copy runtime checks.
- **Do not read a low import count as "the game does not use Direct3D".** It
  does â€” see Â§ 2. The packer resolves its imports at run time.

## 2. What the process actually loads

Enumerated from a **32-bit** host while the game ran (Â§ Method). 77 modules peak.

| Module | Loaded from |
| --- | --- |
| `d3d9.dll` | `C:\WINDOWS\SYSTEM32\d3d9.dll` (WoW64-mapped) |
| `dxgi.dll` | `C:\WINDOWS\system32\dxgi.dll` |
| `binkw32.dll` | **the game folder** |
| `Kbhook.dll` | **the game folder** |
| `DINPUT8.dll`, `WINMM.dll`, `DSOUND.dll` | system |
| `igd9trinity32.dll`, `igdumdim32.dll`, `igdml32.dll` | Intel display driver |

`d3d9.dll` is the only graphics API loaded, and the title screen renders
correctly on this machine, so D3D9 is the real path. Note the Intel D3D9 driver
modules: Intel ships a D3D9on12 mapping layer in current drivers, so parts of
this path may already be translated to D3D12 in hardware.

## 3. App-local DLL interception works on this game

**This is the load-bearing finding for windowed mode and custom resolutions.**

The packed EXE resolves `d3d9.dll` by plain name, which means it could have used
an absolute path or a pre-resolved handle and defeated a drop-in shim. It does
neither, so the ordinary search order applies and the application directory wins.

Measured, on a disposable copy:

```
baseline, no stub:   d3d9.dll | C:\WINDOWS\SYSTEM32\d3d9.dll
stub placed beside
the EXE:            d3d9.dll | C:\...\tle-probe\Game\d3d9.dll
```

The stub was a 3,072-byte assembly exporting nothing, and the game then failed
with a standard `#32770` **"Entry Point Not Found"** dialog â€” which is the
positive result: our file was loaded, and the only reason it failed is that it
does not export `Direct3DCreate9`.

**So every tool built on this mechanism applies unchanged:** Microsoft's
`D3D9On12` (as `d3d9.dll`), `dxwrapper`, `ForceD3D9On12`, `neun-auf-zwoelf`.
Reverting is deleting one file. No existing file is modified.

### Correction worth keeping

Two wrong conclusions were reached in this session before the probe was run, and
both came from reasoning instead of measuring:

1. "The game imports only `kernel32.dll`, so a `d3d9.dll` proxy cannot work."
   Wrong â€” dynamic resolution does not defeat the application-directory search
   order. Â§ 2 and Â§ 3 above are the measurements.
2. "`Kbhook.dll` is loaded by its exact name, so no ASI loader can work either."
   Also wrong in its conclusion: an ASI loader does not need the game to import
   `dINPUT8`; it proxies the system copy, and the game reaching its own DLL by
   name says nothing either way. The loader's existence is still unlocated
   ([EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md) Â§4).

The lesson worth carrying: on this engine, **probe before concluding, and never
conclude from a probe that failed to produce data.** A `Process.Modules` read
that returned 7 modules was a 64-bit/32-bit failure, not a fact about the game.

### What the shim does *not* do

`D3D9On12` is a **translation layer**: it converts the game's D3D9 calls into
D3D12 calls. It does not change the five modes the engine believes exist. That
list lives inside the packed engine (Â§ 1), so asking for 1920x1080 still gets
1600x1200.

- **`D3D9On12` as `d3d9.dll`** â†’ windowed mode. Microsoft's own engineer states
  the app-local override means "they would likely need to play in windowed mode",
  and notes the open-source build does not support exclusive fullscreen.
- **`dxwrapper`** â†’ windowed mode **and** a resolution override, because it hooks
  `CreateDevice` and can rewrite the backbuffer. GPLv2, shipped as an optional
  external component, never linked into this repository's binaries.

## 4. The startup sequence and why a skip remains unverified

A 2026-10-02 screen-grab on a disposable copy recorded this visible sequence:

| Elapsed | What was on screen |
| --- | --- |
| ~0–8s | Copyright / legal screen, bright and static |
| ~10–90s | Scripted, engine-rendered 3D intro sequence |
| ~90–120s+ | Title screen: “Press [Esc] to Begin” |

The captured 3D sequence is real, but it is not the whole media story. A later cold-launch-to-CREDITS runtime trace (2026-10-13) also records successful Bink opens for loose `.smo` movies. The trace has no timestamps or explicit title/menu markers, so it does not establish how the Bink clips align with the observed 3D segment.

The registry contains no verified intro preference or launch flag. The key `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition` contains the install path, settings, and keyboard/gamepad bindings described above; no intro-skip value has been found.

### Synthetic key injection does not reach the game

The earlier attempts remain a closed result for those injection methods:

- 13 `ESC` presses at the title screen did not advance it.
- `ESC` every two seconds during the opening did not skip the sequence.

The port reads input through DirectInput and its own `Kbhook.dll`; these tests show that the tested message/input injection did not reach the game. They do not establish that the game has no skip action through another route.

## 5. PC Bink movies and the limits of the startup trace

The PC installation contains six `smo/*.smo` Bink 1 movies and 68 `Dee/*.dee` Bink streams. They begin with the `BIKi` signature and are inventoried in [formats/external-media.md](formats/external-media.md). The `.smo` files include 640x480 and 512x448 movies; `.dee` is a separate audio-focused family, but both use the game's Bink library.

The 2026-10-13 disposable cold-launch-to-CREDITS trace records successful opens in this order: `001b.smo` (log line 151), `001.smo` (160), `001c.smo` (161), `002.smo` (162), then `003.smo` and `004.smo` (571–572). The `video_crop` wrapper calls the real BinkOpen first and logs only a non-null handle. For `001b`, the log also records the 640x480 movie reaching the video aspect path. The preserved trace is `artifacts/research/startup-underline/underline-fit-probe/pid7372/gizmo86-d3d9-menu-underline-fit-probe-pid7372.log`.

This supersedes the earlier conclusion that the PC has no video to skip. That conclusion searched conventional extensions and `BIKF`/`BIWF` signatures and overlooked `.smo` files with the `BIKi` signature. The empty `movies.arc` and the absence of four platform cutscene assets from the PC disc remain valid observations about those specific sources; they do not mean the PC install has no loose Bink movies.

The open order alone could not classify each `.smo`; it had to be paired with the user's observed startup sequence and owner/draw trace. That work now maps the first five opens to the four studio logos and Pitfall cinematic, with `004.smo` at the Press ESC/title transition. The filename-to-visible-role mapping is based on the observed order and is detailed in [R09-INTRO-SKIP.md](R09-INTRO-SKIP.md). The name `SKIP_ALL_INTRO_SCREENS` remains an unvalidated string candidate; the historical ordinal/action-ID interpretation was withdrawn in §14.

### What this means for a safe skip

- A global Bink bypass is unsafe because the library also serves `.dee` streams. The disposable `skip_intro=1` prototype instead returns null only for the five observed startup `.smo` names. It leaves `004.smo` active and ends the skip scope on its first open, so later movies and `.dee` audio are outside the bypass.
- `scripts.arc` contains a trigger named `play intro`, but its engine consumer and completion transition have not been identified.
- Runtime acceptance: the disposable run reached the Press ESC page; the user confirmed its instruction text, the Main Menu backdrop after Escape, and the selected-item squiggle are visible. Suppressing the cached Splash.arc still left a black screen for the same hold duration, so the still remains visible in the final behavior.
- The optional setting is wired through Gizmo's Video tab and defaults off. Published-app verification for both checkbox states and visual playback of later story/attract/credits movies remain pending. Detailed evidence is in [R09-INTRO-SKIP.md](R09-INTRO-SKIP.md).

The platform cutscenes `start_screen`, `attract`, `eor_logo`, and `atvi_logo` listed by the cross-platform index remain a separate archive/index discrepancy: PS2/Wii copies exist, while those named assets are absent from PC disc 1. Do not infer that they are the `.smo` files without a verified mapping.

## 6. Building the D3D9 proxy: four traps that each would have shipped a broken DLL

The proxy lives in [`native/d3d9proxy`](../native/d3d9proxy). Everything here was
established by building and testing on 2026-10-02, not taken on trust.

### The vtable order had to be measured

A COM proxy must call the right function for each slot. The method order in
`d3d9.h` was **not** assumed. `native/d3d9proxy/slotscan.c` sweeps slots 3â€“20,
one process per slot (a mismatched stdcall leaves the stack unbalanced, so a
crash must not take the sweep with it), calling each with a valid `CreateDevice`
argument list.

**Result: only slot 16 returned `S_OK` with a non-null device.** `CreateDevice`
is vtable slot 16, and MinGW-w64's declared `IDirect3D9` order matches the real
`d3d9.dll`. An assumption made from memory about "the Windows SDK order" would
have produced a proxy that silently called the wrong functions.

### `D3DPRESENT_PARAMETERS` rules learned from `control.c`

Creating a device in this session works, and the accepted shape is narrow:

| Attempt | Result |
| --- | --- |
| windowed, `A8R8G8B8`, `DISCARD`, **0x0** size | `D3DERR_INVALIDCALL` |
| windowed, **`800x600`**, `A8R8G8B8`, `DISCARD`, count 0 | **`S_OK`** |
| windowed, **`D3DFMT_UNKNOWN`**, `DISCARD`, count 0 | `D3DERR_INVALIDCALL` |
| windowed, `A8R8G8B8`, `DISCARD`, count **1** | `D3DERR_INVALIDCALL` |

So: windowed with an explicit backbuffer format needs **non-zero** width and
height, and `D3DFMT_UNKNOWN` is rejected. The first sweep returned `INVALIDCALL`
from three slots and read that as "wrong slot" when it was really "wrong
arguments".

> **Corrected 2026-10-02 by the real engine.** `D3DSWAPEFFECT_DISCARD` with
> `BackBufferCount != 0` is **not** universally an error: the game's own call
> used `SwapEffect = DISCARD` with `BackBufferCount = 2` and returned **`S_OK`**.
> The `INVALIDCALL` seen in the control test is therefore conditional â€” it
> depends on the other fields, not a standalone rule. Do not encode "DISCARD
> requires 0" into the proxy. The verified facts are the non-zero windowed size
> and the rejection of `D3DFMT_UNKNOWN`.

### Three build flags that are load-bearing

| Flag | Without it |
| --- | --- |
| `-DCINTERFACE` | `IDirect3D9` is not the real COM layout and there is no `lpVtbl` |
| `-Wl,--kill-at` | Exports come out **stdcall-decorated** â€” `Direct3DCreate9@4` â€” so `GetProcAddress(h, "Direct3DCreate9")` returns **NULL**. The DLL loads and then every call fails, which is the worst possible failure. |
| `D3D_DISABLE_9EX` | MinGW declares `Direct3DCreate9Ex(UINT, IDirect3D9Ex**) -> HRESULT`, but the real export is `(UINT) -> IDirect3D9Ex*`. Implementing MinGW's version makes the stdcall stack cleanup disagree with the caller and corrupts the stack. |

`IID_IUnknown` / `IID_IDirect3D9` are **defined locally** in `proxy.c` rather than
linked from `d3d9guid`/`ole32`, because a proxy that deliberately imports nothing
but the kernel should not gain import-table entries to compare two GUIDs.

`build.ps1` asserts the machine type is `0x14C` and that both `Direct3DCreate9`
exports exist undecorated, so a regression here fails the build instead of
reaching a user's game folder.

**Known limitation:** the `api-ms-win-crt-*` imports persist despite `-static`.
They resolve from `System32` on Windows 10/11, so this is cosmetic rather than
broken, but it should be eliminated before shipping.

### Why every vtable slot needs an explicit stub

Copying the real vtable and overwriting only `CreateDevice` is **wrong**: the
engine holds a pointer to *our* wrapper, so every un-overwritten slot would
receive our address as `this` and corrupt the real interface. All 17 slots get a
forwarding stub. `proxy.c` copies the real table first only so a slot nobody
thought of still behaves correctly.

## 7. Pitfall exit can leave the Windows taskbar unresponsive

Observed twice on 2026-10-02, and the user independently identified opening and
closing the game as the trigger. In that run the game switched the display mode
to 1600x1200; killing it mid-change stranded the desktop compositor. A graceful
close worked in that specific test, but this did not prove that every later
launch configuration would restore the taskbar.

The cheap fix does not work here either: killing `ShellExperienceHost` **did not
respawn** (Windows normally restarts it within a second), and nothing was logged
in the Application or System event log. The shell had to be recovered by
restarting `explorer.exe`, which closes every open File Explorer window. The
`Shell_TrayWnd` window itself stays present, visible and correctly sized
throughout (1829x48 across the full 1829-wide screen), so **"the taskbar window
exists" is not evidence the taskbar works.**

`%LOCALAPPDATA%\Temp\opencode\game-common.ps1` holds `Stop-GameGracefully`,
which requests a close, waits, and escalates only on timeout â€” treating the
timeout as a finding to report rather than something to paper over.

### Gizmo desktop recovery follow-up — 2026-10-14

The user later reported that taskbar icons remain visible but clicks stop
responding after both normal and forced exits. The installed helper log confirms
the current Gizmo launch used a windowed D3D device (`Windowed=1`) at 2560x1440,
so the old exclusive-mode explanation alone is insufficient.

Gizmo keeps Force Quit as immediate process termination, asks the game window to
cancel mouse capture, and clears cursor clipping before and after termination.
Normal tracked exits also clear cursor clipping. If the safe helper is missing or
out of date and the user has no pending settings edits, Launch Pitfall prepares
the current settings automatically so the launch button does not require a dummy
change or a separate Apply click. The D3D helper always requests a windowed
device, including when its config cannot be read; if the selected mode is
rejected, it retries at the adapter's current size with multisampling disabled,
and never retries the game's original exclusive parameters. Runtime acceptance
of taskbar clicks after normal and forced exits is still pending.

## 8. Phase A result: what the engine actually asks for

The measurement proxy (`native/d3d9proxy`) was placed beside the executable on
the **disposable copy** and the game was run once. Verbatim log:

```
LoadLibrary("C:\WINDOWS\system32\d3d9.dll") -> 6E170000  (winerr 0)
Direct3DCreate9(sdkVersion=31)
  real IDirect3D9=00BA09A0 adapters=1
  wrapped -> proxy 09F9C5A0 over real 00BA09A0
CreateDevice adapter=0 devType=1 hFocusWindow=0021014E behaviour=0x00000044
   backbuffer 1600 x 1200 fmt=X8R8G8B8(22)
   Windowed=0 SwapEffect=1 BackBufferCount=2 MultiSample=1/0
   hDeviceWindow=0021014E AutoDepthStencil=1 AutoDepthStencilFormat=other
   -> hr=0x00000000 device=0C2C8B40
```

### Three answers, one of them a scope reduction

**1. The engine uses `Direct3DCreate9`, never the `Ex` interface.** No
`QueryInterface` call was logged at all, so the engine never asked for
`IDirect3D9Ex`. Phase A was run specifically to settle whether the ~120-method
`IDirect3D9Ex` would have to be proxied as well; **it does not.** The proxy is 17
methods, and it is a wrapper rather than a fork.

**2. Exactly one `CreateDevice`, and no `Reset`.** The size is therefore decided
once, at creation. There is no need to wrap `IDirect3DDevice9` or to intercept
`Reset`, which is where most of the complexity in a D3D9 wrapper normally lives.

**3. `Windowed = 0` â€” the game requests exclusive fullscreen at 1600x1200.**
This **corrects** an earlier belief recorded in the design spec, that the game
"presents in a 1600x1200 window at (0,0) rather than covering the screen" and
that a wrapper "may only need to resize a window rather than break out of an
exclusive fullscreen mode". It was not a windowed presentation at all â€” it was a
real mode switch to 1600x1200, which is why the window sat at (0,0).

That earlier exclusive-fullscreen finding explains the recorded force-kill case in section 7: the process owned a display-mode change. It does not explain the later taskbar failure during Gizmo's explicitly windowed launch; the separate cause is the game's own Shell_TrayWnd disable call documented in docs/RUNTIME-HUD-TRACE.md.

The rest of the request, for Phase B:

| Field | Value |
| --- | --- |
| Adapter / device type | 0 / `D3DDEVTYPE_HAL` |
| `hFocusWindow` == `hDeviceWindow` | `0x0021014E` |
| `BehaviourFlags` | `0x44` = `SOFTWARE_VERTEXPROCESSING | NOWINDOWCHANGES` |
| Backbuffer | 1600 x 1200, `X8R8G8B8` |
| `SwapEffect` / `BackBufferCount` | `DISCARD` / 2 |
| Multisample | none, quality 0 |
| Auto depth stencil | on |

So Phase B rewrites a **local copy** of `D3DPRESENT_PARAMETERS`: set `Windowed =
TRUE` and substitute the desired backbuffer size, then forward the call
unchanged otherwise. The engine keeps its format, swap effect and depth stencil,
and only the presentation mode and size are ours.

### Safety

Closed with `CloseMainWindow`, not `-Force` â€” the game exited immediately and the
taskbar was unaffected. Afterwards: registry export SHA-256 identical to baseline
(`D04038308AF91052â€¦`), the installed game's 2,164 files unchanged and
byte-identical to the disposable copy, no stray processes. The proxy DLL was
removed from the disposable copy; the only file it left behind is the log, kept
as the evidence for this section.

## 9. A resizable window that re-fills is NOT possible from a `d3d9` proxy

Two things were measured here, one of them the reason a design was abandoned.

### The engine does scale to the backbuffer

Asked whether the engine renders to fill the surface or draws at its own fixed
1600x1200 inside it, a run at **1920x1080** settled it: the content reaches every
edge of the window, with the character and the vine drawn at the new size. No
bars. So changing the backbuffer genuinely changes what is rendered, and the
window size and the backbuffer size are the same thing in practice.

That also explains the UI problem the user raised from memory. The interface
*and its bitmap text scale with the backbuffer*, which is exactly why changing
resolution degrades them. It is a scaling problem, not a layout problem, which
makes it tractable â€” but it is separate work.

### `Reset` from outside the game fails, so dynamic resizing is out

A window the user can drag would need `IDirect3DDevice9::Reset` on every resize.
Reset returns `D3DERR_INVALIDCALL` whenever the application still holds
references to resources in the current swap chain, and the game holds many. A
shim cannot release the game's resources â€” only the game can, from its own reset
path.

Measured, rather than assumed, with a background thread calling Reset with a
different backbuffer eight seconds after device creation:

```
resetprobe: calling Reset(1280x720 windowed) from outside the game...
resetprobe: -> hr=0x8876086c  D3DERR_INVALIDCALL
```

So a proxy-based dynamic window is not available, and the 119-slot
`IDirect3DDevice9` wrapper it would have required was not written. The probe was
removed from `proxy.c` afterwards rather than shipped.

### What remains viable

- **Windowed at a chosen resolution**, decided once in `CreateDevice`. Proven: eight
  modes return `S_OK` and render. Changing the resolution is therefore a
  **launch-time** choice â€” the app writes the config and the next launch uses it.
- **A resizable window with a fixed image inside it**, letterboxed by D3D9, needs
  no Reset. Viable but poor: a bigger window with the same 1600x1200 picture.
- **True dynamic resizing needs the plugin route**, hooking the game's own reset
  handling so the game releases its own resources first. That needs an ASI loader,
  which is still unlocated ([EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md) Â§4).

Custom **fullscreen** is separately out: a fullscreen swapchain must be a real
display mode, needing mode enumeration plus a display change â€” and the one
`DEVMODE` attempt in this repository already produced garbage. Fullscreen stays
the game's own 1600x1200.

## 10. `distance`, and input injection: two things tried and not established

### `distance` has no established meaning

`distance` is one of six values in the `Settings` key and the only one whose name
suggests something the page could offer. It was probed the same way as the options
bits â€” write the value, run the game, restore and hash-verify â€” at `0`, `50`, `100`
and `200`.

**Nothing was established.** The value is writable and the game reads it without
objecting across that whole range; nothing visible changed. A first run at `0` appeared
to kill the game at about 70 seconds, and that looked like a clean finding â€” "0 is
rejected" â€” until it was re-run and **the game survived**. The death was not
reproducible and is not attributable to `distance`. It is recorded here precisely
because it is the kind of thing that gets written down as fact on the first
observation.

So `distance` stays "meaning not established" on the page. The name suggests view
distance and that is a plausible reading of a 2004 engine, but a suggestive name is
not a measurement, and the honest position is that nobody has yet observed anything
it changes.

### Reaching the main menu needs input, and injection has not been shown to work

Both the skip-intro work and the outstanding UI-and-text check are blocked on the same
thing: the game waits at a title screen reading **"Press [Esc] to Begin"**, and
nothing has yet been shown to get past it automatically.

| Method | Result |
| --- | --- |
| `SendKeys` via `SendInput` | 13 presses at the title screen changed nothing. Established as *this method failing*. |
| `PostMessage` `WM_KEYDOWN`/`WM_KEYUP` | **Not established.** The harness's embedded C# failed to compile and `ErrorActionPreference` swallowed the error, so no result was produced. |

That second row is the one to retry, and the retry must fail loudly: a harness that
cannot compile is indistinguishable from one that measured "no effect", which is
exactly how a false negative gets believed.

A synthetic keypress is in any case the wrong shape for skip-intro. The intro is a
scripted engine sequence, and the honest route to a fast boot is the `play intro`
trigger in `scripts.arc` â€” which is the archive-edit path `AGENTS.md` gates behind
archive writing, validation and rollback. The writer and `gizmo86 verify` now exist,
so that gate is closer than it has ever been, but it is real work and it is not
something to rush at the end of a session.

## 11. The engine can be read out of memory â€” and that changes what is possible

**Static analysis of the installed executable is pointless, and the running image is not.**
The two are different objects, and conflating them is what made this look impossible.

| | on disk | in memory |
| --- | --- | --- |
| `.text` `VSize` | 0x55A000 (5.6 MB) | 0x55A000 |
| `.text` `rawSize` | **0x1B6400 (1.8 MB)** | same file, but the region is expanded |
| Readable `PITFALL` strings | **0** | **27** |
| Import table | `kernel32.dll` only | â€” |

The three-fold gap between a 5.6 MB virtual size and a 1.8 MB raw size is the packer's
signature, and the 27 strings are the proof: they exist only once the payload has been
expanded. **An earlier note in this file said the executable "has no readable strings" â€”
that is true of the file and false of the process, and the distinction is the whole finding.**

Dumped with `scripts/research/dump_engine.cs` (`csc`, then run against a live pid):

```
ReadProcessMemory ok, 5,672,960 bytes
non-zero 4,546,892 (80.2%)
image base 0x560000  Machine=0x014C  sections=2
```

The image also has **five executable regions outside it** (`0x570000`, `0x580000`, `0x5E0000`,
`0x75E000`, `0x8F1000`, `0x8F6000`) â€” the engine allocating its own code as it runs.

### What this opens, and what it does not

It opens the engine for analysis: it can be disassembled, and it can be **patched in memory
while the game runs**, which touches no game file at all â€” the change dies with the process.
That is a legitimate route to the skip-intro goal and it avoids both the archive-edit gate
and any modification of the installed game.

It does **not** immediately give a skip. `play intro` has **zero hits in the engine** â€” that
string lives in `scripts.arc`, i.e. it is level data the engine consumes, not a literal in
the code. So the intro has to be skipped either by changing the data that schedules it or by
finding the function that consumes it, and neither has been located yet. This dump is the
tooling that makes looking possible; it is not the answer.

Also still unknown: whether `distance` is the view distance it appears to be. Your point that
it only shows inside the renderer is consistent with everything measured so far â€” nothing
outside the 3D view has ever changed when it moves.

## 12. Withdrawn action-table inference (superseded by §14)

This section is retained as an audit trail of a false first interpretation. The claimed
28-byte records and 76–135 action numbers below are withdrawn; the corrected measured
descriptor sequence is documented in §14.

| Attempt | Result | Why it was wrong |
| --- | --- | --- |
| grep the disassembly for the RVA | 0 hits | code references **absolute** addresses, so the image base has to be added |
| search the module dump for that absolute address | 0 hits | code lives in the **private** regions, not the module image |
| validate on a known-referenced log string | **also 0 hits** | this is what exposed that the search space was wrong rather than the strings being unreferenced |
| dump module + regions from **one** session | **1 pointer each** | correct, and every string then resolved |

The strings live in the module image and the code that uses them lives in six executable
private regions â€” the largest being **11,649,024 bytes** at `0x12EC0000`. Two dumps from the
same process session are required, because every address shifts between runs.

### The withdrawn table claim

Records are 28 bytes; index 0 of each record is a `const char*` name. A clean run of 60
actions sits between two sentinels, `NULL_CMD` and `END_OF_LIST`:

| # | Action | # | Action |
| --- | --- | --- | --- |
| 76 | `NULL_CMD` | 106 | `MONKEY_JUMP` |
| 77 | `END_OF_LIST` | 107 | `DEBUG` |
| 78â€“81 | `NAVIGATE_UP/DOWN/LEFT/RIGHT` | 108â€“109 | `MAP_NAVIGATE_NEXT/PREV` |
| 82 | `SELECT` | 110 | `SKIP_CINEMATIC` |
| 83 | `CANCEL` | 111 | `DISMISS_DIALOG` |
| 84 | `QUIT` | 112â€“115 | `TOGGLE_QUICK_ITEM0-3` |
| 85 | `PAUSE` | 116â€“119 | `DPAD_ONLY_NAVIGATE_UP/DOWN/LEFT/RIGHT` |
| 86 | `START_GAME` | 120 | `ENABLE_CHEAT` |
| 87â€“88 | `SPIN_CAMERA_RIGHT/LEFT` | 121 | `EXIT_EMULATOR` |
| 89 | `CAMERA_SHIFT` | 122â€“128 | `EMULATOR_UP/DOWN/LEFT/RIGHT/FIRE1/FIRE2/RESET` |
| 90 | `STRIKE` | 129 | `NO_CONTROLLER_SELECT` |
| 91 | `JUMP` | 130â€“131 | `SLING_ROLL_LEFT/RIGHT` |
| 92 | `SWIM` | 132 | `DISPLAY_LEGEND` |
| 93 | `CROUCH` | 133 | `SKIP_THIS_INTRO_SCREEN` |
| 94 | `SNEAK` | **134** | **`SKIP_ALL_INTRO_SCREENS`** |
| 95 | `SUBMERGE` | 135 | `NEXT` |
| 96 | `LOOK_AROUND` | | |
| 97 | `HEROIC_SHIFT` | | |
| 98 | `DEBUG_SCREEN_SHOT` | | |
| 99 | `PAUSE_MODE_SHIFT` | | |
| 100 | `DEBUG_MENU` | | |
| 101 | `DEBUG_PHYSICS` | | |
| 102â€“103 | `INVENTORY_PREV/NEXT` | | |
| 104 | `PENGUIN_SLIDE` | | |
| 105 | `SCORPION_ATTACK` | | |

### The withdrawn skip-intro inference

The claimed index 134 for `SKIP_ALL_INTRO_SCREENS` is withdrawn. §14 records the measured
action-code initializer, including the actual code for this name, while the mapping from
`k0_*` configuration values to action codes remains unknown.

**Not yet done, and not claimed:** the physical keyboard/gamepad binding, the connection from
the descriptor sequence to an action consumer, and whether `config.cfg` (also present in the
image, at rva `0x4B0C8C`) can set a binding.

Tooling: `scripts/research/dump_engine.cs` (module image),
`scripts/research/dump-all.cs` (every private region, with an address map),
`scripts/research/fix-pe.cs` (rewrite section headers so a memory image disassembles),
`scripts/research/xref.cs` (find copies of a string, then pointers to each copy).

## 13. The engine's own setting names — and `distance` is `dist`

Strings recovered from the unpacked module image, each with its surrounding context so the
neighbours are not lost. These are the engine's own words for what it stores.

### `config.cfg` and the graphics vocabulary

```
rva 0x04B0C8C:  fog|dist||||||||X||||||||||||||||||| |||||||||||@|||
               res|qualityshadows||fsaa||||config.cfg||rt||
               EStream: Error loading unregistered type - key: 0x%08X
```

`config.cfg` is a **file-based graphics configuration**, and the keys sitting around it are the
engine's setting names:

| Key | Meaning | Maps to |
| --- | --- | --- |
| `res` | resolution | registry `resolution` |
| `quality` | quality level | part of `options` |
| `shadows` | shadows | `options` bit 1 |
| `fsaa` | full-screen anti-aliasing | `options` bit 5 |
| `fog` | fog | — |
| **`dist`** | **distance** | registry `distance` |
| `rt` | render target | — |

**This settles `distance`.** The registry value is the engine's `dist`, and it sits directly
beside `fog` — so it is a distance setting of the same family as fog, which is consistent with
view or draw distance. The user's own guess was right, and it is still not *measured*: nothing
outside the 3D renderer has been observed to change with it (§10).

**No `config.cfg` exists anywhere on this machine**, and the game writes nothing outside
`Game\data`. The PC release keeps its settings in the registry instead, which is what we
measure. `config.cfg` is the engine's vocabulary, not its PC storage.

### `d:\tweak.txt` — a live tweak facility

```
rva 0x047F05B:  ...|%d not equal to [%s]||d:\tweak.txt||_slingCameraPitch|||
               _slingCameraRadius||_slingCameraTilt|||_maxSneakSpeed|||
               _maxGroundSpeed|_maxA...
```

The engine carries a **developer tweak file** naming live variables — `_slingCameraPitch`,
`_slingCameraRadius`, `_slingCameraTilt`, `_maxSneakSpeed`, `_maxGroundSpeed`. An absolute
`d:\` path is a developer's own machine, so this was almost certainly never a supported user
feature on this release. It is worth knowing it exists: it shows the engine's variables are
externally reachable by name, which is the same shape as a settings surface and the reason a
toggle list is a plausible feature rather than a fantasy.

### The settings, window and keyboard-hook strings are one block

```
rva 0x04A4E48:  ...boardProc||SetCurrentHook||PITFALL CLASS|||PITFALL CLASS|||
               Software\Aspyr Media\PITFALL The Lost Expedition\Settings|||
               PitFall - The Lost Expedition|
rva 0x04A4EC4:  ...|A:\|PTLE CD2||||Shell_Traywnd|||
               Software\Aspyr Media\PITFALL The Lost Expedition\Settings|||
               CD #2 not found|PitFall Harry
```

Four things in one place, and all four are things already measured from outside:

- **`KeyboardProc` / `SetCurrentHook`** — the two exports of `Game\Kbhook.dll`, already
  measured, sitting next to the code that uses them.
- **`PITFALL CLASS`** — the window class, and `Shell_Traywnd` beside it.
- **The full registry path** — so the engine reads and writes
  `HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings` itself, which is what the
  registry measurements were observing.
- **`A:\|PTLE CD2` and `CD #2 not found`** — the engine looks for a **second disc**, which is
  exactly the disc that carries the four cutscenes this install is missing (§5). The PC disc-1
  install has no movies because the engine expects them on disc 2.

That last one is the first explanation for the absent cutscenes that does not depend on the
index manifest at all: the engine asks for disc 2 by drive letter and logs `CD #2 not found`
when it is absent.

## 14. Locating the settings write path, and a correction to §12

### The disassembly toolchain

`llvm-objdump` in the MinGW-w64 build has **no `-b binary`** — that is GNU objdump — and it
rejects a bare slice. The working recipe is to wrap raw code in a minimal PE, and the field
that matters is the **optional-header magic `0x10B`**. Omitting it fails with `incorrect PE
magic`, which reads like a bad `MZ`/`PE` signature and is not: the signature was already
correct. Section fields needed: `VirtualAddress`, `VirtualSize`, `PointerToRawData`,
`SizeOfRawData`, and characteristics `0x60000020`.

Result: 798 KB of private-region code disassembles to **244,020 instructions**.

### Where the engine touches its settings key

Searching the private regions for pointers to the two settings-path strings returns exactly
one pointer each:

| String | RVA | Code site | Instruction |
| --- | --- | --- | --- |
| `Settings` (first) | `0x4A4E48` | `0x60D4B4` | `push 0x8a4e48` |
| `Settings` (second) | `0x4A4EC4` | `0x60DFDA` | `push 0x8a4ec4` |

Site 1, abridged:

```
a0d4b4:  push 0x8a4e48
a0d4b9:  call 0xae99e0            ; helper, one argument, caller cleans (add esp,4)
a0d4c1:  call 0xae9280
a0d4c6:  call 0xa65800
a0d4cb:  push 0x0
a0d4cd:  call dword ptr [0x869234]  ; imported function via IAT
a0d4d3:  push 0x66
a0d4d5:  mov  ecx, [ebp+8]
a0d4d9:  push 0x60cf30
...
a0d4ef:  push 0x8a4e84
a0d4f4:  push 0x8a4fe8
a0d4f9:  call 0xae8530
```

Site 2, abridged:

```
a0dfda:  push 0x8a4ec4
a0dfdf:  mov  eax, [0x93ed60]    ; global - plausibly a cached key handle
a0dfe4:  push eax
a0dfe5:  mov  ecx, [ebp+8]
a0dfe8:  push ecx
a0dfe9:  call 0xae9f10            ; helper, three arguments
a0dfee:  add  esp, 0xc
a0dff1:  call 0xa0d290
```

Both sites hand the settings path to a **distinct helper** (`0xae99e0` and `0xae9f10`), each
cdecl. So the path is opened through a wrapper rather than passed straight to
`RegOpenKeyEx`. Site 2 reads a global at `0x93ed60` first, which is consistent with a cached
handle reused on the second call. **Which of the two is the write path is not yet established** —
that needs the helpers themselves traced, and the `RegSetValue` import xrefed.

### Correction: the original action-record inference was false; a different table is verified

§12 stated that action records run 76–135 between the sentinels `NULL_CMD` and `END_OF_LIST`.
**That was an over-claim and is withdrawn.**

The first pass found `NULL_CMD` and `END_OF_LIST` as adjacent strings and mistook their nearby
references for evidence of an array. That correction remains valid: string-pool proximity does
not establish record layout, and the old 28-byte record / 76–135 numbering is false.

A later instruction-level pass found a separate and genuine descriptor initializer at
`0x8489D0`: it calculates CRC32 hashes for 60 action names and writes each hash/code pair into
8-byte slots beginning at `0x90E1B8`. Those explicit codes, including `DEBUG_MENU` `0x17` and
`SKIP_ALL_INTRO_SCREENS` `0x37`, are now recorded in §12. A direct reader, physical-key mapping,
and the relation to `k0_0..k0_19` remain open; see the new limits in §12.

### 2026-11-20 addendum: debug actions within the descriptor initializer

The old ordinal range **76–135** remains withdrawn. The corrected 60-entry descriptor sequence
is listed below. A static trace at VA `0x5DEB34` walks the descriptors and inserts each hash/code
pair into a registry through helper `0x6F3C00`; the later input-query route and physical
key/gamepad bindings are still unresolved.

Image examined: `artifacts/research/runtime-r00b-20261005/module.bin`, 5,672,960 bytes,
SHA-256 `5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909`.
The constructor `FUN_008489D0` begins at VA `0x8489D0`; the debug descriptors are written from
`0x848C3B` onward. Each string is hashed by `HashStr_CRC32` at `0x6F8E00`, and the hash/code
pair is stored in the following slots:

| Name | Action code | Hash stored at | Code stored at |
| --- | ---: | ---: | ---: |
| `DEBUG_SCREEN_SHOT` | `0x15` | `0x90E268` | `0x90E26C` |
| `PAUSE_MODE_SHIFT` | `0x16` | `0x90E270` | `0x90E274` |
| `DEBUG_MENU` | `0x17` | `0x90E278` | `0x90E27C` |
| `DEBUG_PHYSICS` | `0x18` | `0x90E280` | `0x90E284` |
| `INVENTORY_PREV` / `INVENTORY_NEXT` | `0x19` / `0x1A` | `0x90E288` / `0x90E290` | `0x90E28C` / `0x90E294` |
| `PENGUIN_SLIDE` | `0x1B` | `0x90E298` | `0x90E29C` |
| `SCORPION_ATTACK` / `MONKEY_JUMP` | `0x1D` / `0x1E` | `0x90E2A0` / `0x90E2A8` | `0x90E2A4` / `0x90E2AC` |
| `DEBUG` | `0x1F` | `0x90E2B0` | `0x90E2B4` |
| `MAP_NAVIGATE_NEXT` / `MAP_NAVIGATE_PREV` | `0x20` / `0x21` | `0x90E2B8` / `0x90E2C0` | `0x90E2BC` / `0x90E2C4` |
| `SKIP_CINEMATIC` / `DISMISS_DIALOG` | `0x22` / `0x23` | `0x90E2C8` / `0x90E2D0` | `0x90E2CC` / `0x90E2D4` |
| `TOGGLE_QUICK_ITEM0–3` | `0x24–0x27` | `0x90E2D8–0x90E2F0` | `0x90E2DC–0x90E2F4` |
| `DPAD_ONLY_NAVIGATE_UP/DOWN/LEFT/RIGHT` | `0x28–0x2B` | `0x90E2F8–0x90E310` | `0x90E2FC–0x90E314` |
| `ENABLE_CHEAT` | `0x2C` | `0x90E318` | `0x90E31C` |
| `EXIT_EMULATOR` | `0x2D` | `0x90E320` | `0x90E324` |
| `EMULATOR_UP/DOWN/LEFT/RIGHT/FIRE1/FIRE2/RESET` | `0x2E–0x34` | `0x90E328–0x90E358` | `0x90E32C–0x90E35C` |
| `NO_CONTROLLER_SELECT` | `0x35` | `0x90E360` | `0x90E364` |
| `SKIP_THIS_INTRO_SCREEN` / `SKIP_ALL_INTRO_SCREENS` | `0x36` / `0x37` | `0x90E380` / `0x90E388` | `0x90E384` / `0x90E38C` |
| `SLING_ROLL_LEFT` / `SLING_ROLL_RIGHT` | `0x38` / `0x39` | `0x90E368` / `0x90E370` | `0x90E36C` / `0x90E374` |
| `DISPLAY_LEGEND` / `NEXT` | `0x3A` / `0x3B` | `0x90E378` / `0x90E390` | `0x90E37C` / `0x90E394` |

Complete action-code list, in numerical order (the two sentinel names share code `0x00`):

| Code | Action | Code | Action | Code | Action |
| ---: | --- | ---: | --- | ---: | --- |
| `00` | `NULL_CMD` / `END_OF_LIST` | `01` | `NAVIGATE_UP` | `02` | `NAVIGATE_DOWN` |
| `03` | `NAVIGATE_LEFT` | `04` | `NAVIGATE_RIGHT` | `05` | `SELECT` |
| `06` | `CANCEL` | `07` | `QUIT` | `08` | `PAUSE` |
| `09` | `START_GAME` | `0A` | `SPIN_CAMERA_RIGHT` | `0B` | `SPIN_CAMERA_LEFT` |
| `0C` | `CAMERA_SHIFT` | `0D` | `STRIKE` | `0E` | `JUMP` |
| `0F` | `SWIM` | `10` | `CROUCH` | `11` | `SNEAK` |
| `12` | `SUBMERGE` | `13` | `LOOK_AROUND` | `14` | `HEROIC_SHIFT` |
| `15` | `DEBUG_SCREEN_SHOT` | `16` | `PAUSE_MODE_SHIFT` | `17` | `DEBUG_MENU` |
| `18` | `DEBUG_PHYSICS` | `19` | `INVENTORY_PREV` | `1A` | `INVENTORY_NEXT` |
| `1B` | `PENGUIN_SLIDE` | `1D` | `SCORPION_ATTACK` | `1E` | `MONKEY_JUMP` |
| `1F` | `DEBUG` | `20` | `MAP_NAVIGATE_NEXT` | `21` | `MAP_NAVIGATE_PREV` |
| `22` | `SKIP_CINEMATIC` | `23` | `DISMISS_DIALOG` | `24` | `TOGGLE_QUICK_ITEM0` |
| `25` | `TOGGLE_QUICK_ITEM1` | `26` | `TOGGLE_QUICK_ITEM2` | `27` | `TOGGLE_QUICK_ITEM3` |
| `28` | `DPAD_ONLY_NAVIGATE_UP` | `29` | `DPAD_ONLY_NAVIGATE_DOWN` | `2A` | `DPAD_ONLY_NAVIGATE_LEFT` |
| `2B` | `DPAD_ONLY_NAVIGATE_RIGHT` | `2C` | `ENABLE_CHEAT` | `2D` | `EXIT_EMULATOR` |
| `2E` | `EMULATOR_UP` | `2F` | `EMULATOR_DOWN` | `30` | `EMULATOR_LEFT` |
| `31` | `EMULATOR_RIGHT` | `32` | `EMULATOR_FIRE1` | `33` | `EMULATOR_FIRE2` |
| `34` | `EMULATOR_RESET` | `35` | `NO_CONTROLLER_SELECT` | `36` | `SKIP_THIS_INTRO_SCREEN` |
| `37` | `SKIP_ALL_INTRO_SCREENS` | `38` | `SLING_ROLL_LEFT` | `39` | `SLING_ROLL_RIGHT` |
| `3A` | `DISPLAY_LEGEND` | `3B` | `NEXT` | | |

The numeric codes are semantic input-action codes, not keyboard/gamepad buttons. A literal
address scan found only this initializer writing the descriptor cells. A separate static trace
found the registration loop described above, but no later consumer or binding table. `DEBUG_MENU`
is therefore a confirmed initialized and registered action descriptor, but a handler and
user-triggerable path remain unproven.

The DaveUltra Ghidra database separately identifies an `EUIDDMenu` family (constructor at
`0x5A65A0`, `Tick` at `0x5A6800`, `Render` at `0x5A69F0`, and `Build` at `0x5A6FA0`, plus
`FindDef`, `CreateNodes`, and text-blurb helpers). Its embedded executable SHA-256 is
`9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbea`, which differs from
the installed European executable above. These symbols are a separate cross-build lead, not
proof that the same class or addresses exist in the captured/installed build. The inspected
`quickdat/ui` QDP contains no `DEBUG_MENU`, `DEBUG_PHYSICS`, or `DebugMenu` literal; hashed or
generated definitions are not ruled out. Runtime access remains unverified.

## 15. The write path is `Start.exe`, and the game ships its own settings vocabulary

### The engine cannot write settings

The unpacked module image imports exactly four registry functions, and their
import-by-name entries are unambiguous (each preceded by its ordinal hint):

| RVA | Hint | Function |
| --- | --- | --- |
| `0x4E33AC` | 457 | `RegCloseKey` |
| `0x4E33BA` | 492 | `RegQueryValueExA` |
| `0x4E33CE` | 482 | `RegOpenKeyExA` |
| `0x4E33DE` | 481 | `RegOpenKeyA` |

There is **no `RegSetValueExA`, no `RegSetValueA`, no `RegCreateKeyExA`, no
`RegDeleteValueA`** anywhere in the module or in the six private regions.

**So the engine only ever reads its settings.** That is why the two code sites found in §14
both funnel the settings path through a *read* helper. There is no write path in the engine to
find, and looking for one was the wrong question.

### `Start.exe` is the writer — and it is completely readable

`Game\Start.exe`, 487,424 bytes, 32-bit GUI, subsystem 2, four sections, **81.7% non-zero and
no packer signature**. It imports the full write set — `RegSetValueExA`, `RegCreateKeyExA`,
`RegDeleteValueA`, `RegQueryValueExA`, `RegOpenKeyExA`, `RegCloseKey` — and it references
`Software\Aspyr Media\PITFALL The Lost Expedition\Install`.

This is the game's own **Configuration Utility**, and it holds the authoritative vocabulary
for every setting, as UTF-16 dialog strings:

```
PITFALL: The Lost Expedition - Configuration      Configuration Utility
Copyright (C) 2003                              Launcher.EXE
Save Settings and Quit          Revert to Defaults          Play!
```

### The complete graphics vocabulary

`Screen resolution` offers exactly five, and they are the five already in
`AspyrGraphicsSettings` — independently confirmed by the game's own UI:

| Label | Registry |
| --- | --- |
| `Low (640 x 480)` | `resolution=0` |
| `Medium (800 x 600)` | `resolution=1` |
| `High (1024 x 768)` | `resolution=2` |
| `Very High (1280 x 1024)` | `resolution=3` |
| `Extreme (1600 x 1200)` | `resolution=4` |

Under `Miscellaneous options` are the checkboxes. Two of them were never identified from the
outside, and now have names:

| Checkbox | Status |
| --- | --- |
| `Detailed Shadows` | `options` bit 1 — already implemented |
| `Enable hi-res water` | `options` bit 4 — already implemented |
| `full screen anti-aliasing` | `options` bit 5 — already implemented |
| `High quality models` | **bit unidentified** |
| `Enable distance clipping` | **bit unidentified** |
| `Enable fog` | **bit unidentified** |

So there are **six** graphics checkboxes, not the three we exposed. Three are still unnamed
bits — and `options=50` is `0b110010`, bits 1, 4 and 5 only, so the live install has all three
unknown options **off**. Which bit is which remains unproven; the names are now known, so the
bits can be found by toggling one checkbox at a time in the launcher's own UI.

**`distance` is a separate registry value, not one of these bits**, and the launcher calls the
related setting `Enable distance clipping`. `distance=50` is therefore not a checkbox but
something in the 0–100 range, and its exact meaning stays open — the label is the clue, not
the answer.

### The control bindings are `k0_*` and `gp0_*`

`Player Controls` holds `Select player to customize:`, `Select a gamepad device:`,
`Gamepad Axis`, and these binding labels:

```
KB10:    KB12:    GP12:
Run:   Jump:   Strike:   Crouch:   Sneak:   Look:
Look Left:   Look Right:   Turn Left:   Turn Right:   Pause:
Down:   Item Up:   Item Down:   Item Left:   Item Right:   Toggle Item:
```

with the instruction *"Click one of the edit fields and press any key on your keyboard to
assign it to this action."*

This confirms what the registry names only suggested: **`k0_0..k0_19` and `gp0_0..gp0_19` are
the twenty control-binding slots**, keyboard and gamepad respectively, and `pad%i` is the
gamepad label format string. The action labels line up with the engine's own action names —
`Strike`, `Crouch`, `Sneak`, `Look` against `STRIKE`, `CROUCH`, `SNEAK`, `LOOK_AROUND`; `Item
Up`/`Down`/`Left`/`Right` against the navigation and `TOGGLE_QUICK_ITEM` actions.

**This is the mechanism the roadmap needs.** The bindings are not an opaque number per slot: the
launcher owns the label-to-slot mapping, and it is the only writer. Reading those twenty values
"as the launcher has them" is therefore well defined — and so is writing them.

The action-to-slot numbering has since been cross-checked against the user's Configuration
Utility screenshot and saved `gp0_*` values. Gamepad codes `1–10` are `LX`, `LY`, `LZ`, `PVX`,
`PVY`, `RX`, `RY`, `RZ`, `S1`, `S2`; `11–30` are buttons 1–20; `0` means none; `-1` means
unbound. In the screenshot, the Gamepad Axis box is a live-value panel. The user's confirmed
direction convention is −LX=left and −LY=up; action rows choose which sign performs the action.

### What this changes

- The write path is **known and already implemented in `Gizmo86.Core`** — `AspyrGameSettingsWriter`
  writes the same key the launcher writes. The engine only reads.
- The settings vocabulary is **authoritative and complete**, from the game's own UI, so the
  settings page can be built to match it rather than guessed at.
- `Start.exe` is unpacked and fully readable, which makes it the right place to resolve the
  three unnamed option bits and the label-to-slot control mapping.

## 16. Every graphics option, measured through the launcher's own dialog

The three bits identified in September were read out of `Start.exe`'s resource strings. Driving the
real dialog on 2026-10-02 found **seven** checkboxes, not six, and gave every one a bit.

### There were seven, not six

UIAutomation reports the dialog's controls as `Pane`s with no toggle pattern, so state had to be
read with `BM_GETCHECK` and set with `BM_SETCHECK` sent to the child window handles.
`EnumChildWindows` on the live dialog gives 120 controls, of which seven are the graphics
checkboxes:

| Control id | Label | Visible |
| --- | --- | --- |
| 1140 | `Detailed Shadows` | yes |
| 1012 | `Enable hi-res water` | yes |
| 1006 | `full screen anti-aliasing` | yes |
| 1142 | `Enable distance clipping` | yes |
| 1013 | `Enable fog` | yes |
| 1008 | `High quality models` | yes |
| 1007 | **`Particles`** | **no** |

`Particles` sits at x=578 in a 561-wide dialog, on a second tab of the same window. A resource-only
scan cannot see that distinction, which is why the September reading found six and this one found
seven. `Enable distance clipping` is the only other new name, and its own dialog neighbours — a
`msctls_trackbar32` labelled `Near` and `Far` — are what make bit 8 that option rather than a fog
flag.

### The bits, each toggled and diffed

Method, unchanged from September: set one checkbox, click `Save Settings and Quit`, read the
registry, restore the key, and hash-verify the whole `Aspyr Media` branch against the session
baseline `D0403830…94370` before touching the next one.

| Option | Bit | options 50 → |
| --- | --- | --- |
| `Enable fog` | 0 | 51 |
| `Detailed Shadows` | 1 | (already on) |
| `Particles` | 2 | 54 |
| `High quality models` | 3 | 58 |
| `Enable hi-res water` | 4 | (already on) |
| `full screen anti-aliasing` | 5 | (already on) |
| `Enable distance clipping` | 8 | 306 |

`50 → 306` is `+256`, one bit, and it is the only one of the four new bits that took a second
attempt. The first attempt toggled `1142` while the three September bits were still on, so the diff
carried more than one change; that measurement was discarded rather than read, and the four cases
were then re-run with a fresh launcher each — which is required regardless, because
`Save Settings and Quit` closes the process.

**Every one of the seven bits is now identified**, so `UndecodedBits(50)` is 0 and the settings
page offers all seven as real toggles. The writer builds its mask from
`GameSettingsVocabulary.GraphicsOptions` rather than from seven hand-written ORs, so an eighth
measurement is a vocabulary entry and nothing else — and a bit cannot be listed in the table and
forgotten in the writer.

The `NamedOnly` support level still exists and still has no members. It is kept because the page's
rule is "a toggle appears only when the bit is known and the write is proven", and that rule should
not be re-invented if a future game version ships a checkbox this build cannot identify.

## 17. The launcher's control ids, measured

The same `EnumChildWindows` walk settles the label-to-control mapping that §15 said was reachable
but unparsed, and it settles it against the running dialog rather than against a dialog template.

`Player Controls` (ids 1023 and 1060, one per player) pairs each label with an edit control:

```
Up: 1019 → 1015        Down: 1020 → 1016        Turn Left: 1021 → 1017
Turn Right: 1022 → 1018                       Item Up: 1026 → 1025
Item Down: 1028 → 1027   Item Left: 1032 → 1031  Item Right: 1036 → 1035
Toggle Item: 1117 → 1109    Jump: 1094 → 1110     Crouch: 1113 → 1121
Strike: 1115 → 1112        Run: 1126 → 1114       Look: 1127 → 1116
Sneak: 1128 → 1120         Look Left: 1129 → 1123
Look Right: 1130 → 1124    Pause: 1132 → 1131
KB10: 1098 → 1099          KB12: 1118 → 1119      GP12: 1138 → 1137
```

plus `Select a gamepad device:` (1030) with a combo (1033), `Select player to customize:` (1054)
with a combo (1053), and `Assign` (1047).

**The binding-slot mapping is still not in this.** These are control ids, and what is missing is
which registry name each id writes. Reading the launcher's `WM_COMMAND` handler is what would close
that gap; the ids are the map's key half, and having them recorded means the handler trace starts
from a known set of ids rather than a hunt.

## 18. Bits 6 and 7: nothing in the launcher writes them, and `distance` is the Near/Far slider

### All seven checkboxes on, and the answer to the gap

Setting all seven at once and saving gives `options = 319`, which is exactly `0b1001111111` -
bits 0, 1, 2, 3, 4, 5 and 8 and **nothing else**. Bits 6 and 7 do not appear.

`Revert to Defaults` returns `options = 50`, the same value the shipped install holds, so the
launcher's own defaults are bits 1, 4 and 5 and do not include 6 or 7 either.

Together with the §16 enumeration - the dialog has exactly seven checkboxes, and every one of them
maps to a bit outside 6 and 7 - the conclusion is narrow and worth stating plainly:

> **No control in the game's own Configuration Utility reads or writes bits 6 or 7.**

That is not the same as "bits 6 and 7 mean nothing". It says the only writer of this value on this
install never sets them, so their state is whatever the registry already held - here, off, since
`50 = 0b110010` leaves both clear. A value that arrives with bits 6 or 7 set from some other tool
would be preserved untouched by `AspyrGameSettingsWriter`, which masks only the seven identified
bits.

The engine is the obvious next place to look, and §14 already forecloses the cheap version of that:
the unpacked module imports `RegOpenKeyExA`, `RegQueryValueExA` and `RegCloseKey` and **no write
API at all**, so the engine cannot set them either. What the engine *reads* is unproven, and
`config.cfg`'s key list from §13 (`res`, `quality`, `shadows`, `fsaa`, `fog`, `dist`, `rt`) is the
better lead: `fog` is bit 0 and `dist` is the `distance` value, so the seven bits may well not
correspond one-to-one with that vocabulary at all.

### `distance` is the Near/Far slider - decoded

The slider the launcher calls `Slider1` (id 1086), flanked by the statics `Near` (1087) and `Far`
(1088), has range **1..100** and reads **50** in the shipped install. `distance` is **50**. It is
the same control, and the mapping is one to one:

| Slider | `distance` |
| --- | --- |
| 1 | 1 |
| 25 | 25 |
| 75 | 75 |
| 100 | 100 |

So the long-standing open question from §10 is closed: **`distance` is the far clip distance, on a
1-100 scale**, and it is not a graphics option at all - it is a renderer setting with its own
slider, gated behind bit 8 `Enable distance clipping`. Nothing outside the 3D scene changing with
it (§10) is consistent with that, and it explains the launcher's `Near`/`Far` labels.

`TBM_SETPOS` wants the position in `lParam` and a redraw flag in `wParam`. Passing them the other
way round writes the flag as a position and pins the control to the minimum - which is what the
first attempt did, producing `distance = 1` for every requested position. The symptom looked like
"the slider does nothing"; it was the call being wrong.

### One thing that did not work, recorded so it is not retried

Toggling bit 8 does **not** make the slider visible: `IsWindowVisible` reports false with the
checkbox on and off. The checkbox still gates the *setting* - `distance` is written regardless -
but the visibility is not driven by that handler, and the control lives on the same hidden second
tab as `Particles`. So "show the slider when the option is on" is not available from this dialog's
behaviour alone, and a settings page should not offer it.

## 19. The models.arc format, from an external Blender importer

`C:\Users\Nick\Downloads\Sort\PITFALL\q` holds a set of Blender importers for this game's models -
`working_v1.py` through `working_v6.py`, plus `ObjectScriptV1.3.1.txt` and
`ObjectScriptV2_UV.py`. They are someone else's reverse-engineering of the same formats, and they
answer questions that cost this project a lot of time to reach badly.

**These are external research, not a source of truth.** Every structural claim below was
re-measured against the installed game before being recorded, and two of them contradicted the
importer. See EXTERNAL-REFERENCES.md for how this source is treated.

### The format, as measured

```
offset 0   six zero bytes
offset 6   ASCII name, NUL-terminated
           ... bone-matrix run, flags, counts ...
           01 00 00 00        x N, the bone matrices
           00                 terminator
           <u32 vertex_count>
           vertex_count x 16 bytes:  x,y,z float32 + 4 bytes padding
           vertex_count x  8 bytes:  u,v   float32
```

The decisive measurement is the **UV block**. If the 16-byte stride is a vertex record, then the
eight bytes per vertex that follow the positions must be texture coordinates, and every one must
lie in 0..1. Scanning `models.arc`'s `a50` for the above pattern finds **2,132 chunks**, of which
**690 have every UV in 0..1** - and one chunk is unambiguous:

| | |
|---|---|
| Chunk at | 6153 |
| Vertex count | 119 |
| First vertex | `(17.547, 279.999, 23.161)` |
| First UV | `(0.9995, 0.5000)` |
| UVs in range | **110 of 119** (92%) |

That is not a coincidence of floats: a wrong stride cannot produce 92% of its values inside the
unit square. The other 1,442 chunks have UVs out of range, which is the expected result for a
table with several vertex layouts and for the untextured geometry in a level file.

### A correction this forced on the previous section

§18 reported a "table of 16-byte records whose first dword is exactly zero" and called the
fourth float an angle. **Both were wrong.** The zero dword is *padding at the end* of each
vertex, not a marker at the front, so the fields shift: what §18 called `Second`/`Third`/`Angle`
were `y`, `z` and `pad+1`. And the "outlier" record 17 of `a50` - `(-1.7661, 0.5062, -3.5196)` -
is not an outlier at all: those two values are a **UV pair**, which is what sits immediately after
the positions.

The 16-byte stride was right. Everything built on top of it was not, and only the external
importer plus the UV range test exposed that. Three findings in §18 that read as careful
measurement - the zero dword, the narrow band, the terminator - were all artefacts of reading a
vertex stride as a struct.

### What is still open

`INDEX_MAGIC` is the four bytes `8F 62 6B F7`, and the importer treats it as the start of a face
block: a size at `+20`, commands from `size + 6`, `0x18` for a triangle and `0x20` for a quad.
Commands were found and parsed - 231 triangles and 92 quads after `a50`'s one `INDEX_MAGIC` - **but
the indices they carry range 0..255 while the nearest chunk declares 119 vertices.** So that magic
is not per-chunk; it is one block covering the file, or a block whose chunk it belongs to has not
been located. The topology is therefore **not** established, and no export or preview may use it
yet.

The importer also contains a heuristic fallback that builds faces from consecutive vertices when
no index block is found. That is precisely the "invent fallback faces" failure ROADMAP Stage 4
names, and it is not to be copied.

### What this changes

`ModelChunkReader` is replaced rather than extended. It reported a 16-byte table of transforms
that was a vertex list misread, and a reader that publishes `Angle` where the bytes are `pad` is
worse than no reader. The corrected reader extracts vertices and UVs per chunk and says plainly
that topology is unresolved.

## 20. How a model finds its texture: it does not, by name

The question ROADMAP Stage 4 needs answered before a preview can be textured: do the models say
which texture they use?

**No. Measured, not inferred.**

- `models.arc`'s `a50` is 5,308,102 bytes and contains **zero** texture-name strings. Its 5,181
  distinct runs of five or more printable ASCII characters are all geometry noise; a search for
  anything matching `body`, `head`, `skin`, `_tex` or `.png` returns **nothing**. The same holds
  across the first 40 entries sampled.
- The Blender importers in `q/` do not resolve textures either. All of `working_v6.py` and
  `Pitfall Import Model.py` do is `bpy.data.materials.new(f"{name}_Material")` and wire up a
  default shader node tree. The author textured the result by hand, which is why
  `quickclaw_body.png` and `quickclaw_head.png` sit beside the scripts - those are the author's
  exported files, renamed to whatever Blender called them.

**The link exists, but by a convention rather than a reference inside the model.**

- `textures.arc` holds real entries called `quickclaw_body` and `quickclaw_head`, both 32,807
  bytes. The names match the model `quickclaw`, with `_body` and `_head` suffixes. The same
  convention runs through the archive: `themole_body`, `pierre_head`, `leech_head`,
  `harryhead`, `nicholebody`, `mccallister_deadbody`, `stclaire_deadhead`.
- The place the game actually stores that pairing is **`datasets.arc`**, which holds 20
  occurrences of the string `quickclaw_body` where every other archive holds zero. Its entries
  are bundles, which is what `AssetFormatDetector` already reports as `Asset bundle`.
- The bundle layout around a reference is legible: a dword holding the sub-asset's size -
  **32,807, matching `quickclaw_body`'s exact size in `textures.arc`** - then the four bytes
  `TXFL`, then `quickclaw_body\0`, then the texture's own header. So a `datasets.arc` entry
  carries named, sized sub-assets, and a texture reference is a `TXFL` header preceded by its
  length.

### What that means for preview

Texturing a model preview is **possible but not yet established**, and the distinction matters:

1. A bundle in `datasets.arc` pairs a model with its textures by name. If the name inside the
   bundle is the texture's own `textures.arc` entry name, then a preview can resolve a texture by
   that name rather than by inventing a `<model>_<part>` convention.
2. That has not been shown to hold for models in general. It is one bundle, and the `frontend`
   entry's section table has not been parsed - its header is eight zero bytes then a byte `0x04`,
   and the following name/size pairs do not align to four bytes cleanly, so the section record
   format is still open.

So the rule for the preview pane is: **resolve a texture only through a name a `datasets.arc`
bundle actually declares.** Matching on `<model>_<part>` is exactly the "resolve
material/texture identities through parsed archive tables" that ROADMAP Stage 4 asks for, and
exactly what must not be replaced by a naming convention.

### A second discovery: characte.arc holds 3ds Max skeletons

`characte.arc`'s `quickclaw` entry is 9,888 bytes and is almost entirely ASCII bone names:
`?Bip01 Pelvis`, `?Bip01 Spine` through `Spine4`, `?Bip01 L Thigh`, `?Bip01 R Foot`, `?Bip01
Tail_01` through `Tail_07`, plus facial bones `?BONE_Lip_Center`, `?BONE_Mouth_Corner_L`,
`?BONE_Claws_R`.

`?Bip01` is 3ds Max's **Biped** skeleton prefix, so these are bind poses authored in 3ds Max. This
is the `pos[3], rot[4]` then two 4x4 matrices then `boneCount` layout EXTERNAL-REFERENCES.md
already flagged as a hypothesis - and here it is with real bone names to check it against, which
is the first material for Stage 5's skeleton work. No texture names appear in it either.

## 21. The datasets.arc bundle header, as far as it is pinned

Two bounds fix the layout. The smallest entry in the archive, `ui_page_journal_17`, is **32
bytes** and is exactly:

```
00 00 00 00 00 00 00 00  00 00 00 00  00 "ui_page_journal_17" 00
```

Twelve zero bytes, then a NUL-terminated name. No section table, because there are no sections.
That is the floor the format has to satisfy.

`datasets.arc`'s `frontend` entry (138,355 bytes) opens:

```
00 00 00 00 00 00 00 00 00 04 00 00 00  "frontend" 00  "Samples" 00
08 00 00 00   C7 9C 80 02   FD 22 00 00   12 00 00 00 ...
```

Thirteen zero bytes, then the entry name. That is the same floor `ui_page_journal_17` shows,
with its name starting at 13 because nothing follows it. `frontend`'s only non-zero header byte is
**byte 9**, which is `0x04`.

> Correction: an earlier draft of this section recorded the header as `04 00 00 00` at offset 8
> and read a "four sections" table out of it. The `0x04` is at offset **9**, and `frontend`
> contains two printable names, not four sections. Both claims are withdrawn.

After the entry name comes a sub-record: a NUL-terminated name followed by u32 fields. Across all
266 bundles the first of those fields is a **small count, 0 to 11**, and the sub-names are:

| Sub-record | Bundles |
| --- | --- |
| `Textures` | 125 |
| `Scripts` | 72 |
| `Samples` | 62 |
| `QuickDatas` | 1 |
| unparsed | 6 |

So bundles are named containers of `Textures` / `Scripts` / `Samples` sections. The remaining
u32 fields after the count are **not** identified. One of them looked like a checksum because for
`a01` it equals that entry's arc-table CRC exactly (8,456,236), but the same offset matches the
stored CRC in only **2 of 266** entries and two unrelated bundles (`b05`, `c01`) hold the
identical value there, which a per-entry checksum cannot do. **The checksum reading is withdrawn.**

Byte 9 is the only header byte that varies across the samples taken - `0x00` for
`ui_page_journal_17`, `0x02` for `ui_page_bomberman`, `0x04` for both `frontend` and
`HarryPlayer`, `0x0B` for the level bundles - and it is **unidentified**. It is not a section
count, since `frontend` and `HarryPlayer` share `0x04` while holding `Samples` and `Textures`
respectively.

### The item walk inside a section

Once a section header is passed, texture items are walkable, and the rule was confirmed by
prediction rather than fitted afterwards. In `HarryPlayer` (count 3 at offset 34) the first item's
size field sits at offset 42 with value **65,577**, and the next item's size field is at 65,631.

```
offset 42       size = 65,577
offset 46       0
offset 50       "TXFL"  "harry_boots&pack" 0   <-- payload follows
offset 65,631   size = 32,807
offset 65,639   "TXFL"  "harrybodyparts" 0
```

So an item is `u32 size`, `u32 zero`, `TXFL`, a NUL-terminated name, then the payload - and the
**next** item's size field is `12 + size` bytes further on. Applying that to the second item gives
`65,631 + 32,807 + 12 = 98,450`, and the third size field is at exactly **98,450**. A rule that
predicts the next offset is worth having; a rule fitted to the offsets already known is not.

This is the same `size, "TXFL", name` shape recorded in §20, now with the stride that links one
item to the next.

### The field after the count is not a checksum, and one match was coincidence

For `a01` the u32 after the count is `0x0081082C`, and `a01`'s arc-table CRC is 8,456,236 - which
is `0x0081082C`. That is too exact to be luck, and it is what this section previously called a
confirmed identification.

It is not. Sweeping all 260 parseable bundles, the field equals the entry's stored CRC in **2**
cases, not 260. Worse for the checksum reading, the field is **not unique per entry**: `b01` and
`0beasties` both hold `0x0189BF44`, and `c01` and `b05` both hold `0x0215E901`. A per-entry checksum
cannot repeat across unrelated bundles. The `a01` match was coincidence after all.

Also ruled out by measurement: standard CRC-32 of the section name, of the entry name, of
`entryName + sectionName`, of the item span, and of the whole entry. None produce it.

So the field remains **unidentified**. What can be said is that it is stable per bundle, repeats
across some unrelated pairs, and is not a checksum of anything measured so far. It stays out of
the reader, and the model-to-texture association stays unresolved.

### Samples sections have a different header, and are not solved yet

`Textures` is understood. `Samples` is not, and the reason is visible in the first four u32s after
the section name:

| Bundle | field 1 | field 2 | field 3 | field 4 | field 5 |
| --- | --- | --- | --- | --- | --- |
| `frontend` / `Samples` | 8 | `0x02809CC7` | 8,957 | 18 | 0 |
| `b05_scene_42` / `Samples` | 14 | `0x1FDE2E73` | 6,041 | 14 | 0 |
| `HarryPlayer` / `Textures` | 3 | `0x2BE40E66` | *item size* 65,577 | - | - |

`HarryPlayer` goes straight from field 2 into item records. The two `Samples` bundles instead carry
two more numbers before any item data, so `Samples` has a longer header than `Textures` and its
items have not been located yet.

Field 1 is also not consistently an item count: `b05_scene_42` reports 14 in both field 1 and
field 4, while `frontend` reports 8 in field 1 and 18 in field 4. **Unresolved.**

Neither is the mysterious field 2 from the section above - `0x02809CC7` here is that same
unidentified value, not a size or checksum.

### Trimming was measured, and is not worth it

`PublishTrimmed=true` with `TrimMode=partial` builds, launches a working window and closes
cleanly, and it clears the reflection-based JSON warnings only after all five call sites gain
source-generated contexts (`ExportManifestJson`, `InstallRawExporter`, `ModManifestJson`,
`ModBuildRecipe`, and the exporter path in `InstallInventory`).

The payoff does not justify it:

| | files | size |
| --- | --- | --- |
| Untrimmed | 222 | **104 MB** |
| Trimmed, partial | 81 | **145 MB** |

Trimming cuts the file count by nearly two thirds and makes the payload about 40% **larger**. It
also does not improve update granularity, which already only rewrites files whose content changed.
Measured 2026-10, `win-x64`, `net10.0`.

One correction worth keeping: the 111 `IL2026` warnings are not 104 Avalonia binding problems. They
are the `Gizmo86.Core` JSON sites reported once through `Gizmo86.Core.csproj` and again through
`Gizmo86.Desktop.csproj`, which references it. Avalonia's reflection bindings produce no trim
warnings here, so compiled bindings are not a prerequisite.

Tested and rejected: **float audio.** A run of `0x3E800000` - exactly `0.25f` - appears at the
same offsets in both bundles, which reads as a sample table, and "Samples" invites the guess. It
does not survive. Interpreting the region as float32 gives magnitudes up to `9.5e34`, denormals
like `9.6e-39`, and a `NaN` in `b05_scene_42`; only 107 of 134 values in `frontend` land in
`[-1, 1]`. Real PCM would not do that. The payload is high-entropy and most likely compressed or
otherwise encoded, and identical bytes at the same offsets across two unrelated bundles suggest a
shared encoded header rather than sample data.

So: `Samples` remains **unread**. No reader, no preview, and nothing inferred from the name.
### Scripts sections: named records, a shared magic, and one stride still missing

`Scripts` items begin where `Textures` items do - immediately after the two-u32 section header -
and open the same way, with `u32 size`, `u32 zero`. `a01`'s first is **733**, `b01`'s is **375**.

Past that the two bundles agree byte for byte where it matters:

```
offset 33   733 / 375            item size, differs per bundle
offset 37   0
offset 41   30 / 15              differs
offset 45   553374527            identical in both - a magic, not data
offset 49   1                    identical
offset 53   466550784            identical
offset 57   21193                identical
offset 61   0                    identical
```

So a `Scripts` item carries a per-item size, a per-item field, and then a **shared sub-header**
that is byte-identical across two unrelated level bundles. That sub-header is what makes these
records rather than opaque blobs, and its constancy across bundles means it describes the section,
not the item.

The records hold **plain ASCII names**. `b01` at offset 113 contains `megamonkeychild_setup`,
split across two 16-byte dumps as `megamonkeychil` / `d_setup` - so names are NUL-terminated and
routinely longer than 16 bytes, which is why a fixed-width read would miss them.

What is still missing is the **stride**: with a magic to anchor on, the item-to-item distance
should be measurable, and until it is, names can be found but not reliably *enumerated*. `count`
for `a01` is 86 and `b01` is 112, so there are enough samples for the stride to be confirmed by
prediction the way the `Textures` stride was. That is the next measurement, and it is the same
method that already worked once.

### What a 3D preview still needs, stated as blockers

A textured model preview needs two things this project does not have, and neither is a coding
problem:

1. **Faces.** `INDEX_MAGIC` (`8F 62 6B F7`) parses commands `0x18` and `0x20`, but the block beside
   a 119-vertex chunk carries indices through 255, so it is not proven to be that chunk's index
   buffer. Without a proven per-chunk index buffer there are no triangles, and no fallback faces
   will be invented.
2. **A model-to-texture association.** The bundle field that would carry it is unidentified - it
   equals the entry's stored CRC in 2 of 260 bundles and repeats across unrelated pairs, so it is
   not a checksum of anything measured. The `_body` / `_head` naming convention is real and is
   exactly why it must not be used as the link.

Point rendering from the vertex positions already read is reachable today. A textured mesh is not,
and claiming otherwise would be the exact failure this file keeps recording.

### Face parsing: the per-chunk association exists, and the indices are single bytes

An earlier draft of this file recorded the face topology as unresolved because "a block beside a
119-vertex chunk carries indices through 255, so it is not proven per-chunk". That reasoning was
incomplete. The external importers settle the association question, and they do it **by ordering**
rather than by adjacency:

- An index block belongs to a chunk when `INDEX_MAGIC` occurs **after that chunk's vertex payload
  and before the next chunk's header**. That is a real, checkable bound - not "the block that
  happens to be nearby".
- The block carries `u32 size` at `magic + 20`, and its commands start at `magic + 26`. So the
  block's own length bounds how far the commands run.
- Command `0x18` is a triangle: **three single-byte** vertex indices, stride 6.
  Command `0x20` is a quad: **four single-byte** indices, stride 7, emitted as two triangles.

The single-byte indices are the real constraint, and they explain the anomaly that started this.
Indices are `u8`, so they address at most 256 vertices. A chunk with 119 vertices is fine; a chunk
with 10,853 - the largest fully-textured one - cannot be indexed this way at all. The importers
handle this by *silently dropping* any face whose indices are not below the chunk's vertex count.

Two things follow, and the second is a policy this project will not copy:

1. A real face parser is achievable, and the per-chunk association is provable by the ordering
   bound above.
2. The importers fall back to **implicit consecutive-vertex triangles** when a chunk has no index
   block. That fabricates geometry. Gizmo 86 will not do it: a chunk without a proven index buffer
   renders as points, or not at all, and says which.

So the 3D preview's remaining blocker is now narrow and specific: chunks above 256 vertices have
**no** index representation in this scheme, and what the game uses for them is unknown.

### Why selecting a script shows no code

`AssetKind.Script` exists and the detector reads the leading type tag correctly, so classification
is not the problem and the entry does get labelled. The pane is empty because **the script body is
undecoded binary**. `GameScriptReader` reads the leading `u32` type tag and then stops; everything
after it is an opcode stream this project has not decoded.

Showing "text/code" for a script therefore means decoding the opcode stream, which is a research
task of the same order as the ones above - not a preview that can be switched on. Until it is
decoded the honest behaviour is what it currently does, but that behaviour is indistinguishable
from "unsupported" to a user, which is the actual defect: a selected script should say *why* it
cannot be shown rather than showing nothing.

### INDEX_MAGIC is not model-specific, which weakens the face reading above

While dumping `scripts.arc` to answer "why is there no code preview", this turned up: the entry
`a14` contains the bytes `8F 62 6B F7` - `INDEX_MAGIC` - **at offset 24**. The same magic the model
importers use to find face data, appearing inside a script.

A script has no faces. So the magic is almost certainly a **generic engine object header** rather
than a model-specific index block, and the face interpretation above is weaker than it looked when
written. What survives is the *command* structure the importers read after the magic - `0x18` as a
triangle of single-byte indices, `0x20` as a quad - and the ordering bound that associates a block
with a chunk. What no longer survives is the assumption that this magic means "faces".

This does not prove the face reading wrong. It proves the magic is not self-describing, so the
association has to be established from the model's own structure rather than from the tag's name.
That is the check to run before any face parser is written.

### What a scripts.arc entry actually contains

`a14`, the largest entry at 8,548 bytes:

```
offset 0    CE 01 00 00                 u32 type tag = 462
offset 24   8F 62 6B F7                 the shared engine magic
offset 84   61 31 34 00                 "a14" NUL-terminated - a name, not just the entry name
offset 96+  a table of tagged words     values ending 06, 07 and 00 recurring
```

There are **no printable runs of five characters or more in the first 4 KB** apart from that one
name. So the body is genuinely a packed opcode stream, not text with binary noise in it, and no
amount of hex or text view will produce something a person can read. That settles the user's
question: reading scripts means decoding the opcodes, and the tag, the name and the record table are
the only readable things at present.

The recurring `06` / `07` / `00` terminator pattern in the table is the most promising lead - it
looks like a sequence of fixed-width records with a kind byte - but its width is not established
here, and guessing it from one entry is exactly the mistake recorded three times above.

### The ordering bound does not hold: face topology is unsolved, and the fallback is fabricating

The previous section proposed associating an index block with a chunk by ordering - the block lies
between that chunk's payload and the next chunk's header. Measured against the installed game, **it
does not hold**:

| Entry | chunks | chunks with a block inside their own span |
| --- | --- | --- |
| `a50` | 1,601 | **1** |
| `quickclaw` | 79 | **0** |

So the index block is not stored beside its chunk. In `a50` exactly one chunk in 1,601 has one, and
even that block decodes to 1,606 indices in range against **1,246 out of range** - so it is not
cleanly that chunk's buffer either.

This also indicts the external importers. Their rule is "first `INDEX_MAGIC` after the payload, but
only if it precedes the next chunk" - and when it does not, they emit **implicit
consecutive-vertex triangles**. By the measurement above that fallback fires for roughly 1,600 of
`a50`'s 1,601 chunks and for all 79 of `quickclaw`'s. The meshes those scripts produce are
therefore mostly **fabricated geometry** that happens to look plausible in Blender.

That settles the question this file has been circling. Concretely:

- Face topology is **not** solved, and the `INDEX_MAGIC` tag is not the key to it. That magic
  appears in a script, it is in 1 chunk in 1,601, and the ordering bound fails - three independent
  reasons not to build a parser on it.
- Gizmo 86's refusal to copy the fallback is now **evidence-based**, not caution. The fallback
  invents faces, and measurement shows it would invent almost all of them.
- The honest rendering of a model today is **points**, from the 1,601 chunks and their vertices that
  are already read correctly, plus UVs for the 431 that are fully in range. That is a real preview
  and it is truthful. Faces wait until the format yields them.

### The region after a chunk's UVs is skin weights, not indices

The one part of a chunk never previously examined is the gap between the end of its UV block and
the next chunk's payload. It is not empty and it is not topology. For `a50`'s first chunks it is:

```
... UV pairs ...
xx xx xx 80   xx xx xx 80   ...   more float32s
1E 00 00 00   u32 count = 30
10 00  08 00  0F 00  07 00  0E 00 ...   u16 values
```

The count is followed by `u16` values, and two independent facts say those are **bone indices, not
vertex indices**:

- They exceed the chunk's own vertex count. A chunk with 13 vertices carries u16s up to **37**. An
  index list cannot address vertices that do not exist.
- Two *different* chunks with the same vertex count (17 and 17) carry a **byte-identical** u16 run.
  Distinct geometry sharing an identical influence list is what two limbs of one skeleton look like;
  distinct geometry sharing an identical index list would be a coincidence.

So a chunk is: bone-matrix run, vertex count, positions, UVs, then **skin weights** - a count, bone
indices, and the floats beside them. That also explains the engine magic appearing once per chunk in
some files and never in others: it is a weights structure, not a face block.

This is the first confirmed identification of the gap, and it is a negative result for the thing
being hunted. The primitive stream is still nowhere: not per chunk, not non-indexed, not in the
weights. The next place to look is the bytes **before** each chunk's vertex count, and the chunk
header fields still carried as unidentified.

### Before the vertex count: a per-chunk counter, and no topology

The last unexamined region is the 48 bytes before each chunk's payload. There is no face data there.
What is there, between the previous chunk's weights and this chunk's bone-matrix run:

```
... u16 (weights tail) ...
06                  a constant byte, 0x06 on every chunk measured
93 00 00 00         a u32 that INCREMENTS BY ONE PER CHUNK
01 00 00 00         the bone-matrix run begins
```

For `a50`'s chunks 1-5 the counter reads `0x93, 0x94, 0x95, 0x96, 0x97`. It is **not** a 0-based
chunk index - chunk 1 already carries 147 - so it is some object, mesh or material identifier.
Beside it sits a 4-byte value ending in `0x26` (`D0 98 79 FC 26`, then `B8 D8 A3 26` repeated across
several chunks).

A per-chunk identifier is exactly what a texture association would need, which makes this the most
promising lead in the file: it is the only thing found so far that could resolve the model-to-texture
blocker and possibly say something about grouping. It is unexamined.

So topology is now excluded from four places - per chunk, non-indexed triples, the post-UV weights,
and the pre-count header. See `docs/HANDOFF.md` for the consolidated elimination table.

### The count field is the item count, and I read offsets as counts once

An earlier draft of this section claimed the count field was unidentified because `HarryPlayer`
reported 3 while holding 50 items and `ui_page_bomberman` reported 1 while holding 56. **Both
figures were wrong.** They were byte *offsets* from a debug dump - 50, 65,639 and 98,458 for
`HarryPlayer` - read as item counts. Counting the `TXFL` tags directly gives **3** and **1**, which
agree with the count fields.

So the section header is: NUL-terminated section name, `u32 itemCount`, one unidentified u32, then
`itemCount` items of:

```
u32 size     covers the name and its NUL plus the payload
u32 zero     zero on every item measured
"TXFL"       tag
name NUL     ASCII, then the payload, together exactly `size` bytes
```

An item therefore advances the next size field by `size + 12`. `HarryPlayer`'s three items land at
offsets 42, 65,631 and 98,450 with sizes 65,577, 32,807 and 8,233; the second size predicts the
third offset exactly, so the stride is read rather than fitted.

`a01` opens with a `Scripts` section whose items are not `TXFL` records, so the texture lister
correctly returns nothing for it - but it returns nothing *silently*, and cannot yet distinguish
"this bundle has no textures" from "this is not a texture section". That gap is real and is why no
preview claims a bundle is textureless.

### What this means

The bundle holds named, sized sub-assets, and a texture inside one is `size` + `TXFL` + `name`
(§20). The *enclosing* record's field order is not yet settled, so a bundle reader cannot yet
enumerate its parts, and none is written.

The preview rule from §20 therefore stands unchanged and is now load-bearing rather than
premature: **a texture may only be attached to a model when a bundle record has been parsed and
the texture's name read out of it.** The naming convention (`quickclaw_body`) is real and is
exactly why it must not be used.

## Method

Three traps, each of which produced a wrong intermediate conclusion:

- **Module enumeration must run in a 32-bit host.** From 64-bit PowerShell,
  `Process.Modules` on this 32-bit game returned **7 modules** and looked like
  an answer. Run under `%WINDIR%\SysWOW64\...\powershell.exe`, it returns 77.
- **`PrintWindow` returns an all-white bitmap** for the game's D3D window
  (`mean=255.0` on every frame, at every size). Screen-grab the window rect via
  `CopyFromScreen` instead. The same trap is already recorded for this
  repository's own Avalonia window in
  [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md) Â§ Harness facts â€” it is a
  property of accelerated surfaces, not of one application.
- **Embedded C# in `Add-Type`**: needs `using System.Runtime.InteropServices;`
  for `DllImport`; a method named `Main` is taken as an entry point and fails to
  compile ("has the wrong signature to be an entry point"); and an unused local
  is promoted to a warning *as an error* by default.

## Safety

The install is 1,176 MB / 2,164 files. Probes ran on a `robocopy` copy under
`%LOCALAPPDATA%\Temp\opencode\tle-probe`, spot-checked byte-identical on
`Game\PITFALL The Lost Expedition.exe` and `Start.exe` before use.

After all probing:

| Check | Result |
| --- | --- |
| Registry export SHA-256 vs pre-probe baseline | `D04038308AF91052â€¦C94370` â†’ identical |
| Install vs disposable copy, full recursive SHA-256 on all files | 2,164 = 2,164, 0 only-in-install, 0 only-in-copy, 0 differing |
| Installed game | byte-identical and unmodified |

The registry baseline is re-derivable: `reg export` of the game key, hashed.
The stub `d3d9.dll` used for the interception test was created in temp, placed
only in the disposable copy, and deleted immediately after the run.
