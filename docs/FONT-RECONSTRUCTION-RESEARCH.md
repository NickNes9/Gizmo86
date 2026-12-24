# Pitfall font glyph mapping and export — research

Research date: 2026-10-23. The game was not launched and the source font assets were not changed.

## Findings

- The PC game has two entries in `fonts.arc`: `systemfont` (10,000 bytes) and `pitfall_harry` (8,563 bytes). Gizmo86 has extracted both under `local research archive (not included)`.
- The game-font texture reference is `<local-path>`, a 512×512 RGBA atlas. The current project format note explicitly says the font payload's glyph layout is unresolved: `docs/formats/text-views.md`.
- Runtime research in `docs/RUNTIME-UI-TRACE.md` shows the game submits a per-glyph ID, font-resource pointer and tint; a later handler builds each glyph quad from font-run metrics/positions. That confirms the renderer consumes glyph mapping and metrics, but those records have not yet been decoded into a codepoint-to-atlas-rectangle table.
- The collection also contains `<local-path>` (381,461 bytes). It contains `.notdef` and named glyph records such as letters. The `.vfc` extension is FontLab Compact, a binary editable font-project format—not a Valve Font Cache. FontLab documents opening/saving VFC and exporting production TTF/OTF files ([FontLab: Understanding Font Formats](https://help.fontlab.com/fontlab/9/articles/understanding-font-formats/index.html); [FontLab VI: Font Formats](https://help.fontlab.com/fontlab-vi/Font-Formats/)).
- The VFC is an independent candidate, not yet proven to be the source for the in-game atlas. Its glyph names alone do not establish Unicode mappings, exact glyph art, advances, bearings, baseline, line height, or kerning pairs. The archive payload and the VFC have not been linked by hash, metadata, or visual/metric comparison.

## Answer to the export question

A usable TTF/OTF is feasible. The shortest candidate route is to open `Pitfall-Regular.vfc` in FontLab, inspect its character map and spacing/kerning, then export TTF or OTF. That would prove the VFC can produce a working font, but not that it matches Pitfall's exact in-game letters.

For a faithful recreation from the game atlas, first recover the game's glyph-ID/codepoint mapping and atlas rectangles, then recover each glyph's advance, bearing, vertical metrics, and any pair positioning. These may be in the game font resource or its runtime font-run construction; the present data does not establish which. Convert the bitmap glyphs into vector outlines (or a supported bitmap-font build), preserve the measured metrics, then compare sample strings with in-game text. Kerning should only be claimed after checking actual pair data or measuring rendered pairs; it cannot be inferred from the atlas image alone.

## Recommended next work

1. Open a copy of `Pitfall-Regular.vfc` in FontLab and inspect character coverage, Unicode assignments, outlines, units-per-em, advance widths, bearings, and kerning. Export a temporary TTF, install/test it under a distinct family name, and compare its shapes with the in-game atlas.
2. In parallel, trace the game's glyph resource loading and text-run construction to map the `char ID` passed to the renderer to a codepoint and atlas rectangle. Capture a small set of controlled strings including `AV`, `To`, `Wa`, digits, punctuation, uppercase and lowercase.
3. Compare atlas rectangles and glyph metrics against the VFC. If they match, use the VFC as the editable source and validate the exported font against the game. If they do not, build an independently documented recreation and label any inferred kerning/metrics as approximations.

## Limits and attribution

- Local game-resource and runtime facts above come from this project's `docs/formats/text-views.md`, `docs/formats/arc.md`, and `docs/RUNTIME-UI-TRACE.md`, plus the named local files.
- VFC terminology and supported export routes come from FontLab's official documentation linked above.
- No FontLab application export was run during this investigation. No TTF/OTF has been produced or accepted yet.


## Opening attempt and limits

- Checked installed applications, common Program Files and user Start Menu locations, Windows .vfc file associations, and App Paths. No FontLab/FontForge-compatible opener was found and .vfc has no registered opener on this machine.
- Python ontTools is not installed. Raw strings include .notdef and named glyphs, but that is not a successful font-project open and does not verify outlines, Unicode mapping, metrics, or kerning.
- The VFC remains unchanged. No compatible application was launched, no TTF/OTF was produced, and no game font assets were modified.

## 2026-10-23 FontLab file identification and Gizmo raster extraction

The user reports renaming the extracted `pitfall_harry` and `systemfont` files to `.vfc` and that FontLab reports it cannot interpret them. This is expected: these are the raw game font resources from `fonts.arc`, not FontLab working files. The PC samples are 8,563 and 10,000 bytes; each starts with its own resource name (`pitfall_harry` or `systemfont`) followed by game-specific binary fields. Adding `.vfc` changes only the filename. FontLab documents VFC as its own compact editable source format, with TTF/OTF as separate production exports ([FontLab 9 format guide](https://help.fontlab.com/fontlab/9/articles/understanding-font-formats/index.html)).

The separate collection file `Pitfall-Regular.vfc` is the candidate relevant to the VFC investigation. Gizmo now has a bounded CLI reader for the exact observed raster-preview layout:

```text
gizmo86 font extract-vfc-rasters <Pitfall-Regular.vfc> --out <new-directory>
```

The reader validates its measured 40-byte profile prefix, length-prefixed glyph-name table, PNG chunk structure, PNG CRCs, and the expected one-raster-per-name layout apart from the final name. It refuses other layouts before writing. Running it against the collection sample extracted 170 named PNG rasters for 171 names; `Eth` is present in the name list but has no embedded raster. Unknown bytes between raster records are ignored and not interpreted. The source VFC is not modified. The output now includes a browser contact sheet and suggested Unicode labels for exact AGLFN glyph-name matches. This does not decode the VFC's own character map or recover vector outlines, advance widths, bearings, baseline, line spacing, or kerning, and does not create an installable TTF/OTF.

The extracted game resources should keep their original extensionless filenames. The separate `Pitfall-Regular.vfc` candidate can be opened in FontLab if it is a valid FontLab source file; the new Gizmo command extracts its embedded raster payload even without interpreting the rest of the VFC project structure. Neither result yet proves that this candidate is the source of the game's atlas.

Focused parser tests pass (3/3), and the command was run on the real 381,461-byte sample. Generated files were written under the user's temporary directory, not into the game install. No FontLab GUI test or TTF/OTF export was performed by Gizmo.

## 2026-10-24 — Unicode suggestions and browser gallery

The raster extraction output now includes an `index.html` contact sheet alongside `manifest.json` and the PNG files. The manifest and gallery label exact glyph-name matches with suggested Unicode code points from Adobe's Adobe Glyph List For New Fonts (AGLFN). Names with no supported AGLFN match remain explicitly unmapped; `.notdef` is an example. These are standardized name suggestions, not character-map assignments decoded from the VFC, so they do not prove the font project's actual encoding.

The source reference is [Adobe Type Tools' AGLFN table](https://github.com/adobe-type-tools/agl-aglfn/blob/master/aglfn.txt). Its header describes the name-to-Unicode table and states that AGLFN provides recommended base glyph names with semantically correct Unicode values. Gizmo implements only the mappings needed for the names observed in this measured sample; it does not bundle or parse the full third-party table. The original VFC remains read-only.

This improves glyph identification and visual review. It does not recover outlines, metrics, kerning, or an installable font. The gallery, labels, and CLI output still need a generated-output inspection; no Pitfall launch, game-data modification, FontLab export, or live acceptance was performed for this change.


## 2026-11-07 — focused search for an open-source VFC reader

A focused search found no open-source project that claims to read FontLab Compact VFC. It did find readers for adjacent formats, which do not solve this file directly:

- FontLab's official [format overview](https://help.fontlab.com/fontlab/9/articles/understanding-font-formats/index.html) identifies VFC as its compact binary working format and documents it as readable/writable by FontLab. Its [font-format table](https://help.fontlab.com/fontlab/9/articles/font-and-metadata-formats/index.html) also lists VFJ as readable/writable and TTF/OTF as production export formats.
- [vfjLib](https://github.com/kateliev/vfjLib) is an open-source low-level reader/writer for FontLab JSON VFJ. It reads a different format; it is not a VFC parser.
- [vfbLib](https://github.com/LucasFonts/vfbLib) converts FontLab Studio 5 VFB files. VFB is another distinct format and does not establish VFC support.

The practical path is: if the actual Pitfall-Regular.vfc opens in a compatible FontLab version, export VFJ for structured inspection or TTF/OTF for a first installable-font attempt. VFJ can then be inspected with vfjLib or a small Gizmo reader. If FontLab rejects that VFC itself, the existing Gizmo extractor remains limited to the measured raster-preview block and does not recover the VFC's character map or metrics. The extracted game files named pitfall_harry and systemfont are separate proprietary game resources; renaming them to .vfc does not convert them.

No parser code was copied or installed. The search was focused, not proof that no VFC parser exists anywhere. These findings do not prove Pitfall-Regular.vfc is the source of the game's in-game font.

## Measured PC game font layout - 2026-11-16

Read-only structural inspection of pc-extracted/fonts/pitfall_harry (8563 bytes, SHA-256 6fbfe9eb226a7b8145082be83194788132edd2a801093ba21c75433ee12089c1) and systemfont (10000 bytes, SHA-256 490d165e4d1778b3ce7155d2b939ed71647ef2ae8cdc912ce7af9c3d9c317176) from the user's preserved collection identifies 256 consecutive records per file. Each is a 0xB7 marker plus six little-endian signed 32-bit values, stride 25. Starts are byte 2147 and 2144 respectively. These records plausibly encode atlas spans/row and glyph spacing, but field names are not treated as proven.

After those records both files have four uint32 values and exactly N records of (uint16 index A, uint16 index B, int32 adjustment), with all indices inside 0..255. Pitfall Harry tail is (0,11,1,0); System tail is (0,6,255,180). The pair table exactly consumes the system file's remaining 1440 bytes; Harry has no pair records. This is strong structural evidence for pair spacing/kerning data. The spacing/fallback meanings of the other fields remain candidates. Codepoint-to-record mapping, row origin, glyph height, bearings and native hint font selection are still unresolved. Do not claim recovered native kerning or ship guessed text placement yet.

Reproducible read-only exporter: scripts/research/decode-measured-game-font.py INPUT_FONT OUTPUT_JSON. It accepts only these two SHA-256 profiles, checks markers, pair indices and exact tail length, and refuses existing output files. Combined measured output: artifacts/research/font-layout-20261116/font-layout-measured.json. This exports metadata, not a TTF/OTF or FontLab VFC. No image, game data, or custom overlay styling was changed. No game launch or new build in this research batch.
## Corrected native layout and built-in metadata reader - 2026-11-16

This supersedes the earlier 256-record interpretation above. The earlier reader incorrectly consumed part of the common trailer as a character. Both fingerprinted resources declare **255 EFontCharacter instances**, followed by eight common signed integers, a pair-map capacity, a pair count, and packed-key/adjustment entries. The corrected research exporter and measured JSON use schema 2.

The evidence is the preserved PC resources identified above and the historical flat PC image `artifacts/research/runtime-r00b-20261005/module.bin` (base 0x400000, SHA-256 5f52450c7fc026df7e955661274928213f9e9fbb84f46937447a3ace40e97909), inspected with Capstone 5.0.7. No third-party parser was copied. EFontCharacter Load at 0x6C8D90, vtable 0x8AEFE4 slot +0x20, reads five int32 values and two uint16 values. Serialized order is xStart, xEnd, row:uint16, page:uint16, leading, body, trailing, then 0xB7; stride 25, actual payload starts at 2148/2145. The character map starts at 86/83, mapping keys 1..255 to serialized references 3..257. References are not raw glyph indices. Font-size data supplies nominal size 24/12 and cell height 42/26; both atlases are 512x512.

After 255 records, Harry common values are (0,30,6,40,24,16,0,11), pair-map capacity 1 and pair count 0. System values are (0,19,7,24,12,9,0,6), capacity 255 and pair count 180. Earlier identification of capacity as a fallback field was unsupported. Each pair is uint32 packed key plus int32 adjustment. ERFont draw 0x6663C0 looks up a packed current/next character key at 0x666DDE..0x666E2A. Follow-up disassembly resolves the order: current character is high 16 bits, next character low 16 bits; the signed value is scaled and added to horizontal pen advance. Exported raw halves are not Unicode code points. Native UV use at 0x666BFC..0x666CB4 confirms horizontal endpoints and row times cell height. Raster orientation and hint style selection remain unresolved.

Core now exposes `PcGameFontMetadataReader` for only these two exact SHA-256 profiles. CLI command: `font inspect-game <resource> --out <new.json>`. It exports the character/reference map, atlas spans, raw spacing, common metrics and raw pair keys; it refuses unsupported data and existing destinations. This is proprietary game-font metadata, not FontLab VFC, an installable font, or a completed native message renderer. Original resources remain unchanged. Native hint owner EUIDDHintCardMenu (vtable 0x89BA48) queries Quickdata `UIDDHintCardMenuDef` (address 0x89B954) in initializer 0x59D440; panel texture/font selection still needs tracing before changing the overlay.

Verification: Core + CLI compiled with zero warnings/errors. The new CLI exported both preserved resources into new workspace JSON files: Harry 255 characters/0 pairs and Systemfont 255 characters/180 pairs. Independent read-only review found no concrete parser or overwrite defect. An interrupted output write can leave a partial new JSON file; it never replaces an existing destination. No game launch, raster comparison, installable-font export or desktop republish was performed for this increment.

## Printable ASCII labels — 2026-11-17

The preserved 512×512 `font_pitfall_harry_s24_p0` atlas was composited on a dark background and compared with the measured character records. The sequence of map keys 32–126 aligns with the visible printable-ASCII atlas order: key 32 occupies the blank/space cell, followed by `!` through `~`. The 512×256 `font_systemfont_s12_p0` atlas has now been decoded from the preserved PC texture and independently inspected against its measured spans. Its key-32 space cell and the following punctuation, digit, uppercase and lowercase sequences visually align with printable ASCII through key 126 as well. Gizmo now exposes `printableAsciiScalarCandidate` and `printableAsciiLabelCandidate` for keys 32–126 in both font resources' Files Text metadata. These fields are deliberately called candidates: atlas order supports the labels, but the runtime path converting text bytes into map keys has not yet been verified. Keys outside printable ASCII remain unresolved, and the 180 systemfont packed pair entries remain raw keys rather than claimed Unicode kerning pairs.

This makes the visible ASCII portion searchable and reviewable in Gizmo's existing metadata output without creating a font or changing game files. The font resources still lack a verified runtime text-byte mapping, extended-character map, proven pair-to-glyph interpretation, complete vertical metrics and installable TTF/OTF output.

The refreshed CLI exported both preserved source resources to new files under `artifacts/research/font-layout-20261117-r2/`: each has 255 records and 95 printable-ASCII candidates. The System font atlas review used `texture export` on the preserved `font_systemfont_s12_p0` texture, then compared its visible sequence with the record spans. The Windows package's Files Text view consumes the same reader. Build and parser checks do not verify the live Files UI or prove the game's runtime byte-to-key conversion.

The 180 System-font pair records were also counted: 119 have both packed
16-bit halves in the numeric printable-ASCII range, while 61 have at least one
half outside it. Static disassembly of the preserved PC image resolves the key
order and confirms that the signed adjustment changes horizontal pen advance.
Gizmo now exposes current/next character codes and printable-ASCII label
candidates while preserving the raw key and adjustment. This is runtime pair
positioning (kerning adjustment); extended byte encoding and raster-to-font
extraction remain unresolved.

## Runtime character and pair-key semantics - 2026-11-17

Static disassembly of `artifacts/research/runtime-r00b-20261005/module.bin`,
loaded at VA `0x400000`, resolves the remaining lookup questions in
`ERFont::Draw` at `0x6663C0`:

- At `0x666A18-0x666A47`, the routine reads an input byte or 16-bit code unit
  and uses that numeric value directly as the current character-map key. It
  then reads the following character in the same way. The font map contains
  keys 1-255; the encoding for extended byte values remains unknown.
- At `0x666DF6-0x666E0D`, it forms `(currentCharacter << 16) | nextCharacter`.
  The high half is the current code; the low half is the next code.
- At `0x666E13-0x666E2A`, it looks up the pair at `font + 0x3C`. A missing
  pair contributes zero.
- At `0x666E3D-0x666EE3`, the signed lookup value is multiplied by font scale
  and added to the horizontal pen position before the next glyph.

For values 32-126, direct numeric lookup gives standard printable ASCII and
agrees with the measured atlas order. Gizmo exposes `CurrentCharacterCode` and
`NextCharacterCode`, along with printable-ASCII label candidates. The packed
key halves and adjustment remain unchanged in the existing metadata schema.
This does not decode the encoding above 126, all common metric fields, raster
orientation, or prove that `Pitfall-Regular.vfc` produced the game fonts. It
does not create an installable TTF/OTF.

Credit: installed European PC game resources and the preserved runtime-memory
image above; no third-party parser or code was copied.

## Extended glyph atlas comparison — 2026-11-29

Compared the measured atlas cells for keys 127–255 in both `pitfall_harry`
and `systemfont` against their original fingerprinted resources. The cells at
160–255 visually follow the Latin-1 repertoire: accented A–Y forms, ligatures,
currency marks, ordinal signs, and thorn/eth characters appear at the
corresponding numeric positions. Key 160 is a blank space cell, matching the
Latin-1 no-break-space position. Keys 128–159 include blanks and small
game-font marks; their meanings are not established and they remain unlabeled.

`PcGameFontMetadataReader` now exposes `latin1ScalarCandidate` and
`latin1LabelCandidate` for keys 160–255 in addition to the existing ASCII
candidates. System-font pair records also expose candidate labels for either
half when its value falls in this range. These are atlas-based labels, not a
claim that the game's source strings use ISO-8859-1 or Windows-1252. The input
encoding path for non-ASCII text remains unverified, so the metadata preserves
the raw key and marks these Unicode assignments as candidates.

This closes the atlas naming gap for the visible Latin-1 range while keeping
the 0x80–0x9F marks explicit and unresolved. It does not recover full font
metrics, raster orientation, a compatible FontLab source, or an installable
TTF/OTF. No game data was changed and no build or test was run.
