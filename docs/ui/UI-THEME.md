# Gizmo UI theme pass

## Direction

Use a near-black stone base with restrained carved-stone accents and high-contrast text. Keep the existing native controls and layout semantics so the UI remains readable and keyboard navigable. The app background uses two locally loaded Pitfall textures at low opacity; no game texture is copied into the repository or packaged with Gizmo.

## Runtime texture source

On startup and whenever the selected/detected game install changes, Gizmo reads `textures.arc` from that install's `Game/data` directory and tries the following entries:

- Background: `kg_gstone` (fallback: `kg_relief_stone01`) — dark stone-block surface under the whole interface.
- Carving accent: `kg_relief_stone01` (fallback: `suntemple_alter_carving_kg`) — faint carved-stone detail over the background.

Only the textures decoded in memory are used. When no plausible install, `textures.arc`, or matching entry is available, the window keeps its near-black color base and remains fully usable without texture overlays. The textures are loaded from the user's own game files at runtime; no extracted texture is included in source or output assets. The carved detail stays faint beneath the controls to preserve legibility.

## Workspace categories

The primary workspace order is **Game**, **Settings**, **Files**, **Memory**.

- **Game** contains Overview, Cheats, and Speedrun timers. Overview summarizes the live level, selected model, speed, health, canteen, idols, player position, and global timer from existing telemetry and settings.
- **Settings** contains Display, Graphics, Video, and Controls.
- **Files** contains the asset browser and the read-only Game functions reference.
- **Memory** contains the executable large-address option and Memory Watch.

This keeps player-facing options together, puts launch/runtime configuration in Settings, and groups inspection and asset browsing by purpose.

The Controls page groups keyboard and gamepad bindings in two aligned cards so both sets are visible together with less scrolling. Rows use compact fields and subdued slot labels; the Files asset-preview dropdowns use shorter, smaller option rows. Shared control sizing keeps buttons and fields consistent across workspaces.

## Character preview

The Cheats page preview resolves the selected display choice through the same resource-key/model-entry mappings used by live character swaps, then reads that exact entry from the selected install's `models.arc` through `ModelSurfaceReader`. It reuses `ModelSurfacePreview`, shows the model in its reference pose, and does not silently substitute Harry when the mapping or entry is unavailable. Preview textures resolve through the selected install's existing model/texture path. Animation remains unselected by default.

## Current verification

- Desktop build succeeded with 0 warnings and 0 errors after switching the background to the stone-block and relief textures.
- Visually inspect the full app at default and minimum window sizes; confirm the texture remains subtle and text/control contrast remains clear.
- Verify the asset inspector viewport is visibly larger and responsive.
- In Cheats, check representative exact mappings (Harry, Nicole, StClair, and a retargeted side character), then confirm unsupported or missing assets show an explicit unavailable state.
- Confirm camera drag/zoom and existing keyboard navigation still work.

This source change is not visual/runtime acceptance. The game and Gizmo are not launched as part of this UI pass.
