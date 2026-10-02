# Game Settings page — design

2026-10-02. Supersedes nothing; this is the roadmap's deferred
"Modern Windows game settings" milestone, started early at the user's request.
V1 Stage 3 (images, audio, video) remains awaiting approval and is unaffected.

## What this is

A second top-level page in the desktop app, beside **Files & Assets**, called
**Game Settings**. It shows the graphics settings the game is actually running
with, under the game's own names, decoded from where the game keeps them.

Milestone 1 is **read-only**. Milestone 2 adds writing, and the windowed-mode /
custom-resolution work, which is a different mechanism entirely — see
[Milestone 2](#milestone-2-not-part-of-this-design).

## Where the settings live

`HKCU\Software\Aspyr Media\PITFALL The Lost Expedition\Settings`, written by the
game's own Configuration Utility (`Start.exe`, 487,424 bytes, whose window title
is `PITFALL: The Lost Expedition - Configuration`).

**This is the registry, not a file.** The install contains no `.ini`, `.cfg` or
any other settings file — a recursive scan of `D:\Games\Pitfall - TLE` for
settings-shaped extensions returns only `ReadMe.txt`. `Start.exe` carries the
Aspyr uninstaller's own wording, *"System registry entries have been removed and
the INI file (if any) was deleted"*, which confirms registry-primary with an
optional INI that this install does not have.

Nothing in this design writes a game file. That is the point: the roadmap forbids
distributing patched game executables, and this milestone needs no patch.

## The vocabulary, measured

Every row below was measured on this machine on 2026-10-02, not inferred.

| Setting | Registry | Value here | How it was established |
| --- | --- | ---: | --- |
| Screen resolution | `resolution`, DWORD | 4 | The utility's radio group is on **Extreme (1600 x 1200)** while the value is 4, and the group lists five choices Low→Extreme. Index is 0-based in that order. |
| full screen anti-aliasing | `options` **bit 5** (0x20) | on | Unticking the box and saving took `options` 50 → 18. |
| Detailed Shadows | `options` **bit 1** (0x02) | on | Unticking and saving took 50 → 48. |
| Enable hi-res water | `options` **bit 4** (0x10) | on | Unticking and saving took 50 → 34. |
| distance | DWORD | 50 | Present, **undecoded**. Not exposed on the utility's Options tab. |
| keyboard bindings | `k0_0` … `k0_19` | various | The utility's **Keyboard** tab. Not decoded. |
| gamepad bindings | `gp0_0` … `gp0_19` | various | The utility's **GamePad** tab. Not decoded. |

`options = 50` is `0b110010`, i.e. bits 1, 4 and 5 — all three boxes ticked,
which matches the utility's state exactly.

**Method, because it is reusable.** The game's own Configuration Utility is the
oracle. Click one control, press *Save Settings and Quit*, and read the registry
diff. Between cycles the key is restored from a snapshot this repository captured
itself, and the restore is **proved** by comparing an export's SHA-256 against
the baseline's. An earlier attempt used `reg import`, which failed *after* a save
had already landed and left `options` at 18; it was restored and re-verified
byte-for-byte. Restore-from-captured-values plus a hash comparison is the method,
not `reg import`.

### These three are independent, and already both on

Anti-aliasing is bit 5 and hi-res water is bit 4 — separate bits with no
exclusion between them, and **both are set in the live configuration right now**.
Nothing in the settings forces a trade-off between them.

The ReadMe's warning — *"Turning on FSAA at high resolutions for some video cards
may cause graphics problems"* — is about rendering, not about the bitmask. Hi-res
water additionally requires Shader Model 3.0 per the ReadMe; this machine has an
RTX 4070 Laptop GPU plus Intel UHD, so that requirement is met with room to
spare. **Whether both actually render correctly is an in-game observation and is
not claimed by this design.**

## Two findings that close off options

Both cost real probing and both are negative. They are recorded so no future
session re-derives them.

**1. The resolution table is fixed at five entries.** With `resolution` set to 6,
the Configuration Utility offered the same five choices and no sixth appeared.
So `resolution` indexes a five-entry table and the game cannot present anything
else. Consequently:

- "custom resolutions" are **not achievable** through this setting;
- filtering the preset list by monitor support is a **no-op in practice**, since
  every one of the five is supported by any modern display;
- all five are 4:3, so even *Extreme* is letterboxed or stretched on a 16:10 panel.

**2. `options` bit 0 is not a fullscreen flag.** It is unset and has no checkbox.
Setting it (50 → 51) and launching the game produced `D3DProxyWindow` and
`PitFall - The Lost Expedition` both 1600x1200 at (0,0) — and a control run with
bit 0 clear produced **identical** windows. The bit has no observable effect.
Windowed mode is therefore **absent from the game's settings**, which is why a
third-party `WindowedMode.asi` exists for exactly this.

## Architecture

### Core — `Gizmo86.Core.GameSettings`

An immutable snapshot type. It owns the vocabulary, because that is format
knowledge and format knowledge already lives in Core.

```csharp
public sealed record GameSettingsSnapshot(
    IReadOnlyList<GameResolution> Resolutions,   // index 0..4, the game's own labels
    int ResolutionIndex,
    GameGraphicsOptions Options,                 // the three decoded toggles
    IReadOnlyList<UndecodedValue> Undecoded);    // distance, k0_*, gp0_* — named, not guessed
```

- `GameResolution(int Index, string Label)` — labels are the game's: *"Low (640 x 480)"*.
- `GameGraphicsOptions(bool FullScreenAntiAliasing, bool DetailedShadows, bool HiResWater)`
  with a `FromBits(int options)`. The inverse is deliberately absent from milestone
  1 — nothing needs it, and milestone 2 adds it together with the code that writes,
  where it must **preserve every other bit** rather than rebuild the word.
- `UndecodedValue(string Name, int RawValue)` — shown, not interpreted.

### Core — `IGameSettingsStore`

Milestone 1, deliberately read-only and nothing more:

```csharp
public interface IGameSettingsStore
{
    GameSettingsSnapshot Read();
}
```

`AspyrGameSettingsStore` is the Windows implementation over
`Microsoft.Win32.Registry`. Behind the interface for three reasons: the mapping
becomes unit-testable with no Windows and no game; a non-Windows build gets a
store that reports "unsupported" rather than throwing `PlatformNotSupportedException`
at the UI; and milestone 2's write path lands on the same seam.

**The write half is not in milestone 1.** `Write`, `CaptureSnapshot` and
`Restore` are added to this interface in milestone 2, in the same commit as the
code that calls them. Shipping them now would mean shipping three members with no
caller anywhere in the tree, which is the exact condition
`DependencyHygieneTests` exists to prevent — and the reason `StbImageSharp` was
removed from this repository in the first place.

### Desktop — the page

A `TabItem Header="Game Settings"` beside `Files & Assets`, with three groups
mirroring the utility's Options tab, and a fourth for what is not decoded:

- **Screen resolution** — the five labels, current one selected, disabled.
- **Miscellaneous options** — three checkboxes reflecting current state, disabled.
- **Undecoded values** — `distance` and the binding indices, as raw numbers with a
  one-line explanation of why they are not interpreted.

Disabled rather than hidden: the page is a mirror, and a control that cannot be
used yet is more honest as a visible disabled one.

## Safety

- Milestone 1 performs **no writes at all**, and ships no write API.
- The registry key is the game's, not the install's, so nothing under
  `Game\data` is touched — the install stays read-only, as `AGENTS.md` requires.
- Milestone 2 takes a snapshot before its first write and offers restore.

## Testing

| Test | Kind | Asserts |
| --- | --- | --- |
| Resolution table decodes index 4 | unit, fake store | `Extreme (1600 x 1200)` |
| Each toggle maps to its bit | unit, fake store | 50 → all three on; 18 → AA off; 48 → shadows off; 34 → water off |
| Bits with no decoded meaning are preserved | unit | `FromBits` does not claim a meaning for them, and the page lists them as undecoded |
| Undecoded values are listed, not interpreted | unit | `distance` present, no label claimed |
| The installed game decodes to Extreme + all three on | `GameFact` | the real key, read-only |
| A non-Windows store reports unsupported rather than throwing | unit | the page shows a reason instead of crashing |

Milestone 2 adds the snapshot/restore round trip against a temporary store
*before* any code of its touches the real key, and a test that a write preserves
every bit this design has not decoded.

The `GameFact` is the one that ties the mapping to the game rather than to itself:
if a future game version renumbers its bits, it fails.

## Milestone 2, not part of this design

Three things milestone 1 cannot deliver, none of them reachable through the
settings key. The blocking constraint was measured, not assumed.

### The EXE is packed, so there is nothing to patch

`Game\PITFALL The Lost Expedition.exe` has two sections, a `.text` entropy of
**7.943 of 8.0**, and an import table containing **`kernel32.dll` and nothing
else**. It is a compressed container that unpacks itself at load. So rebuilding
is impossible (no source was ever released) and patching means dumping the
unpacked engine, editing the dump and re-injecting — version-specific per build.
Full evidence in `docs/GAME-RUNTIME.md` § 1.

### What does work: an app-local DLL

The packed engine resolves `d3d9.dll` by plain name, so the ordinary search order
applies and **a DLL placed beside the executable is the one that loads.** Measured
on a disposable copy: the baseline resolves `d3d9.dll` from `SYSTEM32`; with an
export-less stub beside the EXE the loaded path becomes the game folder and the
game fails with "Entry Point Not Found" — which is the proof, since the only
thing wrong with the stub is that it exports no `Direct3DCreate9`.

That makes these reachable, none of them touching the EXE, all reverted by
deleting a file:

| Goal | Mechanism | Notes |
| --- | --- | --- |
| Windowed mode | `D3D9On12` as `d3d9.dll` | Microsoft's own D3D9→D3D12 layer; their engineer documents app-local use as meaning windowed mode |
| Custom resolutions | `dxwrapper` with `ForceDirect3D9On12` | 9on12 alone **cannot** do this — it translates calls, it does not change the five modes the engine believes in |

`dxwrapper` is GPLv2. It ships as an optional external component with its
licence, never linked into this repository's binaries, and the install is
restored by removing its folder.

### Skip intro

Requested as a third milestone-2 item, and it is the **hardest** of the three.

**There is no setting for it.** The game's registry key contains only `version`,
`pad0`, `resolution`, `options`, `distance` and the `k0_*` / `gp0_*` bindings.

**There is also no video to skip.** This install ships no video files at all:
nothing with a video extension anywhere, `movies.arc` is **0 bytes**, and no Bink
(`BIKF`/`BIWF`) signature exists in the EXE or any archive. The four platform
cutscenes — `start_screen`, `attract`, `eor_logo`, `atvi_logo` — ship on PS2 and
Wii but not on PC disc 1, while `index.ind` still lists all four because that
manifest describes the platform's full archive set.

So the intro is **engine-rendered and scripted**: `scripts.arc` holds a trigger
named `play intro`, and the legal screen is the Quickdata page
`qdata\legal\legalscreen.qdp`. In-level cinematics are the same kind of thing
(`m05_cinematic_gizmo_start`, `a01-nicole movie`, `b62-movie bflies`), which has
one useful consequence — **they are unaffected by any D3D shim**, so windowed mode
and a resolution override apply to them like any other frame.

That leaves three routes, none of them free:

1. **A launch switch.** Never tested, and the obvious candidates are guesswork.
2. **A hook** that jumps past the sequence — the same interception point as the
   shim, so it could ride along with it.
3. **An archive edit** to `scripts.arc` / `quickdat.arc`. This is the most
   direct, and `AGENTS.md` explicitly gates it behind "archive writing,
   validation, and rollback", which the read path does not satisfy. It is also
   the only route that edits game data, which this project has been careful to
   avoid.

A `binkw32.dll` proxy was considered and **discarded**: `binkw32.dll` does load
from the game folder by name, so it would be interceptable, but with no Bink data
in the install it would break nothing and skip nothing. Recorded in
`docs/GAME-RUNTIME.md` § 5 so it is not proposed again.

Also unanswered and recorded rather than guessed: what `distance` means, and what
`k0_*` / `gp0_*` encode. Both are decodable by the same flip-and-observe method if
they are ever wanted.

## Provenance

- Registry read and written read-only by this repository; the game's own utility
  was driven as the oracle, and the key was restored and hash-verified after every
  change. Final state byte-identical to baseline
  (`D04038308AF91052…C94370`).
- Screenshots and probe logs: `C:\Users\Nick\AppData\Local\Temp\opencode\probe\`
  (`gamesettings`, `bitspike`, `bitspike2`, `spike2`, `control`) — uncommitted.
- Milestone-2 runtime probing ran on a disposable `robocopy` copy under
  `%LOCALAPPDATA%\Temp\opencode\tle-probe`, never the install. Afterwards the
  registry export hashed identically and a full recursive SHA-256 over all 2,164
  installed files found 0 differing, 0 extra and 0 missing. See
  `docs/GAME-RUNTIME.md` § Safety.
