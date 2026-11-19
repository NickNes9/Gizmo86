# Avasam PTLE Dolphin memory watches and Action Replay research

Reviewed 2026-11-16 from the public `Avasam/ptle-tools` repository. This is GameCube/Dolphin research, not a PC memory map.

## What the files are

The `Dolphin Memory Watches (DMW)` folder contains JSON watch lists for Dolphin Memory Engine. They describe values to inspect or edit in emulated GameCube RAM, including absolute addresses, primitive types, pointer bases, and pointer-offset chains. The folder contains separate French and US Pitfall watch files; the README instructs users to load the file for their game version.

## French vs US watch-list comparison

The two files contain 47 (FR) and 135 (US) named leaf watches. A structural comparison found 45 identical hierarchical watch labels. None of those 45 have the same absolute address, while all 45 share the same value type and pointer-offset chain; 44 also share the same base mode. This is consistent with shared object layouts and region-specific global placement, but does not prove the corresponding PC builds are identical.

Examples from the player structure:

| Field | FR root/address | US root/address | Shared relative offset |
| --- | --- | --- | ---: |
| Player object root | `80417EC8` | `8041BE4C` | — |
| Grounded flag | root + `0x120` | root + `0x120` | `0x120` |
| Rising Strike | root + `0x1960` | root + `0x1960` | `0x1960` |
| Super Sling | root + `0x1968` | root + `0x1968` | `0x1968` |
| Breakdance | root + `0x1970` | root + `0x1970` | `0x1970` |
| Smash Strike | root + `0x1988` | root + `0x1988` | `0x1988` |
| Idols | root + `0x195C` | root + `0x195C` | `0x195C` |

The US table adds extensive research absent from FR, including camera/FOV, target frame frequency, detailed item wheel fields and item pointers, debug variables, transition/loading state, and Shaman Shop purchase flags. These labels are community research hypotheses for the GC builds, not verified PC offsets.

## Action Replay and Gecko code findings

The DMW README explicitly says its listed Action Replay snippets are for NTSC GameCube only. They provide behavioral leads:

- Load a level by writing an `asset_crc32` into two starting-level fields.
- Set a 16:9 camera aspect ratio.
- Enable an effector debug view.
- Gecko code for infinite jumps by freezing the player grounded flag.
- Toggle a UFO/free camera with Z+Start; Harry remains in place while camera controls pan or move.
- Toggle a depth-complexity view that visualizes overlapping scene surfaces.

These code lines patch GameCube memory or executable instructions. Do not apply their addresses, code words, or pointer chains to the PC game. Their value for Gizmo is as a checklist of capabilities to search for in the PC executable and runtime, especially level selection, debug camera, render diagnostics, and player-state controls.

## Check against the installed European PC executable

The user's hypothesis was that the analyzed PC executable may be a US/French release equivalent to the installed European PC release. A direct PE comparison is now available:

| Property | DaveUltra Ghidra database executable | Installed PC executable |
| --- | --- | --- |
| SHA-256 | `9488B76DB09521080D5C0B7B0DBE681BD070842B9BF671B4C8FD573243C6CBEA` | `1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F` |
| PE sections | `.text`, `.rdata`, `.data`, `.rsrc` | `.text`, `.rsrc` |
| Raw `.text` size | `0x468000` | `0x1B6400` |
| Raw `.text` SHA-256 | `772C4299E6DC565CEE8C93B6FEA1B97B058126E05E057F3E572D47763B0CF111` | `81D1319B6090E5818B2C7CD50D3601F9F00FE0450C5517B1A5FD28BE7E506F6F` |

The analyzed PC executable and installed European executable are not byte-identical and have substantially different PE section layouts and `.text` sizes. This could reflect a different build, packaging/compression, or other release variation; the comparison alone does not identify the cause or establish whether game logic is equivalent. Therefore Ghidra function addresses and the DMW console addresses remain unsafe as PC runtime addresses. High-level behaviors and structural hypotheses still need matching-build or live-PC verification.

## Gizmo relevance and provenance

- Use the DMW labels and relative player-field layouts as leads when researching PC inventory, skills, health, item wheel, level transitions, camera and debug facilities.
- Keep console addresses and code patches out of PC runtime features.
- This research does not change the PC ARC parser or prove that PC levels have the same serialization as console levels.

Sources:

- Avasam, [PTLE tools repository](https://github.com/Avasam/ptle-tools).
- Avasam, [Dolphin Memory Watches README and Action Replay/Gecko notes](https://github.com/Avasam/ptle-tools/blob/main/Dolphin%20Memory%20Watches%20(DMW)/README.md).
- Avasam, [French GameCube memory watches](https://github.com/Avasam/ptle-tools/blob/main/Dolphin%20Memory%20Watches%20(DMW)/Pitfall%20-%20The%20Lost%20Expedition%20(FR).dmw).
- Avasam, [US GameCube memory watches](https://github.com/Avasam/ptle-tools/blob/main/Dolphin%20Memory%20Watches%20(DMW)/Pitfall%20-%20The%20Lost%20Expedition%20(US).dmw).
