# Pitfall prototype data access

The local collection supplied by the tester is under `PITFALL/02-other-editions/prototypes-and-prehistory/prototypes`. The directory listing and disc descriptor bytes establish three sources:

| Source | Observed on disk |
| --- | --- |
| Xbox print preview | A 1,025,945,600-byte BIN, with the `MICROSOFT*XBOX*MEDIA` descriptor at sector 32 and a readable root directory record. An ISO descriptor is also present, so the browser checks for the Xbox filesystem first. |
| PS2 print preview | A 1,398,800,384-byte BIN with a `CD001` primary volume descriptor identifying `PLAYSTATION`. The parent directory and the filename disagree on the date, so neither date is treated as authoritative. |
| Extracted Pitfall Demo | 938 files across the demo disc, including 16 Pitfall ARC files under `PITFALL/DATA`. Other titles and shell files are part of the same disc tree and remain browsable. |

The CUE files declare 2,048-byte sectors. The Xbox CUE's quoted image name differs from the BIN present on disk, so open the BIN itself. The current reader is scoped to the measured image layouts and rejects unsupported ISO fragmented records. No game data was modified.

In Gizmo, use **Game folder** in the top bar to choose either the parent collection or one edition. **Files → Assets** provides a source tree for non-PC folders. Expand a BIN or ISO to browse the disc directory and expand an ARC to open its entries. Select a file for its byte count, format probe, and hex/text prefix. **Export original** streams the complete payload, including formats that still need dedicated decoders. Some recognized assets use the existing preview providers.

The selected folder also determines the Windows game executable used for launch. Console executable launch and emulator setup remain separate future work.

## Prototype previews

The PS2 print-preview BIN has ARC indexes whose records are not ordered by payload offset. In `PITFALL/DATA/TEXTURES.ARC`, for example, entry 19 ends at archive-relative offset 18,787,607 and entry 20 (`native_athlete_torso`) starts at 293,174. A read-only scan of all 669 entries found four backward jumps in index order and no overlapping payload ranges when sorted by offset. The prototype browser and its model material loader accept this layout and check the physical ranges for overlaps.

A read of the local ARC indexes found 1,748 model entries and 1,682 texture entries in the Xbox sample, and 752 model entries and 669 texture entries in the extracted PS2 demo. Sample models use the existing Pitfall mesh header and sample textures begin with TXFL. Models open in the interactive viewport, with materials resolved from the shader and texture archives beside the model archive when their formats are supported.

The Xbox `movies.arc` contains four clips named `start_screen`, `attract`, `eor_logo` and `atvi_logo`. All four carry the `xobX` marker at byte 12. That signature lets the browser identify the clips without file extensions. FFmpeg provides video playback for XMV, Bink and supported MPEG streams, including loose PSS files. The extracted PS2 demo's `PITFALL/DATA/MOVIES.ARC` is four zero bytes and contains no clips. Its loose PSS files are elsewhere on the demo disc.

Under **Files → Assets**, select **Movies** to find video by header across loose files, disc contents and ARC entries. Select a result to play it in the preview or choose **Export original…** to save its full bytes with a suitable filename extension. The local scan found the four Xbox clips above, no matching video in the PS2 print-preview image, and 20 PSS files elsewhere on the extracted demo disc.
