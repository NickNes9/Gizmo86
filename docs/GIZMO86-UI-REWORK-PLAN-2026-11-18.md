# Gizmo86 desktop UI rework plan

**Date:** 2026-11-18  
**Scope:** Planning pass. The current app is available for testing; implementation begins with the shell and Overview.

## Design direction

Build a compact Windows utility with a stable grid, readable labels, and a large working area. UI UX Pro Max's desktop guidance supports visible keyboard focus, consistent alignment, accessible contrast, and a collapsible master/detail layout. The generator's marketing page structure does not fit this product. Use its grid and accessibility guidance with Gizmo86's established dark game palette: restrained stone accents, quiet surfaces, one clear accent, and the existing EXE icon and **Gizmo86** wordmark. Use the game typography for identity accents only; keep labels and numbers easy to read.

**Shell:** Keep **Game / Settings / Files / Memory** in a single top row. Give each workspace one compact local navigation strip or rail. Show one page heading when it adds context. Remove duplicate subtitles, full width frames around entire pages, and explanatory text that repeats visible controls. Put the action and its status on the same row. Use short labels and expandable details for diagnostics. Keep launch and connection state easy to find without repeating it across pages.

**Framework decision:** Separate the shell, page layout, and view models before changing frameworks. Prototype the exact same Overview layout in a stripped down custom Avalonia shell. Compare with a small WPF prototype if the shell, native integration, or model viewport still has a concrete limitation. Choose based on the actual layout, keyboard and DPI behavior, rendering cost, and packaging impact. No new application framework is assumed.

## Screen plan

| Area | Work |
| --- | --- |
| **Game → Overview** | One labeled **System usage** field for CPU, GPU and RAM, with stale/unavailable states. Keep current level, Harry XYZ, idol count, global runtime. Add health and canteen values and compact meters. Remove Current Model, Game Speed and Frame Stall Diagnostic from this page. Put stall details under diagnostics. |
| **Game → Randomizer** | Keep Harry's Randomizer as it is for now. Adopt the new shell only. |
| **Game → Cheats** | Put compact health, canteen and idol controls together. Cluster live inventory and abilities into aligned rows; controls share a width and buttons remain beside their item or action. In the inventory picker, retain the game icons and diamond arrangement where they help. Shorten copy to a label and a status; move advanced explanation behind Details. |
| **Cheats → Player** | Show character, speed and object gravity together. Apply character changes on selection once Pitfall is ready, show Applying/Active/Unavailable, and keep the existing restart fallback if it cannot apply live. Remove the duplicate player-motion speed control while keeping the working game speed control. Keep gravity labeled **Object gravity** and experimental until a repeatable valid prop confirms an effect. No claim that it affects Harry. |
| **Cheats → Messages and Extras** | Keep the accepted native style custom message with its existing send/clear behavior. Put Bottomless Canteen, Hyperpunch, Pitfall 1 and Pitfall 2 in a compact Extras section. |
| **Game → Speedrun** | Keep the working timings and exports. Align controls, per-level visits and personal bests using the shared page styles. |
| **Game → Statistics** | Add a session summary with count, data source, and availability for each counter. Start with sustained health changes and verified state-entry candidates for jump and attack. Show last-run totals on detach and a fresh run on attach. No unexplained zero for an unsupported statistic. |
| **Game → Ghost** | Move Recorded Run out of Developer Tools to a dedicated page. Show Record, Stop, Save, Load, playback/seek controls, and a large route preview. First prove replay of recorded XYZ, time and level in Gizmo. An in-game ghost is a later feature, with non-collision and level transition behavior verified before use. |
| **Settings → Install** | Make Game Install the first settings page, with path, browse, selected edition, launch readiness, and a concise error or repair action. |
| **Settings → Graphics** | Combine Display, Graphics and Video. Group Display & Window (resolution and window mode), Rendering (FOV and quality), Video (fit and startup), Frame pacing (FPS/cap/VSync and stall details), and Debug (the four live switches). Include the old Game Memory launch/compatibility controls in a collapsed Graphics → Advanced group, with a plain description of what they do. Keep the existing Options content and behavior. |
| **Settings → Controls** | Compact two-column Keyboard / Gamepad layouts in the established action order. Limit row width, align labels and key/button chips, and keep capture, conflicts and apply status adjacent. On narrower windows, stack groups without stretching the binding controls. Verify only interactions changed by the rework. |
| **Files → Assets** | Give the viewport most of the workspace. Slim or collapse the archive and asset pane; remove Quick Browse. Put Preview / Metadata / Hex / Text in one compact mode switch. Move textured/shaded/wireframe, lighting, fit, helpers and other view controls into a small viewport toolbar and overflow. Keep fit accessible with keyboard and mouse. Make asset details optional and avoid fixed-height blocks that shrink the viewport. |
| **Files → Export** | One visible **Export…** button. The dialog handles scope (selected, archive or catalog), format and destination using the existing converters. Preselect the current asset scope, show how many files the action will export, and keep uncommon options in Advanced. |
| **Files → Game functions** | Retain the reference data and remove its top-level page from the daily workflow. Move it into Atlases or Developer Tools. Trace candidate actions to an actual script, dataset, or existing Gizmo read/command; expose a function as actionable only when its inputs, support and effects are established. Record unresolved entries as references. |
| **Files → Credits & Sources** | Keep the source ledger and attribution. Add **NickNes9** with a direct [GitHub profile](https://github.com/NickNes9) link, based on this checkout's GitHub repository owner. Preserve the existing contributor links. |
| **Memory → Watch** | Keep Memory Watch. Align address/value/type fields, consolidate actions, and use one compact real-time / snapshots switch. Keep advanced scanner and comparison details out of the main reading pane. |
| **Memory → Developer Tools** | Rework into readable sections with a short status line, primary action, and expandable raw diagnostics. Move Recorded Run into Ghost. |
| **Memory → Atlases** | Give the PC Script Atlas and related atlases one searchable page with a list/detail layout. Link from Files entries and Developer Tools where useful; avoid a third row of tabs. |

## Live functionality gates

- **Health/canteen auto refresh:** Reuse the existing live telemetry and read through a shared snapshot. Start with roughly 500 ms for resource displays if an extra read is required; slow or stop it when detached. Keep dirty edits and writes isolated from incoming readings. Do not add another high-rate process scan. Verify live values, a pending edit, detach/reattach and overhead before making this the default. This does not fix the outstanding in-game max-health HUD redraw by itself.
- **Statistics:** Correlate the native player state samples with real actions and a recorded baseline. Count entry into a verified jump or attack state, not every sample that remains in it, and label these as observed actions until verified. Track sustained health loss/restoration where current HP and maximum are stable; exclude resets and Gizmo edits. Distinguish a punch attempt from a landed hit. Hits, confirmed deaths, and kills need verified event signals or attributable entity transitions; leave them unavailable until supported. Sampling can miss short events, so record sample freshness and support tier.
- **Character selection:** Apply the latest selection only. Ignore stale application results, avoid concurrent model replacements, distinguish pending/confirmed/fallback, and never report a model as active until it is read back.
- **Graphics and resources:** Keep the accepted 60 FPS profile as the comparison point if this work changes polling or game-side behavior. Do not claim a gravity, statistics, or HUD fix based on the reorganized UI.

## Build order and acceptance

1. **Shell + Game Overview.** Establish shared type scale, spacing, focus, form rows, status styling and page widths. Build Overview first and compare two desktop sizes at 100% and 125% scaling.
2. **Cheats, Settings and Controls.** Move and simplify controls, then add shared resource refresh and live character selection. Use the existing messages and timer features unchanged.
3. **Files workspace.** Prioritize viewport and single Export flow. Measure visible preview area before/after at the same window size with the same model. Target **4–5×** current visible area in the default layout; use an explicit maximize option where the available window geometry limits that. Ensure metadata, hex and text each use the same full workspace.
4. **Memory, Credits, Ghost and Atlases.** Rehome existing features, verify links and layout, then build out Ghost replay separately.
5. **Statistics and engine follow-ups.** Implement only supported counters and investigate event gaps. Keep the Shaman purchase comparison and object-gravity test as distinct game verification work.
6. **One candidate build.** Include a short checklist limited to new or meaningfully changed behavior. Review keyboard operation, readable text and focus, clipping at smaller sizes/high DPI, and before/after preview area. Carry forward previously accepted functionality; don't ask the user to replay accepted checks just because a page moved.

Start the first slice in the current desktop project; current shell and navigation are in `src/Gizmo86.Desktop/MainWindow.axaml`. At the end of each slice, record the exact pages changed and what can be reviewed visually without starting Pitfall.

**Design reference:** [UI UX Pro Max](https://github.com/nextlevelbuilder/ui-ux-pro-max-skill). Its local Avalonia guidance was consulted for navigation and compact master/detail layout. The app plan above takes precedence over generic generated examples.

## Framework decision and first slice

User chose to replace Avalonia. Gizmo86.Next uses a custom Windows Forms shell with the current framework-independent PC readers shared from source. Texture-free dark surfaces, top workflow navigation, left page navigation, and one main work area. The first preview implements Overview and Install; Files and Memory are placeholders. The next migration slices are Cheats and Settings, Files, then Memory, Ghost and Atlases. The existing app remains the runnable full feature build while those pages are ported. Connected time in the preview is session-only; persistent speedrun timer support is part of the Game migration.

### Navigation and progression preview

The Windows shell now sizes its navigation from the full label text at the current DPI. The header grows to fit the button height; the window minimum width protects the header, and the sidebar can scroll as pages are added. Inventory and Player abilities now have their own compact, read-only pages under Game. They can read the selected running PC installation on entry or on demand. Writes and the game-themed inventory picker are still to be migrated. Windows UI inspection found all top and current Game entries; high-DPI and minimum-size visual validation remains open.

### Unified refresh and desktop migration

The new shell has one Refresh action. It reads player telemetry, health/canteen, inventory and abilities for the selected running install and caches them across pages; Overview's automatic sample stays limited to its own data. Developer Tools also uses Refresh to request the level entity index while that page is open. The cache clears on detach or installation change.

The Files page now has an archive and name filter, a large model/texture preview with Preview/Metadata/Hex/Text and model view mode selection, and one export dialog for selected asset, current archive, or entire catalog. Credits & Sources has the project owner's GitHub link. Settings now includes the four live debug switches using the existing game helper and a keyboard binding editor that uses the existing registry validation and rollback. Gamepad bindings are displayed but cannot yet be changed here.

Built Windows preview: artifacts/candidate-builds/ui-next-20261118-r5/Gizmo86.Next.exe. The new pages compiled. Interactive and live checks on these changes have not been run. Still to migrate: managed launch and the rest of Graphics settings, live inventory/ability editing and other Cheats, Gamepad capture, Randomizer, Speedrun, Statistics, Ghost, other asset previews and detailed Memory/Atlases. Keep the existing app available for these workflows until their replacement works.

### Windows migration candidate r15

The consolidated Windows candidate is `artifacts/candidate-builds/ui-next-20261118-r15/Gizmo86.Next.exe`. Keep the display helper and other files beside the executable. This shell uses Windows Forms and the shared Gizmo86 core.

- Game includes live Overview, resource and inventory edits, player abilities and character selection, seeded randomizer previews and manifests, speedrun visits and CSV, sampled statistics and route recording/playback.
- Settings includes managed Pitfall launch, display and video choices, live debug controls, keyboard and gamepad binding capture, and the reversible 4 GB option under Graphics Advanced. The four live debug controls use the packaged helper. Compatibility backups are keyed to the selected installation.
- Files includes the larger model viewport, a collapsible browser, orbit, pan, zoom, fit, lighting, helper and bounds controls, the unified export dialog, an indented skeleton hierarchy and compatible single-clip playback, and previews for textures, fonts, structured data, PCM and bounded Bink media. Bink and compressed audio previews use local FFmpeg.
- Memory includes read-only live scans and snapshots, symbol import, player state, the level entity index, and searchable curated and complete PC function tables.
- Speedrun and last-session observation data use a separate local store for the redesigned app. This candidate does not migrate timing history from the old portable app.

Release publication and the smoke pass completed on Windows. All 16 pages could be constructed at 1100 by 690 and 740 by 480 without clipping the workflow or sidebar labels. The renderer loaded the installed Pitfall font and plaque and rendered a sample image. The rig viewer also opened the installed `scene_59_1_dynamite_harry` model, showed its five-bone tree and decoded its matching animation. These checks do not cover launching Pitfall, overlay compositing, controller hardware, media playback or live gameplay writes.

Pending parity includes layered preview and advanced retarget controls, asset preview coverage outside the PC catalog, advanced Memory Watch features, and validated combat and death event signals. In-game max-health redraw and final-item wheel visibility remain engine-side issues. Statistics labels sampled observations separately from confirmed combat outcomes. Ghost playback remains within Gizmo.

Track candidate acceptance and remaining parity in [G86-111](https://nicknes.atlassian.net/browse/G86-111).

#### Changed behavior to check in one session

Launch the r15 executable above. Earlier accepted behaviors only need another check when their new entry point changes.

- [ ] At a compact window size, use the workspace and page navigation, collapse the asset browser, and change a model's preview settings. Open Rig and Animation, expand the hierarchy, and load and scrub one compatible clip. Notes:
- [ ] In Controls, capture one spare keyboard binding and, if connected, one controller axis and one button. Check duplicate feedback and Apply Controls. Notes:
- [ ] From the new shell, apply display settings and use Launch Pitfall. Confirm the app shows the action result. Notes:
- [ ] With gameplay loaded, use the unified Refresh and send one tutorial hint. Check the hint artwork, click-through and input clearing. Notes:
- [ ] Record a short route, then stop, scrub, save and reload it in Ghost. Notes:
- [ ] Open Statistics after taking damage, and confirm that the observation and CSV agree. Notes:
- [ ] Check the new Speedrun page opens the current visit and exports its table, then detach and confirm the page retains the run. Notes:
- [ ] With FFmpeg available, preview a PCM sample and one Bink clip with the new transport. Notes:
