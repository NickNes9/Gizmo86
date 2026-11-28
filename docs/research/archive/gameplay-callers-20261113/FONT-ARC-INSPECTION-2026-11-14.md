# PC `fonts.arc` payload inspection

Date: 2026-11-14. Read-only extraction from the installed PC game; no game files were changed and the game was not launched.

## Identified records

| Record | Size | SHA-256 |
| --- | ---: | --- |
| `systemfont` | 10,000 bytes | `490D165E4D1778B3CE7155D2B939ED71647EF2AE8CDC912CE7AF9C3D9C317176` |
| `pitfall_harry` | 8,563 bytes | `6FBFE9EB226A7B8145082BE83194788132EDD2A801093BA21C75433EE12089C1` |

The records are extracted under `artifacts/research/font-arc-inspection-20261114/`. Each begins with its own ASCII resource name and a zero terminator, followed by binary fields. Both share a repeated byte sequence after the name, but its structure has not been mapped to glyph IDs, atlas rectangles, advances, bearings, baseline, or kerning. The bytes are recorded only as fingerprints; no semantics are assigned to them.

## Gizmo support boundary

Gizmo recognizes both archive entries as fonts and supports metadata/byte inspection plus raw export. There is no verified decoder for their internal glyph records, so this inspection did not add a font preview or installable-font exporter. The existing `font extract-vfc-rasters` command reads the separate FontLab `.vfc` candidate; it does not read these proprietary game resources.

The unresolved game-font mapping also means the atlas cannot yet be laid out as the native hint font with defensible spacing. This does not block existing sound, model, texture, animation, or script features. It remains an open font and native-message-styling limitation for release tracking. See [font reconstruction research](FONT-RECONSTRUCTION-RESEARCH.md) and [custom on-screen message research](RUNTIME-CUSTOM-ONSCREEN-MESSAGES.md).
