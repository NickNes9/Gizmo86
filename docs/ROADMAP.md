# Gizmo 86 — Pitfall PC modding roadmap

**Status:** Implementation started. This roadmap tracks the staged work; completed features are listed in the project README. Gizmo 86 mod packages use the `.TNT` extension.
**Scope:** The Windows PC *game edition* installed at `D:\Games\Pitfall - TLE`, managed by a desktop app targeting Windows, macOS, and Linux. Console editions are outside this plan.
**Source research:** [README.md](README.md) in the same research folder; community references: [Helco/Pitfall](https://github.com/Helco/Pitfall), [DaveUltra/ptle](https://github.com/DaveUltra/ptle), [Avasam/ptle-tools](https://github.com/Avasam/ptle-tools).

## 1. Product goal

Build a cross-platform desktop app that lets the user inspect the PC game's archives, preview and export assets, bring back assets edited in external software, assemble reversible mods, and launch the game where a tested platform adapter supports it. The app is an asset manager and mod installer, not a 3D editor. Blender, an image editor, and an audio editor remain the places to create or edit content.

The first useful release must complete one entire loop: **browse a texture → preview and export it → import an edited version → validate it → build a mod → apply it to a disposable game copy → see the change in-game → disable the mod and restore the original**. The editor itself must ship working Windows, macOS, and Linux desktop builds in this first release. The visible in-game proof uses Windows; running the Windows game on macOS/Linux is outside that acceptance requirement. This is more important than broad preview coverage early on.

Later releases expand to an explorer for all archive categories, model and animation previews, Blender interchange, sound replacement, scripts, levels, playable-character changes, and modern display/runtime controls. Each category gets honest capability labels; showing raw bytes or exporting an opaque file does not mean it can be edited and reimported.

## 2. Verified starting point and constraints

- The installed game has 20 `.arc` files under `Game\data`, `index.ind`, and `Dee`, `Geb`, and `smo` directories. The loose `PC\textures` tree in the PITFALL collection matches every one of the 1,703 entries extracted from the installed `textures.arc` by name, size, and SHA-256. `fonts.arc` extraction also matches the loose files.
- A local converter turned one `TXFL` texture into a DDS and a visually valid PNG. Texture **encoding back to TXFL** is now verified for DXT1: all four PC `TXFL` formats decode, all 1,703 `TXFL` files in the loose `PC\textures` tree decode, and DXT1 encode/decode holds round-trip stability, header identity, and pixel parity against the reference converter's own PNG (worst per-channel delta of 1). See [formats/txfl.md](formats/txfl.md). **Replacement remains unproven** pending the repeatable in-game check on a disposable copy; there is also no BytePalette, DXT3, or RGBA32 encoder yet.
- The local ARC tool extracts files, but a no-change `fonts.arc` rebuild was invalid and could not be extracted. Fixing archive writing is a prerequisite for file replacement.
- The `.TNT` mod package format, its manifest schema, a deterministic build and a strict validating reader are implemented and tested, and every rejection is named rather than reported as a generic failure. **Nothing installs a package**: there is no installer, no archive rebuild and no filesystem transaction, and no asset type is replaceable, which still needs the repeatable in-game check on a disposable copy. Building a package does not apply it, and the game is not known to read `.TNT`. See [formats/tnt.md](formats/tnt.md).
- The `q` Blender import scripts create meshes and UVs with heuristics; they do not link textures and have not been validated for reliable round trips. Model and animation encoding is unproven.
- Engine scripts are binary. There is no verified source-level edit/rebuild path. Executable patches, graphics wrappers, higher frame rates, and game loading of modified archives are unverified.

**Rule for the app:** separate `readable`, `previewable`, `exportable`, `importable`, and `installable` capabilities. Expose a capability only after a test demonstrates it on this PC build.

## 3. Recommended build approach

Use a small, testable **C#/.NET 10 LTS core plus Avalonia desktop UI**. The repository targets `net10.0` (SDK 10.0.401, pinned in `global.json`) and the codebase is already developed and tested on it. [Avalonia targets Windows, macOS, and Linux](https://docs.avaloniaui.net/docs/supported-platforms), whereas [WPF is Windows-only](https://learn.microsoft.com/en-us/dotnet/desktop/wpf/overview/). [.NET 10 is the current LTS line](https://dotnet.microsoft.com/en-us/platform/support/policy). Keep archive parsers, converters, package logic, and validation independent of Avalonia and OS-specific APIs. A command-line harness should exercise the same core functions before GUI wiring. The initial UI needs a file tree/list, image preview, export, replacement selection, mod build/apply, and status/errors; choose the 3D rendering component only when model decoding is sound.

Other viable approaches are Python plus Qt (quick UI and parsing experiments, more packaging/runtime dependencies) or a browser UI with a local service (flexible 3D presentation, more moving parts for filesystem and game-launch operations). The C# desktop route is preferred for reuse of the available format research. Keep Avalonia at the UI boundary so it does not determine the archive format design.

**Platform boundary:** the asset codecs, catalog, mod package, and archive verification must run on all three desktop systems using ordinary file paths supplied by the user. Put game discovery, backups/atomic file replacement, graphics wrappers, executable patches, and launch commands behind platform adapters. Do not assume the Windows install path exists on macOS/Linux, use case-insensitive path comparisons only for game asset identity where proven, and account for different path separators and file permissions. Build packages on all three systems with the same manifest and asset hashes.

The first **in-game** acceptance test uses the known Windows installation. The Windows, macOS, and Linux builds must all open the app, browse a selected PC game directory or archive copy, preview/export a texture, import a replacement, build the same mod package, and complete a reversible file transaction on a disposable directory. Running the Windows game through a compatibility layer such as Wine or Proton is a separate optional experiment; the app must label game-launch support by tested platform and never imply native game support. Release a platform build only after its UI, archive operations, package output, and rollback are exercised on that OS.

Keep these modules separate:

| Module | Responsibility |
| --- | --- |
| Install scanner | Find a chosen game directory; fingerprint the executable, `index.ind`, and relevant archives; report variant and integrity. |
| Archive reader/writer | List and extract entries, rebuild archives, update any required index, verify output. No UI or game launch logic. |
| Format codecs | Decode/encode each asset family, with explicit supported variants and validation. |
| Asset catalog | Stable identity as category + exact game filename; relationships, search metadata, capability status, hashes. |
| Preview/export service | Images, audio, geometry/animation when supported; raw export for opaque files. |
| Mod project/package | Track intended replacements and checksums; produce deterministic app-defined packages. |
| Installer/profile manager | Resolve mod order, stage output, back up changed game files, apply/disable/rollback, record state. |
| Runtime settings/launcher | Inspect available settings; manage tested wrapper/config/executable patches by game version and host OS; launch and collect diagnostics through a platform adapter. |

The GUI calls the same core operations used by tests and the command-line harness. Parsers must have bounded reads and reject malformed offsets/sizes rather than guess. Preserve exact names and case; never add extensions to the underlying game files.

## 4. Mod package contract

The app can produce an app-defined `.TNT` package (a ZIP container with manifest and replacement payloads). **The game itself is not known to read this format.** The app reads the package, checks the target game version and original hashes, builds replacement archives or another proven overlay, and applies the result to a separate game copy or managed installation. It can later support multiple mods with ordered conflict resolution.

The manifest should contain: package schema version; title/author/version; supported game fingerprint(s); each asset's category and exact name; original SHA-256; replacement SHA-256, length, and format metadata; dependencies; optional runtime settings; and an explicit conflict list. Store changed assets and metadata, not unmodified copyrighted game archives. Reject path traversal, duplicate entries, and mismatched hashes.

**Safe install transaction:** validate all inputs → build outputs in staging → independently re-extract and compare every changed and unchanged entry → make/restorable backups or use a disposable copy → replace files atomically where possible → record installed state. On failure, restore the previous state. Disabling a mod restores the previously active asset set. Never silently patch the user's only executable or archives. A profile identifies the exact game directory and its baseline hashes.

If archive rebuilding remains unreliable, research whether the PC game supports loose-file overrides or a controlled loader. Treat either as a separately proven strategy. Do not ship a package that merely looks correct but cannot be loaded and undone.

## 5. Milestones and acceptance gates

### M0 — Baseline and reproducible format research

1. Fingerprint the installed EXE, `index.ind`, and all archives; record archive entry counts, hashes, and format variants. Map the installed copy to the loose extracted tree without assuming every tree is identical.
2. Inspect and document ARC directory/footer, offsets, alignment, endianness, names, timestamps/checksums, and `index.ind` dependencies. Use clean fixtures from the installed game; keep the live install read-only.
3. Fix or replace the ARC writer. Test no-change round trips for a tiny archive (`fonts.arc`), then `textures.arc`, then at least one other category. Re-extract rebuilt archives independently and compare every entry byte-for-byte. Determine whether `index.ind` changes are required. Run the core round-trip fixtures on Windows, macOS, and Linux when those runners are available.
4. Establish a disposable game copy and a reliable launch check (process start, visible game screen, target texture loaded). Note save-file location and isolate test saves if needed.

**Gate:** clean archives can be rebuilt and re-extracted with identical entries, and the copied game launches. If the game rejects a rebuilt no-change archive, investigate metadata/index requirements before any replacement work.

### M1 — One working texture mod (first app release)

1. Build a texture catalog from `textures.arc`: exact names, dimensions, pixel format, mip levels, palette/alpha details, and thumbnails. Support one verified `TXFL` variant first; mark others unsupported until tested.
2. Decode to an editable standard format. Encode a replacement back to the exact game format; initially require original dimensions and pixel format. Preserve or regenerate mipmaps only after visual and binary validation.
3. Implement minimal desktop flow: choose game copy; browse/search textures; preview; export PNG/DDS and raw source; import replacement; show constraints and before/after preview; build `.TNT`; apply/disable; show log and restore status.
4. Choose a conspicuous, low-risk texture in the game, make a small reversible visual change, verify it in-game, disable the mod, and verify the original appearance returns. Keep a baseline hash manifest.
5. Build and test the same M1 editor flow on Windows, macOS, and Linux. On macOS/Linux, use a copied PC game data directory for package/apply/disable tests; launching the game is not required.

**Gate:** one texture replacement works repeatedly on a disposable PC install and is seen in-game on Windows, with no unrelated asset differences and successful rollback. The editor's browse/export/import/package/apply/disable flow passes on Windows, macOS, and Linux. Package validation rejects a wrong game build or malformed image.

### M2 — Rich browser and complete read/export coverage

1. Index every installed archive category and provide category tree, search/filter, size/hash/format details, raw hex/structured metadata where useful, and bulk raw export. Add provenance: source archive, asset name, and export conversion version.
2. Provide decoded previews/exporters by format: textures first; audio sample playback and WAV export when decoded; models, levels, animation, shaders/particle data, fonts, and scripts as their structures become known. Unknown entries still list and export raw bytes with an explicit `unknown` status.
3. Add relationship views only when proven: model ↔ material/texture, skeleton ↔ animation, sound definition ↔ sample, level ↔ referenced objects/scripts. Do not infer a link solely from similar names.
4. Keep the UI responsive for large archives such as `datasets.arc`: lazy entry loading, thumbnail cache keyed by source hash, cancellation, and progress. Export collisions must be resolved by archive/category path, with a manifest.

**Gate:** every archive entry is discoverable and raw-exportable; each claimed decoded preview is visually or acoustically checked against a known reference. Large archive browsing remains usable without loading all payloads into memory.

### M3 — Models, materials, Blender, and animations

1. Decode simple static models structurally: mesh groups, positions, normals, UV seams, indices/topology, transforms, material IDs, and texture references. Compare the data with the existing `q` importers and test representative files.
2. Export a standard interchange file (prefer glTF 2.0 if it preserves the game's required data) with textures and metadata; test in Blender. Add a Blender helper only if necessary. Establish how edits return: supported mesh/material constraints, coordinate conversion, vertex ordering, material references, and validation.
3. Decode character skeletons, weights, bind poses, and animation tracks. Preview an animation on the correct rig with timing, looping, and event markers. Export to Blender-compatible format and test round trip before enabling animation replacement.
4. Add replacement capabilities separately for static models, skinned models, and animations. A view/export path does not imply a valid importer. Test one change in-game per class, then expand coverage.

**Gate:** exported assets look correct in Blender, imported edits survive encode/decode checks, and at least one changed model or animation runs in-game without geometry, UV, rig, or timing corruption. Unsupported model variants remain read-only.

### M4 — Audio, effects, and gameplay data

1. Map `sounds` definitions to `samples`/`Geb` audio and `audiostr`/`Dee` streams. Preview and export decoded audio; constrain imports to proven codec, rate, channel, and duration requirements. Test one sound replacement in-game.
2. Parse shaders, particles, character definitions, quick data, datasets, and level objects into structured views as format research allows. Export raw and decoded representations; allow replacement only for fields with a verified writer and game test.
3. For scripts, distinguish actual text from binary bytecode. Offer a disassembly/decompiled preview with offsets and unknown instructions clearly marked. Enable in-app text editing only for genuine text or after an assembler/compiler round trip has been proven. Maintain references and checksums.
4. Test one small level or gameplay-data change on a disposable copy. New levels and playable-character swaps are separate advanced goals: determine level registration, transitions, collision/nav data, spawn rules, animation/rig compatibility, and script bindings before planning a creator-facing UI.

**Gate:** each exposed replacement type has encode/decode parity, reference validation, and one repeatable in-game test. Script edits and entirely new levels stay experimental until those gates pass.

### M5 — Modern PC settings and executable compatibility

1. Fingerprint the installed `PITFALL The Lost Expedition.exe` and test a baseline launch on a modern Windows system. Record actual resolution, aspect ratio, frame pacing, input, graphics API, and configuration locations. Establish reproducible screenshots/frame-time measurements.
2. Classify requested controls: existing game setting, external graphics wrapper/driver setting, launch parameter, or executable patch. Start with resolution/window mode/aspect ratio; then anti-aliasing, filtering/effects, and frame-rate controls. Expose a setting only after a visible or measurable result.
3. Store each compatibility profile separately from asset mods. Version-specific executable patches require expected-byte checks, an exact EXE hash, a reversible backup, and an automated restore check. Do not include patched copyrighted executables in mod packages.
4. Test frame-rate changes against movement speed, physics, cutscenes, animations, camera, and save/load. If timing breaks above a limit, expose the tested cap and explain it rather than promising uncapped play.
5. Integrate a Windows launcher that applies the selected tested profile, starts the game, and reports failures without modifying the baseline unexpectedly. Add Linux/macOS compatibility-layer adapters only after an actual game launch and rollback test on those systems. Keep wrapper and patch paths platform-specific.

**Gate:** every offered setting has a reproducible test on the supported game build; switching a profile off restores baseline behavior. Runtime settings cannot make an unrelated asset mod unremovable.

### M6 — Multiple mods and release quality

Add mod lists, enable/disable, ordering, conflict detection at asset identity level, dependency checks, profile export/import, deterministic build output, update handling, diagnostics, and backup verification. Package Windows, macOS, and Linux desktop builds only after clean-machine tests on each platform. Document supported PC build hashes, platform capability differences, format coverage, known failures, authoring examples, and recovery steps.

**Gate:** two mods touching different assets coexist; two touching the same asset trigger an explicit resolution; removing either produces the expected remaining state; a failed install restores the pre-install game files.

## 6. Implementation work packages for smaller-model execution

Each ticket should have one module, a small set of fixtures, and a measurable output. Complete and review one before starting the next. Suggested sequence:

1. **Baseline scanner:** path validation, hashes, archive list, machine-readable report. Read-only.
2. **ARC reader fixtures:** parse `fonts.arc` and `textures.arc`; verify extracted entry hashes against the known loose tree.
3. **ARC writer correction:** fix NUL terminators, offsets/metadata, and any index update; demonstrate no-change round trip. Do not touch the live install.
3a. **`index.ind` manifest (read side closed):** the file is decoded, read, and verified — a parallel manifest of all sixteen archives carrying each entry's stored CRC, offset and size, in two separate per-entry blocks. The `gizmo86 index verify` verb compares it against the archives. **A no-change rebuild needs no index update**, because the CRC is platform-invariant and a rebuild carries offset and size verbatim; only a change that moves or resizes an entry does. See [formats/index.md](formats/index.md).
3b. **Platform variants (read side closed):** the PlayStation 2, GameCube and Wii copies of the game are all readable. GameCube and Wii write big-endian entry tables behind a little-endian header, and the PS2 ships one archive with its table in front. The reader identifies the layout itself. See [formats/platforms.md](formats/platforms.md).
3c. **Asset classification (read side closed):** every entry is labelled by content signature rather than by extension — only 33 of 16,322 names contain a dot, and the archive categories do not name formats. `storedCrc` is established as a global asset identity: models reference textures by it, 334 cue-to-sample links use it, and it is identical on all four platforms. See [formats/assets.md](formats/assets.md).
4. **Texture codec fixture (advanced, not closed):** decode covers all four PC `TXFL` formats and is verified against the real loose tree's 1,703 `TXFL` files; DXT1 encode is verified for round-trip stability, header identity, and pixel parity. Encoding the other three formats, mipmap preservation, and the in-game check on a disposable copy are still open, so the M1 gate is not met and no texture is replaceable. See [formats/txfl.md](formats/txfl.md).
5. **Mod package schema (advanced, not closed):** the `.TNT` container, its manifest schema, a deterministic byte-identical build and a strict reader are implemented and tested. Nothing installs a package, and no asset type is replaceable, so the M1 gate is not met; the transactional installer that assembles replacement archives, applies them and rolls back is ticket 6. See [formats/tnt.md](formats/tnt.md).
6. **Transactional installer:** apply to a disposable copy, independently verify outputs, rollback. Add wrong-version and interrupted-write checks.
7. **Minimal UI:** wire the proven texture operations into browse/preview/export/import/build/apply/disable screens.
8. **In-game acceptance:** one visible texture substitution and restoration, documented with screenshots and hashes.
9. **Read-only explorer:** all archive categories, raw export, search, and cache.
10. **One format at a time:** model, animation, audio, scripts, levels, and runtime settings, each with its own research ticket, parser/export ticket, writer ticket, and game acceptance ticket.

Avoid parallel implementation of a previewer and writer for an undecoded format. A stronger review pass should audit archive writes, package validation, and EXE patch logic before those features reach users.

## 7. Testing and evidence to retain

- Golden fixtures: small files from the user's installation, identified by hash and stored locally; avoid committing game assets to a public repository. Tests may generate synthetic equivalents where possible.
- Archive tests: entry count/names/order, lengths, hashes, offsets, alignment, endianness, rebuild/re-extract parity, malformed input handling, and `index.ind` behavior.
- Conversion tests: decode/encode/decode, visual/audio checks, metadata and reference preservation. Binary equality is expected only for a no-change path where the format allows it.
- App tests: package schema, conflicting mods, version mismatch, path traversal, interrupted staging, backup/rollback, large archive performance, and clean launch where supported. Run portable core tests on Windows, macOS, and Linux; test native file dialogs, permissions, and package output on each UI build.
- In-game tests: screenshots/video or logs of each accepted replacement and its restoration, using the disposable PC install. A parser test alone does not establish that the game accepts a mod.

## 8. Decisions and open research

**Agreed:** PC game edition first; the editor app runs on Windows, macOS, and Linux from its first release; external editing tools; first milestone is a working texture mod; later rich browser/exporter and additional replacement types; modern display/runtime settings; planning only for now. Non-Windows game launch behavior is outside the first-release requirement.

**Recommended defaults to confirm before implementation:** Windows, macOS, and Linux app builds with Avalonia; exact installed PC game build as first supported target; first in-game mod test on Windows; original installation read-only during development; disposable copy for mod tests; `.TNT` as an app-managed ZIP manifest; no public redistribution of original assets.

**Questions that need experiments, not guesses:** whether the game enforces `index.ind` at all (evidence says no, but that is not proof of absence); the ARC writer's timestamp field; the PC `samples.arc` audio codec; the model face-index convention; the meaning of the small-integer type tags. texture encoder and mipmap constraints; whether the game supports any loose override; material/texture IDs in models; rig/animation linkage; audio codecs; script bytecode semantics; level registration; which visual settings can be changed through config/wrapper versus EXE patch; whether frame-rate increases alter gameplay.

This plan is deliberately staged. A capability enters the app only after its format can be read reliably, its exported result is checked, and, for replacements, its game-loading and rollback tests pass.

