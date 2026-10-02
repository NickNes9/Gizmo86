# The game process at runtime

Everything here was measured on **2026-10-02** against the installed PC game at
`D:\Games\Pitfall - TLE`. Nothing was inferred from documentation, and nothing is
carried over from a previous session without a measurement attached.

The rule that made these findings safe: **the installed game was never written
to.** Every run used a disposable copy, and both the registry and the install
were proved unchanged afterwards. The verification is recorded in
[§ Safety](#safety) because "we were careful" is not a check.

---

## 1. The EXE is packed, so patching it is out

`Game\PITFALL The Lost Expedition.exe`, 1,850,880 bytes.

| Evidence | Value | What it means |
| --- | --- | --- |
| PE sections | `.text` + `.rsrc` only | No separate import table section worth the name, no `.rdata`, no `.data` |
| Import table | **`kernel32.dll` only** | No `d3d9`, no `user32`, no `gdi32` — a D3D9 game that imports none of them |
| `.text` entropy | **7.943** of 8.0 | Indistinguishable from random data; compressed or encrypted |

Three signals agree: the engine is a packed container that decompresses itself
into memory at load. **Consequences:**

- **Rebuilding is impossible.** There is no source. Aspyr never released the
  engine, and what ships is compressed data rather than editable code.
- **Patching is technically possible and a bad trade.** It means dumping the
  engine from a running process, locating the data you want inside the dump,
  patching the dump, and re-injecting or re-packing. Every step is tied to one
  build.
- **Do not read a low import count as "the game does not use Direct3D".** It
  does — see § 2. The packer resolves its imports at run time.

## 2. What the process actually loads

Enumerated from a **32-bit** host while the game ran (§ Method). 77 modules peak.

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
with a standard `#32770` **"Entry Point Not Found"** dialog — which is the
positive result: our file was loaded, and the only reason it failed is that it
does not export `Direct3DCreate9`.

**So every tool built on this mechanism applies unchanged:** Microsoft's
`D3D9On12` (as `d3d9.dll`), `dxwrapper`, `ForceD3D9On12`, `neun-auf-zwoelf`.
Reverting is deleting one file. No existing file is modified.

### Correction worth keeping

Two wrong conclusions were reached in this session before the probe was run, and
both came from reasoning instead of measuring:

1. "The game imports only `kernel32.dll`, so a `d3d9.dll` proxy cannot work."
   Wrong — dynamic resolution does not defeat the application-directory search
   order. § 2 and § 3 above are the measurements.
2. "`Kbhook.dll` is loaded by its exact name, so no ASI loader can work either."
   Also wrong in its conclusion: an ASI loader does not need the game to import
   `dINPUT8`; it proxies the system copy, and the game reaching its own DLL by
   name says nothing either way. The loader's existence is still unlocated
   ([EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md) §4).

The lesson worth carrying: on this engine, **probe before concluding, and never
conclude from a probe that failed to produce data.** A `Process.Modules` read
that returned 7 modules was a 64-bit/32-bit failure, not a fact about the game.

### What the shim does *not* do

`D3D9On12` is a **translation layer**: it converts the game's D3D9 calls into
D3D12 calls. It does not change the five modes the engine believes exist. That
list lives inside the packed engine (§ 1), so asking for 1920x1080 still gets
1600x1200.

- **`D3D9On12` as `d3d9.dll`** → windowed mode. Microsoft's own engineer states
  the app-local override means "they would likely need to play in windowed mode",
  and notes the open-source build does not support exclusive fullscreen.
- **`dxwrapper`** → windowed mode **and** a resolution override, because it hooks
  `CreateDevice` and can rewrite the backbuffer. GPLv2, shipped as an optional
  external component, never linked into this repository's binaries.

## 4. The startup sequence, and why "skip intro" is not a setting

Measured by screen-grabbing the game window on a disposable copy.

| Elapsed | What is on screen |
| --- | --- |
| ~0–8s | Copyright / legal screen, bright, static |
| ~10–90s | Intro video, playing (`binkw32.dll` loaded) |
| ~90–120s+ | **Title screen: "Press [Esc] to Begin"** |

Window facts: class **`PITFALL CLASS`**, title `PitFall - The Lost Expedition`,
client 1600x1200 (outer 1624x1224) at (0,0) on this 3200x2000 panel.

**There is no intro flag to set.** A full dump of the game's registry key
(`HKCU\Software\Aspyr Media\PITFALL The Lost Expedition`) contains exactly:

- `Install\path` → `D:\Games\Pitfall - TLE\`
- `Settings\version` = 1, `pad0` = `""`
- `Settings\resolution` = 4, `options` = 50, `distance` = 50
- `Settings\k0_0` … `k0_19` (keyboard bindings), `gp0_0` … `gp0_19` (gamepad bindings)

No subkeys beyond `Install` and `Settings`, and no other Aspyr keys anywhere
under `HKCU\Software`.

### Synthetic key injection does not reach the game

Worth recording as a closed question, because "just send Esc" is the obvious
cheap answer and it does not work:

- **13 `ESC` presses from 115s onward, at the title screen where the on-screen
  prompt is literally "Press [Esc] to Begin"** → still on the title screen at
  165s.
- **`ESC` every 2s from 4s onward** → the intro video kept playing; the screen
  never went static.

The failure is not an automation artefact we can assume away, because the
control case had the game telling us exactly which key it wanted. The port reads
input through DirectInput and its own `Kbhook.dll`, and a message-injected key
does not arrive that way.

**The remaining viable route for skip-intro is the same mechanism as § 3:**
`binkw32.dll` is loaded from the game folder *by name*, so a `binkw32.dll`
placed beside the EXE would be loaded instead, and could end playback
immediately. That is a hypothesis with a proven loading mechanism, not a
measured result — no command-line switch has been tested either.

## Method

Three traps, each of which produced a wrong intermediate conclusion:

- **Module enumeration must run in a 32-bit host.** From 64-bit PowerShell,
  `Process.Modules` on this 32-bit game returned **7 modules** and looked like
  an answer. Run under `%WINDIR%\SysWOW64\...\powershell.exe`, it returns 77.
- **`PrintWindow` returns an all-white bitmap** for the game's D3D window
  (`mean=255.0` on every frame, at every size). Screen-grab the window rect via
  `CopyFromScreen` instead. The same trap is already recorded for this
  repository's own Avalonia window in
  [DESKTOP-ACCEPTANCE.md](DESKTOP-ACCEPTANCE.md) § Harness facts — it is a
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
| Registry export SHA-256 vs pre-probe baseline | `D04038308AF91052…C94370` → identical |
| Install vs disposable copy, full recursive SHA-256 on all files | 2,164 = 2,164, 0 only-in-install, 0 only-in-copy, 0 differing |
| Installed game | byte-identical and unmodified |

The registry baseline is re-derivable: `reg export` of the game key, hashed.
The stub `d3d9.dll` used for the interception test was created in temp, placed
only in the disposable copy, and deleted immediately after the run.