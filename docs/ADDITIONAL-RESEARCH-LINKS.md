# Additional Pitfall: The Lost Expedition Research and Modding Links

Researched 2026-10-06. This list covers **Pitfall: The Lost Expedition** (including its Wii title *Pitfall: The Big Adventure*) and separates PC findings from console/emulator material. It excludes the original Atari *Pitfall!* and unrelated sequels.

Existing references are indexed in [RESEARCH-LINKS.md](RESEARCH-LINKS.md) and documented in [EXTERNAL-REFERENCES.md](EXTERNAL-REFERENCES.md). Avasam/ptle-tools, Helco/Pitfall, UltiNaruto/PitfallARCTool, the Pitfall tracker/manual projects, and the local Gizmod binaries are summarized at the end rather than repeated as new discoveries. Public pages, repository trees, and small text/source files were read only. No executable, installer, game image, or mod binary was downloaded or run.

## PC / Windows

### Avasam PC AutoSplitter source

- **Direct links:** [Pitfall-TLE.asl](https://github.com/Avasam/Avasam.AutoSplitters/blob/main/Pitfall%20The%20Lost%20Expedition/Pitfall-TLE.asl), [README](https://github.com/Avasam/Avasam.AutoSplitters/blob/main/Pitfall%20The%20Lost%20Expedition/README.md), [file history](https://github.com/Avasam/Avasam.AutoSplitters/commits/main/Pitfall%20The%20Lost%20Expedition/Pitfall-TLE.asl).
- **Platform and purpose:** Windows PC; LiveSplit autosplitter and load remover. The script detects loading, level/zone state, item and idol counts, Pusca, and other split conditions.
- **Relevance:** Useful primary code evidence for PC runtime state. The script contains absolute addresses and pointer chains, including loading-state and player/inventory observations; it also documents addresses whose pointer stability was unresolved. Treat these as version-sensitive research leads, not a supported API or proof that an address matches every PC executable.
- **Activity and caveats:** GitHub file history returned a latest relevant commit dated 2023-12-30. The README itself lists known split/reset edge cases. This is a speedrun utility, not a general mod SDK.

### Speedrun.com PC setup and display guide

- **Direct link:** [Playing on PC: Setup, Autosplitter, Load remover and GC Controller](https://www.speedrun.com/ptle/guides/godzr).
- **Platform and purpose:** Windows PC setup guide, last marked updated about three years ago. It describes the game’s configuration utility, input mapping, LiveSplit, and using DxWnd to run the game in a window.
- **Relevance:** Reports the PC build’s focus-stealing/fullscreen behavior and that the image can stretch to the monitor. Its DxWnd section gives a concrete user-level windowed setup and also records drawbacks, including audio/input behavior when unfocused. These are community observations, not a controlled test of the current Gizmo86 setup.
- **Caveat:** The guide recommends deleting the installed `KBhook.dll`; that installation-changing instruction was not followed. Treat the page as evidence and historical procedure, not as permission to edit the installed game.

### Speedrun.com resource index: PC windowed mod and Dolphin watches

- **Direct links:** [Pitfall resources](https://www.speedrun.com/ptle/resources), [Windowed Mode PC mod resource](https://www.speedrun.com/ptle/resources/27cdl), [Dolphin Memory Watches resource](https://www.speedrun.com/ptle/resources/46nie).
- **Platform and purpose:** The resource index labels a PC windowed-mode mod, credited to DavidKroft with Avasam also listed, and a Dolphin Memory Watches tool for console practice. The DMW page says to load a version-specific `.dmw` watch file in Dolphin Memory Engine (DME).
- **Relevance:** These are game-specific pointers to a PC display patch and region-aware GameCube/Wii memory-watch data. The DMW listing is additional direct provenance for material already mentioned generally in `EXTERNAL-REFERENCES.md`.
- **Activity and uncertainty:** The index shows the windowed resource was added about one year ago; the DMW resource was updated about two years ago, and recent PTLE runs are listed. The PC mod’s file and source were not fetched or compared with the local `WindowedMode.asi`; identity and current compatibility are unknown. The DMW page links to [Dolphin Memory Engine](https://github.com/aldelaro5/Dolphin-memory-engine), a supporting tool, but its watch values apply to Dolphin/emulated console builds, not the PC executable.

### vgmstream TXTH recipe for PC audio

- **Direct link:** [vgmstream-test `doc/TXTH.md`](https://github.com/bnnm/vgmstream-test/blob/main/doc/TXTH.md#L1009-L1017).
- **Platform and purpose:** A text recipe for vgmstream’s headerless-audio (`.txth`) support. Under the explicit heading “Pitfall The Lost Expedition (PC)” it specifies `DVI_IMA`, stereo, 44.1 kHz, `0x80` interleave, start offset zero, and data-sized sample count.
- **Relevance:** A directly game-labeled starting point for trying PC audio entries with vgmstream, without reverse-engineering a decoder first.
- **Limits:** This is a recipe example, not proof that every PC audio entry uses this codec or that a specific file was decoded successfully. It is specifically **DVI-order IMA ADPCM**; do not conflate it with the separate Xbox IMA codec or with the PC install’s Bink `.smo`/`.dee` movies already described in `EXTERNAL-REFERENCES.md`.

### PCGamingWiki page

- **Direct link:** [Pitfall: The Lost Expedition](https://www.pcgamingwiki.com/wiki/Pitfall%3A_The_Lost_Expedition).
- **Platform and purpose:** Windows compatibility and display reference.
- **Relevance and status:** The page identifies the Windows edition and flags a Windows 10/11 startup issue, but it is explicitly a stub. The displayed widescreen, ultrawide, FOV, and windowed-mode rows have no filled-in states or technical notes. It is useful as a place to re-check later, not as evidence that widescreen/FOV support exists.
- **Activity:** The search index recently crawled the page; no page edit history was inspected.

### GameBanana PTLE hub

- **Direct link:** [Pitfall: The Lost Expedition hub](https://gamebanana.com/games/24358).
- **Platform and purpose:** Community hub intended for mods, tutorials, and modding resources; the page does not identify a specific PC-only scope.
- **Relevance and status:** The hub is game-specific and may surface future user-made mods. Its page requires JavaScript and the text view exposed no individual mod entries, so I could not confirm a downloadable item, author, platform, or recent activity. Keep it as an unverified discovery lead.

## Console versions and emulators

### Official PCSX2 widescreen patch files

- **Direct links:** [NTSC-U, SLUS-20408](https://github.com/PCSX2/pcsx2_patches/blob/main/patches/SLUS-20408_394F402E.pnach), [PAL-F, SLES-51687](https://github.com/PCSX2/pcsx2_patches/blob/main/patches/SLES-51687_D8A68BBA.pnach), [PAL-S, SLES-51690](https://github.com/PCSX2/pcsx2_patches/blob/main/patches/SLES-51690_D8A68BBA.pnach).
- **Platform and purpose:** PlayStation 2 builds under PCSX2. Each file is a 16:9 widescreen patch with region/disc identifiers and Emotion Engine patch records.
- **Relevance:** Concrete, version-specific evidence that the PS2 builds have reverse-engineered widescreen patch points. These addresses belong to the PS2 emulated EE memory/patch format; they are **not PC executable addresses** and should not be copied into Gizmo86’s PC runtime work.
- **Activity and overlap:** The official repository tree currently contains all three variants. GitHub file history for the NTSC-U file returned a relevant update dated 2025-02-19. The PAL-S content is mirrored in [PeterDelta/PCSX2](https://github.com/PeterDelta/PCSX2/blob/main/patches/SLES-51690_D8A68BBA.pnach); a text comparison found only a description punctuation difference, so that copy is not independent corroboration.

### PCSX2 compatibility notes

- **Direct link:** [PCSX2 Wiki: Pitfall: The Lost Expedition](https://wiki.pcsx2.net/Pitfall%3A_The_Lost_Expedition).
- **Platform and purpose:** PS2 builds played through PCSX2; crowdsourced compatibility notes.
- **Relevance and limits:** The page records historical black-screen/startup issues and emulator/game-fix details for specific versions. It is not a PC-build troubleshooting guide, and its reports are dated. Use it to identify PS2-version differences, not as current PC compatibility advice.

### Historical ZenHAX model/skeleton discussion

- **Direct link:** [“What type of model data structure is this?”](https://www.zenhax.com/viewtopic.php%40t%3D7353.html).
- **Platform and purpose:** User discussion from 2018 about assets extracted from `characte.arc`; it also mentions `models.arc` and QuickBMS extraction.
- **Relevance:** One reply suggests skeleton/bone-name and transform data in `characte.arc`, mesh data in `models.arc`, and big-endian floats. The original poster later describes separate `gc` and `ps` sample folders.
- **Uncertainty:** This is hobbyist analysis of attached samples, not a format specification. The platform evidence points to GameCube/PlayStation samples; it does not establish that the same structure, byte order, or field meanings apply to the PC edition. Linked archives/scripts were not opened or downloaded.

## Existing references reviewed, not repeated as new sources

`EXTERNAL-REFERENCES.md` already covers Avasam/ptle-tools, Helco/Pitfall and its TexConvert submodule, UltiNaruto/PitfallARCTool, Venomalia/DolphinTextureExtraction-tool, the blupeecounter Pitfall tracker and manual randomizer, local Gizmod binaries, and the relevant collection. The new direct Speedrun.com DMW resource gives a version-specific usage pointer to DME, but the underlying DMW/Gecko category is already named in that document. The PCSX2, Avasam AutoSplitters, vgmstream-test, PCGamingWiki, GameBanana, Speedrun.com guide/resource pages, and ZenHAX thread were not listed there at the time of this pass.

