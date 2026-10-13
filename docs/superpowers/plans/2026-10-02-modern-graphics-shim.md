# Modern graphics shim + Game Settings page - implementation plan

Written 2026-10-02. Design: [2026-10-02-game-settings-design.md](../specs/2026-10-02-game-settings-design.md).
Runtime evidence: [GAME-RUNTIME.md](../../GAME-RUNTIME.md).

## What we are building, and why it is shaped this way

Two milestones, because the user asked for both:

- **Milestone 1** — a read-only **Game Settings** page showing the game's real
  graphics settings under the game's own names.
- **Milestone 2** — **windowed mode and custom resolutions**, delivered by a small
  32-bit `d3d9.dll` proxy we write ourselves, installed and removed by the app.

Everything about milestone 2 follows from measurements, not preference:

| Constraint | Measured consequence |
| --- | --- |
| The EXE is packed (`.text` entropy 7.943/8.0, imports only `kernel32.dll`) | Cannot be rebuilt or usefully patched. A drop-in DLL is the only route. |
| An app-local `d3d9.dll` **is** loaded by this game | The proxy approach works. Proven with an export-less stub. |
| `D3D9On12` is a translation layer | It cannot add resolutions — only intercepting `CreateDevice` can. Hence our own proxy rather than a bare shim. |
| Six PC `.smo` Bink movies and 68 `.dee` streams are present; startup roles are unresolved | **Skip-intro remains a separate milestone.** Trace cold-start state and a normal completion path before choosing a narrowly scoped bypass. |

## Toolchain

`LLVM-MinGW` (winget `MartinStorsjo.LLVM-MinGW.UCRT`), which cross-compiles to
`i686` and ships `d3d9.h` / `d3dtypes.h`. No Visual Studio on this machine.

```
<mingw>\bin\i686-w64-mingw32-clang.exe --target=i686-w64-windows-gnu -shared -O2 -o out.dll in.c
```

Verified: emits a `0x14C` (i386) PE.

**Hand-rolling the D3D9 ABI is not allowed.** `D3DPRESENT_PARAMETERS` must match
the SDK exactly or we corrupt the game's stack. We use the shipped headers and
link nothing against `d3d9.dll` — the real one is resolved at run time with
`LoadLibrary` + `GetProcAddress`, so there is no import to satisfy and no chance
of accidentally recursing into ourselves.

## Phase A — measure before implementing

Write a **logging-only** proxy first. It forwards everything to the real
`d3d9.dll` and changes nothing, logging to a file beside itself:

- which entry point the engine calls: `Direct3DCreate9` or `Direct3DCreate9Ex`;
- every `CreateDevice` request: backbuffer width/height/format, `Windowed`,
  the `hwnd`, swap effect, and the adapter;
- whether the engine ever calls `Reset` with different parameters, which a
  backbuffer change forces.

**Why this is a separate phase:** `IDirect3D9Ex` has ~120 methods versus ~17 for
`IDirect3D9`. Whether we must proxy the `Ex` interface — and therefore how much
code this is — is not knowable without running it. Guessing here risks a proxy
that compiles, installs, and silently fails to intercept anything.

Run on the disposable copy at `%LOCALAPPDATA%\Temp\opencode\tle-probe`.

### Exit criterion

A log showing the exact `CreateDevice` arguments. No milestone-2 code is written
before this log exists.

## Phase B — the override

Given Phase A, intercept only what is needed:

- Wrap `IDirect3D9` (and `IDirect3D9Ex` **only if** Phase A shows it is used).
- On `CreateDevice`, rewrite the presentation parameters: force `Windowed = TRUE`
  and substitute a caller-supplied backbuffer size.
- Return the **real** device pointer unwrapped. Because the size is decided at
  creation rather than by rewriting a live backbuffer, no `IDirect3DDevice9`
  proxy is needed at all — that is the difference between this and a large
  wrapper. Confirm from the Phase A log whether the engine calls `Reset`, and
  handle that call if it does.
- Read the desired mode from a small config file beside the DLL so the app can
  change it without recompiling.

### Exit criterion

A run on the disposable copy showing the requested resolution, windowed, correct
aspect, and the game still playable to the title screen.

## Phase C — packaging

The user's requirement: **a non-technical person opens the app and it works.**

- The game folder is found from `HKCU\Software\Aspyr Media\PITFALL The Lost
  Expedition\Install\path`, which already holds `D:\Games\Pitfall - TLE\`. No
  folder-picking.
- **Install writes one new file and modifies nothing existing.** Disable deletes
  exactly what was added. Verified by hashing the install before and after.
- Plain-language status: not installed / installed / game not found / needs
  administrator rights / shim quarantined by antivirus.
- Antivirus is a real risk and is stated in the UI, not hidden: a proxy DLL beside
  an executable is textually the shape of malware, we cannot code-sign, and the
  honest handling is to explain the warning and name the file.

## Milestone 1 — the read-only page

Unchanged from the design: `GameSettingsSnapshot` and `IGameSettingsStore` in
`Gizmo86.Core`, a Windows registry implementation, a second top-level tab, disabled
controls, undecoded values listed rather than guessed. **Read-only, and no write
API shipped at all** — a member with no caller is what `DependencyHygieneTests`
exists to prevent.

## Verification rules for this work

- The **disposable copy only** for anything that writes. The installed game is
  read-only until `AGENTS.md`'s archive-writing gate passes.
- **Close the game gracefully, never `Stop-Process -Force`.** Force-killing a
  process that owns a display-mode change breaks the Windows taskbar; observed
  twice on 2026-10-02. `CloseMainWindow` first, and treat a timeout as a finding.
- Registry exported and SHA-256 compared before and after every run.
- No game file is modified, and that is checked by hashing, not asserted.

## Risks

| Risk | Handling |
| --- | --- |
| Engine ignores our rewritten parameters | Phase A log tells us what it asks for before we depend on it |
| Engine calls `Reset` and undoes the override | Known from Phase A; handle it or report it honestly |
| Antivirus quarantines the DLL | Detected and explained in-app; never silently |
| Game update changes the EXE | The proxy depends on the D3D9 API, not on the EXE, so a rebuild does not invalidate it — unlike a patch |
| Write fails under `Program Files` | Report "needs administrator" rather than failing silently |

## Explicitly not in this plan

- **Skip intro.** A cold-launch trace confirms six `.smo` Bink movies alongside scripted 3D content. Their startup roles and completion behavior are unresolved. A startup-state-scoped bypass is separate work.
- Editing `scripts.arc` / `quickdat.arc`, which `AGENTS.md` gates behind archive
  writing, validation and rollback.
- Distributing anything derived from a modified game executable.