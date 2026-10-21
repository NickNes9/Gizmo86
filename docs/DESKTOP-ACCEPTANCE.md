# Desktop visual acceptance — 2026-10-02

Fresh run of the published Windows desktop against the installed PC game. This
exists to close the two items that Stage 1 left open and Stage 2 deferred:
**texture-preview visual acceptance** and **native folder-picker completion**.
It also records three defects found, two of them in the automation surface
rather than in the app.

Read with [TESTING.md](TESTING.md) (CLI is the default; desktop checks are
reserved for layout, appearance and real UI interaction) and
[RESEARCH.md](RESEARCH.md).

## Provenance

- Build: `dotnet build Gizmo86.sln -c Release` — **0 warnings, 0 errors**.
- Publish: `scripts/publish.ps1 -Target Desktop` →
  `artifacts/archive/legacy-publish-20261020/Desktop/win-x64/Gizmo86.Desktop.exe`, **97.19 MB**,
  self-contained, win-x64, 2 symbol files pruned, 0 stray files.
- Source read-only throughout: `D:\Games\Pitfall - TLE`, opened `FileAccess.Read`
  with `FileShare.Read` by the app; nothing under `Game\data` written. Harness
  scripts and screenshots live uncommitted under
  `C:\Users\Nick\AppData\Local\Temp\opencode\probe\` (`accept06`, `geom01`,
  `rows01`, `picker02`).
- **Display: 3200x2000 physical, `GetDpiForWindow` = 168 (1.75x scale).**
  Everything below is measured in physical pixels at native resolution.
- No game binary was executed. No third-party tool was executed.

## The two things this closes

**1. The texture preview genuinely draws.** Selecting `textures.arc` reports
**`1,703 / 1,703 in this archive`**, the middle pane lists real entries across
all four shipped formats (`Dxt1`, `Dxt3`, `BytePalette`, `Rgba32`), and
selecting entry `kh_healingfont_frosty` renders a crisp **256x256 DXT1** image in
the Preview pane with the caption `256 × 256`. Evidence:
`probe\rows01\crops\inspector-texture-preview.png`.

**2. The native folder picker completes.** Launched with **no** game argument, so
the picker is the only way in. `Open folder…` opens a genuine native dialog —
window class **`#32770`**, title **`Choose a folder to browse`**, 50 automation
elements. Navigating the address bar to `D:\Games\Pitfall - TLE` and pressing
**Select Folder** closes the dialog and the app loads the folder:

```
path text:  D:\Games\Pitfall - TLE\
status:     20 .arc file(s) • 16,322 entries • 4 standalone images • 0 unreadable files.
```

**The picker returns a trailing backslash and the command-line argument does
not.** Both are handled. That is worth stating because a trailing separator is a
classic path-joining trap and this is the one place the two entry paths differ.

## Everything else observed, working

| Area | Evidence |
| --- | --- |
| Layout fills the window exactly | root layout 3200x1876 vs client 3200x1876 — ratio **1.0000 × 1.0000** |
| Status line renders in full | `probe\accept06\crops\max-bottom-1820-1975.png` |
| Filesystem tree, two levels | `Game` → `data` → 34 rows with real names and byte sizes |
| Thumbnails grid | 16 decoded thumbnails, checkerboard behind alpha, correct names, ellipsis on long names, selection highlight (`probe\rows01\crops\middle-thumbnails-on.png`) |
| Alpha honesty | `harry_run_05` (DXT3) shows a sprite over the checkerboard; `book_insert_snowbowler` (BytePalette) shows line art over it; `lightmap_lev_*` renders as a soft blob, `tnt_scorch_mark` nearly transparent |
| Metadata pane | name, category, archive, format, size, offset, stored CRC, **full 64-hex SHA-256** |
| Hex pane | begins `54 58 46 4C` (`TXFL`) then the embedded name then `00`, matching `docs/formats/txfl.md` |
| All four inspector tabs | Preview / Metadata / Hex / Text all switch with an entry selected |
| Inventory window settles | **`18,486/18,486 items • 2,164 physical files`**, matching `STAGE2-REPORT.md` exactly |
| Inventory honesty | rows read `Game/data/Dee/22aae86f.dee — Bink media • identified/raw` and `Game/binkw32.dll — data • raw-only/unresolved` |
| `fonts.arc` | `2 / 2 in this archive`, each entry described (`Name-led data — The payload begins with its own name 'pitfall_harry'`) |

## Defects

### D1 — the inspector tab strip wraps at the default window size

At the app's **default** size (window 1949x1289, client **1925x1225**) the four
inspector tabs sit on **two rows**:

| Tab | X | Y | W |
| --- | ---: | ---: | ---: |
| Preview | 1378 | 506 | 181 |
| Metadata | 1559 | 506 | 214 |
| Hex | 1773 | 506 | 112 |
| **Text** | 1378 | **591** | 112 |

Two distinct row Y values, so `Text` is pushed onto its own line. This is not a
tight fit: the client runs to x=2025, `Hex` ends at 1885, and the next tab needs
112px against ~140px free. At **maximized** size all four sit on one row
(all Y=406), so the defect only appears at the size the app actually opens at.
Evidence: `probe\accept06\crops\default-window-native.png`, `probe\geom01\run.log`.

### D2 — `TreeViewItem` exposes no `ExpandCollapsePattern`

Supported patterns on a tree row are **Scroll, SelectionItem, ScrollItem** — and
no ExpandCollapse. The tree therefore cannot be expanded by keyboard or by
assistive technology; only the chevron `ToggleButton` responds to a click. This is
what made the first three acceptance attempts stall. Evidence: `probe\geom01\run.log`.

### D3 — UIA bounding rects for virtualized tree rows are wrong

An off-screen row reports the **whole scroll content**: `textures.arc` reported
`35,391 777x2220` inside a `777x1464` viewport, and the TreeView exposes no
working `ScrollPattern` (`VerticalScrollPercent` = -1). A click computed from
such a rect silently lands on a *different* row — one run "selected textures.arc"
and actually selected `fade.arc`, producing a plausible-looking screenshot of the
wrong file.

**These two together are the reason D2 matters beyond accessibility:** no
UI-automation harness can address this tree by position. What does work, and what
a future harness must use:

- **verify clicks by `SelectionItem.IsSelected`** — trustworthy;
- **address rows by keyboard** (`VK_DOWN`) with a selection assertion per step;
- or address only rows that are genuinely visible, computing pixel positions from
  a screenshot and asserting the row's own size label afterwards.

`IsSelected` and label text are reliable; `BoundingRectangle` is not.

## By design, not defects

The four files the game ships behind `.arc` names are not archives. Selecting one
shows the archive reader's wording as ordinary grey text, e.g.

```
fade.arc: Header table offset 196608 does not leave room for a 4-byte entry count
inside a 16428-byte archive. Leading bytes: 00000300
```

with the leading bytes correctly read (`424D3630` = `BM60` for `brush.arc`,
`424D3600` for `Splash.arc`). This is deliberate and documented at
`src/Gizmo86.Desktop/ViewModels/CatalogTreeNode.cs:59-65`, which notes the message
"is true of the archive reader and false of what the user did". It is
user-hostile wording for something that previews perfectly well as an image, but
it is a known trade, not a regression, and it is not presented as an error.

## Game Settings page — accepted 2026-10-02

Driven against the **published single-file executable**, not a debug build, and through
UI Automation rather than by clicking a computed point.

What the page showed on the real machine: the resolution read live from the registry as
`Extreme (1600 x 1200)`, `distance = 50 (meaning not established)`, `20 keyboard and 20
gamepad bindings, meanings not established`, and all three graphics toggles `On` **and
disabled**. The shim toggle was enabled and reported
`Windowed mode and extra resolutions are off. The game runs as the 2004 release did.`,
which is the correct answer for an install with no shim in it.

Four defects were found by running it and are fixed:

| Defect | Cause |
| --- | --- |
| Every normal install reported "no game" | `IsPlausible` checked the install *root* for the executable instead of the resolved `Game` subfolder |
| App died at startup, `0xE0434352` | An `ObservableCollection` was enumerated while its items were being replaced, which invalidates its own enumerator |
| Resolution dropdown rendered empty | The same rebuild replaced the selected instance, and a `ComboBox` holds the instance, not the value |
| `1600 x 1200` reported "larger than your display" on a 3200x2000 panel | A hardcoded `1920x1080` fallback for the display size |

The first was caught by a test before the app was ever launched, which is the argument for
testing the installer against a temporary folder rather than a real install.

### Harness note added to the traps list

An acceptance script that **silently swallowed a failed `Add-Type`** produced a run that
looked successful: it printed the UIA text dump, saved no screenshots, and reported nothing
wrong. The cause was one `Add-Type` compile referencing `System.Drawing` while the same
assembly was already loaded. Keep `ErrorActionPreference = 'Stop'` on acceptance runs, and
check that the expected files exist afterwards — a capture that writes nothing and says
nothing is indistinguishable from one that worked. that cost time and will cost it again

1. **`PrintWindow` returns a blank bitmap for this Avalonia/Skia window.** Only a
   real screen grab works, so the window must be on top — and it must be forced
   `HWND_TOPMOST`, because the host UI reclaims foreground as command output
   streams and a plain `SetForegroundWindow` loses the race.
2. **Set `PER_MONITOR_AWARE_V2` before any UI work.** Without it every Win32
   metric is virtualised and every screenshot is the whole 3200x2000 desktop
   downscaled to 1829x1143. Two false findings came from this and were retracted:
   a "DPI scaling defect" (the layout/client ratio is exactly 1.0000) and a
   "clipped status line" (my own crop cut the text off).
3. Write harness output to a **file, not stdout** — every stdout line costs a
   foreground steal.
4. `[regex]`/`-f` string formatting and `$pid` are PowerShell traps; `$pid` is
   read-only, and C# embedded via `Add-Type` has no `-f` operator.

## Fixes, applied after the run above

### D1 — fixed, and fixed so it cannot come back

The strip needed **619 px** against **635 px** of pane at the default window size, so it
wrapped; the margin was 16 px wide. Three changes, in `src/Gizmo86.Desktop/MainWindow.axaml`:

1. **The tab headers' padding is reduced** (`Padding="10,5,10,5"` on the inspector's
   `TabItem`s). That is what made them need 354 logical pixels; it is now **596 px**
   measured, saving 23.
2. **The window's default width is 1100 → 1160**, giving real headroom rather than a few
   pixels, and **`MinWidth` is 700 → 1040**.
3. **The inspector's `Border` carries `MinWidth="368"`**, which is the strip's 341 logical
   pixels plus its 8 px margin and 16 px padding. This is the part that matters: the
   splitters either side let a user drag the inspector narrower than any window width, so
   raising the window minimum alone would only have moved the threshold.

Measured after the change, on the published EXE:

| Case | Strip | Pane | Headroom | Result |
| --- | ---: | ---: | ---: | --- |
| Default window (1160) | 596 | 635 | **+39** | one row |
| Window at `MinWidth` (1040) | 596 | 614 | **+18** | one row |
| Inspector splitter dragged fully right | 596 | 614 | **+18** | one row |

**One approach was tried and had to be abandoned.** Replacing the tab panel so the strip
could scroll instead of wrap — `TabControl.ItemsPanel` set to a `ScrollViewer` — **throws
`InvalidCastException` out of `OnApplyTemplate` and the window never appears at all.**
Avalonia's `TabControl` casts the result of its `ItemsPanelTemplate` to its own
`TabItemPanel`, so no arbitrary panel can be substituted. That is recorded here because the
obvious fix is the one that does not work, and the stack trace names
`ItemsPanelTemplate.Build()` rather than anything about tab panels.

### D2 and D3 — not fixed, because they are not ours to fix

Both were attempted with the tree's items panel changed from virtualizing to a plain
`StackPanel`, and measured:

- **D2 stands.** `TreeViewItem` still exposes only Scroll, SelectionItem and ScrollItem.
  No `ExpandCollapsePattern` either way, so it is an Avalonia 12.1.3 automation limitation
  and not a consequence of virtualization.
- **D3 partly improved and then made worse overall.** 32 of 34 rows reported their own
  rectangle instead of 2 reporting the whole scroll content — but realizing every row cost
  **+237 MB and 8.6 s** when `Geb` (2,061 files) is expanded. Trading a 237 MB regression
  for two rows is not a fix, so the change was reverted and D3 stays.

Both are recorded as facts about the automation surface with the workarounds that do work —
verify a click with `SelectionItem.IsSelected`, address rows by keyboard — rather than as
defects claimed fixed.

## The search box now searches the whole install

It previously filtered **only the archive that was open**, and reported `N / M in this
archive`. It now searches every entry inside every archive plus every loose file, which is
what "including inside arc files" asks for. Measured on the installed game, published EXE,
**with no archive open**:

| Query | Result |
| --- | --- |
| `quickclaw` | **67 matches in 8 archives** |
| `harry_run` | **21 matches in 3 archives** |

The pane gained an **archive column**, shown only on search results so browsing one archive
does not repeat its name down 1,703 rows. Choosing an archive ends the search and returns to
that archive's own listing. Emptying the box does the same.

**One deliberate limit, pinned by a test:** a whole-install search matches the entry name,
the archive name and the category — all already in memory — but **not** the probed format
text. Matching that would mean probing all 16,322 entries on every keystroke. Inside a
single archive the format text still filters, which is the no-search-text path. A test
named `AWholeInstallSearchDoesNotMatchProbedFormatText` fails if that ever changes silently.

827 tests pass, up from 822.

## Still unverified after this run

Stated precisely so the next session does not inherit a false "accepted":

- **The search box is now verified** — see the fix section above; 67 matches across 8
  archives for `quickclaw`, measured with nothing open.
- **Desktop export is untested in the UI.** No `Export selected…`, `Export archive…` or
  `Export catalog…` was run to completion, and **no export destination picker was
  confirmed**. A scripted attempt opened the dialog (`Choose where to create a new export
  folder`) and closed it, but the target directory came out empty, so the dialog handling is
  unproven and nothing about export may be claimed. The roadmap's phrase "native export
  folder-picker completion" refers to *that* dialog, which is a different one from the game
  folder picker verified above — so that box stays open.
- **The greyscale Targa row order is still unresolved.** `damp.arc`/`fade.arc`
  previews were captured but not judged against an asymmetric in-game frame, so
  `docs/formats/arc.md`'s open question 6 stands.
- **Not observed at all:** the app on macOS or Linux.

## What this does not establish

Nothing here makes any asset type replaceable. This run exercised the read side
only: browsing, preview, metadata, hex, text and the inventory window. The
installed game was never run against a rebuilt archive, so the
`AGENTS.md` threshold — encode/decode parity plus a repeatable in-game check on a
disposable copy — is untouched.