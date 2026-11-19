# Runtime results — 2026-11-07

The following outcomes were reported by the user after the latest combined run. The exact executable/build hash was not included in the report, so these results are recorded as user observations without attributing them to a specific binary.

| Check | Result | State |
|---|---|---|
| Speedrun timer pause on focus loss | Timers pause. | 🟢 Accepted |
| CurrentLevel and player-position telemetry | Telemetry works. | 🟢 Accepted |
| Keyboard controls | Controls work. | 🟢 Accepted for keyboard gameplay controls; remapping/apply acceptance remains a separate scope. |
| Gamepad controls | No gamepad was connected for this run. | ⚪ Not tested |
| Custom message delivery and appearance | Message appears, but its styling is wrong. | 🟡 Delivery accepted; native presentation remains open |
| Final-item inventory wheel | Removing the last item does not hide the wheel. | 🔴 Reproduced |
| Stink Bomb default | User requests it disabled by default. Source already initializes the lookup override disabled; live startup behavior still needs acceptance. | 🔵 Implemented, needs acceptance |

## Follow-up

The latest user run still showed the inventory HUD wheel after final removal. The previous combined candidate at `artifacts/candidate-builds/one-run-observed-delta-statistics-20261107/Desktop/Gizmo86.exe` was not run after its build. A follow-up candidate adds validated render guards for both the persistent inventory mapping and selector-menu renderer, in addition to the cached `HudInventory` replay guard. Those guards remain unverified in gameplay. The current Desktop/CLI package is rebuilt at [one-run-finish-first-20261107](../artifacts/candidate-builds/one-run-finish-first-20261107/README.md); no live test was run for it.

## App-only Randomizer review — 2026-11-07

On candidate one-run-finish-first-20261107, Randomize seed generated G86-DB704D280E7BD94B. Re-generating the preview with the same seed/profile produced the same 62-entry candidate ordering. The profile selectors displayed Modded and No Items, and the regenerated preview reflected modded · no-items. It explicitly reported 62 named candidates, 0 runtime-eligible routes, all rows unverified, and no gameplay rules applied. This verifies the visible preview workflow only; level loading and item randomization remain unimplemented/unverified. Gizmo was closed after the app-only review; Pitfall was not launched.

## Additional app-only review — 2026-11-07

- Game → Statistics rendered its documented event summary. With Pitfall disconnected, the session correctly showed zero sampled observations; the CSV button was visible but not activated, and no populated event export was checked.
- Memory → Developer Tools rendered a read-only disconnected state, showed the configured Pitfall executable and its on-disk hash, and indicated Memory Watch was off. No live telemetry sample was available.
- Files → Credits & Sources showed readable attribution/source cards. Clicking Open DaveUltra/ptle launched the GitHub repository and Gizmo reported Opened github.com. The candidate was closed after review; Pitfall was not launched.


## PS2 ARC book-card preview and export — app-only review (2026-11-07)

On candidate `one-run-finish-first-20261107`, Gizmo scanned the user-provided PS2 `DATA` folder (16,326 catalog entries), filtered `MODELS.ARC` to `book_card_model` and `Book_Card_BG_Plane`, and filtered `TEXTURES.ARC` for `card`/`book`/`pitfall`/`save` names.

- `book_card_model` preview loaded: 51 vertices, 37 triangles, 5 geometry parts, 5 linked base-texture parts; a `book_card` rig with 13 joints matched. The app exposed `book_card_card_idle_main`, `book_card_card_pullout`, and `book_card_card_putback`; the idle clip decoded and played in the preview.
- `Book_Card_BG_Plane` selected as a model entry but its viewport rendered blank despite the inspector reporting one linked texture; 21 vertices and 17 triangles.
- The standalone `book_card` TXFL preview is a worn brown/gray 128×128 surface with no visible Pitfall wordmark. `book_card_cinema` is a 64×64 text-heavy page texture. A separate logo decal was not identified in the filtered results.
- Export selected produced original model bytes, `book_card_model.fbx`, and `tex_00000000_book_card.png`. Gizmo reported 1 decoded conversion unavailable while preserving the original bytes. Files are under `artifacts/candidate-builds/one-run-finish-first-20261107/app-only-review/ps2-book-card/Gizmo86-export-20261107-064505-a2e60e/`.

**State:** ARC browsing, model/texture preview routing, animation association/playback, and original/FBX/PNG-sidecar output are app-only verified on this candidate. The desired logo-bearing cover appearance is not verified; during this candidate's inspection the book model opened edge-on, and the background-plane preview was blank. Source now sets a clearer initial angle for `book_book`; a build with that change still needs an app-only view check. Do not mark the whole PS2 icon task accepted from this review. No Pitfall process was launched.

## Statistics empty-state clarity — source update (2026-11-07)

The Statistics page now labels the captured count as sampled observations and reports that counters are unknown when no event observations exist. Idol-balance and health summaries now say “no samples yet” when their respective event kinds have not been observed, instead of presenting unobserved values as zero. This change is included in revision 2 of the candidate below. It has not been visually re-reviewed in the rebuilt app, and no gameplay behavior or test result is inferred.
## Finish-first candidate revision 2 — 2026-11-07

Built a separate package at artifacts/candidate-builds/one-run-finish-first-20261107-r2/. Launch Desktop/Gizmo86.exe; optional CLI is at CLI/Gizmo86.Cli.exe. This revision preserves the earlier candidate and republished the current Desktop source with the Statistics empty-state wording. The existing x86 D3D9 helper and other candidate files were carried forward.

Build only: Desktop dotnet publish succeeded. Automated tests were not run, and Pitfall was not launched. The candidate manifest records the package hashes and build command. Previous app-only/runtime observations apply only to the binary/run named in their respective report sections.
## Offline PS2 handbook model identification — 2026-11-07

A read-only scan of the user's PS2 DATA archives found distinct model/texture candidates: MODELS.ARC/book_book_model (13,660 bytes) is associated with the book2 atlas; MODELS.ARC/book_card_model is a separate 1,263-byte entry associated with the plain book_card texture. A selected export of book_book_model produced the original model bytes, an FBX, and the linked PNG sidecar under artifacts/research/ps2-book-model-export-20261107/.

This is archive identification/export evidence only. The assembled book_book_model preview has not been visually checked for the Pitfall wordmark, and the relationship of either model to the memory-card icon shown in the reference is not proven. No source game archives were modified.

## Inventory-wheel trace candidate — 2026-11-07

Prepared artifacts/candidate-builds/one-run-inventory-wheel-trace-20261107/. The Desktop/CLI executables are carried forward unchanged from revision 2; the packaged x86 D3D9 helper was rebuilt with InventoryWheelTrace. The bounded trace samples EUIHudInventoryMapping and EUIInventoryMenu, records the verified-empty result across all nine ownership entries, and suppresses those render calls only when inventory is confirmed empty. Unknown state fails open, and selector input/open state is not modified.

The helper build script verified the DLL machine type as i386 (0x014C) and confirmed the required Direct3D exports. No automated tests were run and Pitfall was not launched. This is diagnostic packaging, not proof of a fix. The next runtime report should distinguish the persistent HUD from an already-open item selector and include gizmo86-d3d9.log from the selected game folder.
## Speedrun frame display source audit — 2026-11-07

Source inspection confirms that while either speedrun timer is enabled, GameSettingsViewModel polls the helper's successful D3D Present total on a 4 ms dispatcher cadence. It derives the in-second frame value from observed Present deltas and raises the timer text properties when the value changes; SpeedrunLevelSplit formats the suffix as (N frames). This is source-level evidence only. The latest runtime report accepted timer pause/resume, but did not separately confirm the live frame number changing on each observed game-frame increment.
## Exact PS2 save-icon source confirmed — 2026-11-07

The user's PS2 USA BINARIES.ARC contains memory card icon_ps2.ICN (43,624 bytes, SHA-256 F1BE6DE647975C1AE1349644DD81DF3DFE030A34FFBB8ABA6FD4FB4C9F76971C). It is byte-identical to the earlier PC-derived ICN. The local expected reference is a brown, logo-bearing cover. A later high-bit-as-red decode rendered blue; a source-level render reproduced the blue before the UI bitmap stage. The local brown-cover mapping has since been restored, and a source-level render from the new candidate core is brown; app visual acceptance is pending. The closed save icon is distinct from the open MODELS.ARC book_book_model and small book_card_model. Exact source entries, sizes, hashes, and extraction folder are recorded in artifacts/research/ps2-archive-book-confirmation-20261107/README.md.

The user has confirmed PS2 model/texture previews generally work. This advances general ARC readability/preview from untested to user-confirmed. The exact PS2 ICN channel-order regression is source-corrected and included in candidate `ps2-icon-brown-cover-20261107`; its app-only visual acceptance remains pending. The open-handbook model remains a separate asset. No gameplay test is required.

## Finish-priority candidate — 2026-11-07

Built artifacts/candidate-builds/one-run-finish-priority-20261107/ from a fresh self-contained Desktop/CLI publish, carrying forward the bounded x86 empty-inventory render guard. The source-only book_book preferred camera angle is included. Desktop executable SHA-256: F8FC5634788B91A37AD26E09D4B02AD4B45F97AA20EC1DD0454E6E805B728112; helper SHA-256: D9970DC85AAF5EFDAC75ACFDBC3DEA902ADFE149AEF0C4E929FE1C3BB197A309. Full file hashes are in the package manifest.

No automated tests were run and neither Gizmo nor Pitfall was launched for this candidate. Treat all app/game behavior as pending on this exact build. The book preview angle needs an app-only look; the inventory guard and Stink Bomb default need gameplay checks. No game archives were modified.