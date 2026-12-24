# PC external media: GEB, DEE and SMO

Verified 2026-09-30 against `<local-path> - TLE/Game/data`. The install contains `.geb`, `.dee` and `.smo`; no `.gbd` or `.sml` files were found by the complete inventory.

## GEB: ordinary RIFF/WAVE PCM

All 2,061 installed `Geb/*.geb` files open with Python 3.12's WAV reader. They begin `RIFF`, followed by a little-endian chunk length and `WAVE`. Formats observed:

| Count | Channels | Rate | Bits |
|---:|---:|---:|---:|
| 1,840 | 1 | 16,000 Hz | 16 |
| 159 | 1 | 11,025 Hz | 16 |
| 28 | 1 | 22,050 Hz | 16 |
| 30 | 1 | 44,100 Hz | 16 |
| 2 | 2 | 44,100 Hz | 16 |
| 2 | 1 | 22,050 Hz | 8 |

Three files have a declared RIFF length that does not equal physical length: `067a7436`, `73349c06`, `9a573933`. Do not trim, repair or normalize the originals during raw export. Header identification is distinct from full decoder validation. Standard WAV export can copy original bytes with a `.wav` extension in Stage 3, subject to these container checks; no game files need renaming.

The collection's `PC/WAV` contains 2,061 matching filename stems. Six reference WAVs are zero bytes (`135e11fb`, `9d21d8da`, `b26a4754`, `cdcdcdcd`, `f43cf1ac`, `ffffffff`). For the other 2,055, the PCM parameters match and the reference PCM is an exact, shorter prefix of the installed file's declared PCM payload. Missing byte counts vary; the cause and whether omitted tails are meaningful remain unresolved. These exports are not byte-preservation references.

## DEE and SMO: Bink 1 media

All 68 `Dee/*.dee` and six `smo/*.smo` files begin `BIKi` and were identified by the installed FFprobe as Bink media with Bink video and Bink DCT audio. DEE video dimensions are 4x4 in all 68 files, consistent with an audio-focused stream carried in a video container; this role is an inference, not a demonstrated cue relationship. SMO contains four 640x480 and two 512x448 movies:

| File | Frame size | Frame ratio |
|---|---:|---:|
| `001.smo`, `001b.smo`, `001c.smo`, `003.smo` | 640x480 | 4:3 |
| `002.smo`, `004.smo` | 512x448 | 8:7 |

The disposable PC run opened the videos in the order `001b`, `001`, `001c`, `002`, `003`, `004`; therefore the fourth clip in playback order is `002.smo`, whose encoded frame is 8:7 rather than 4:3. FFprobe reports no separate sample/display aspect ratio for these Bink streams, so 8:7 is the measured frame ratio. Fit mode should show the complete frame at that ratio. The same applies to `004.smo` if “fourth video” refers to the filename number instead of playback order. Evidence: the disposable run log archived with the R03C trace and FFprobe on all six `data/smo` files on 2026-10-13.

Representative metadata: `Dee/0009ab59.dee` has 45.4 seconds, 4x4 video at 15 fps and stereo 44,000 Hz audio. `smo/001.smo` has 10.777444 seconds, 640x480 video at 29.97 fps and stereo 44,100 Hz audio. Both decoded through FFmpeg to a null sink without reported errors. That is representative decode evidence, not playback or parity validation for all files.


The Bink frame-rate display calculates numerator ÷ denominator and formats it with a dot decimal separator (`29.97 fps` for `2997/100`), rather than showing the numerator as if it were a frame rate. The media remains unconverted.

The app recognizes plausible Bink 1 headers, including frame count, dimensions, rational frame rate and audio-track count. It does not ship FFmpeg or decode Bink natively. Audio preview and WAV export decode through a locally installed FFmpeg; video preview and **Extract Bink cinematics…** also use that local decoder. The cinematic export finds the six installed `.smo` films and writes Matroska `.mkv` files with FFV1 level 3 video and 32-bit float PCM audio. The exporter verifies that every output can be decoded before publishing the new folder, records source/output SHA-256 hashes and frame dimensions in `video-manifest.json`, and removes an incomplete staging folder if conversion fails or is cancelled. It never writes to the selected game's data folder; `.dee` audio-focused files are not included in the movie export.

The WAV export also follows the PC audio links now: exporting a sound cue writes each uniquely identified linked `.geb` clip as a WAV, preserving the installed RIFF bytes. Exporting an `AudioStreams` entry reads its matching `.dee`; Bink audio is decoded to PCM WAV through the locally installed FFmpeg. If FFmpeg is unavailable or a stream cannot be decoded, the exporter leaves the raw `.dee` intact and reports the skipped WAV conversion. No FFmpeg binary is bundled, and no source game files are modified.

The export is a lossless master of FFmpeg's decoded Bink frames and audio samples, suitable for viewing, editing and upscaling. The 32-bit float audio choice preserves the Bink decoder's floating-point samples; the first test with FLAC reduced those to 24-bit and was discarded. Bink is already lossy, so this cannot restore information discarded by the game's source encode. These MKVs are not drop-in Bink replacements: repacking or replacing the game's movies still needs separate format and runtime validation. The feature was added 2026-10-17; installed-source inventory and dimensions above were measured at `<local-path> - TLE/Game/data/smo`.

### What the Core header reader claims, and what it deliberately does not

`Gizmo86.Core/Media/BinkReader.cs` reads the header directly, so a browser row can say what a
file is without any external tool. Two claims in an earlier draft of that reader were wrong, and
both produced numbers that looked entirely reasonable, which is why they are recorded here:

| Field | Draft's claim | What the files hold |
| --- | --- | --- |
| offset 20 / 24 | width and height repeat in the upper 16 bits, mask them off | plain dwords. `smo/001.smo` is 640x480, `smo/002.smo` is 512x448, all 68 `.dee` are 4x4. Masking turned 4 into 262,148. |
| offset 32 | frame rate | 100 for `smo/001.smo` and 1 for the `.dee` files. FFprobe measured 29.97 and 15. |

The dimension claim failed because it was reasoned from the specification rather than read off
the files, and it survived the first live test only because that test asserted against the
reader's own output. The frame-rate claim failed the same way: 323 frames at 100 fps is 3.2
seconds, a plausible-looking answer for a clip FFprobe says is 10.78 seconds.

So the reader publishes **width, height, pixel format, frame count, file size and component
count**, and publishes **no duration at all**. `Duration` is permanently null. A missing length
costs a list row some information; a wrong length costs the user their trust in every other
number nearby.

Confirmed on 2026-10-02 by `LiveBinkFacts` against the installed game: all 68 `.dee` and six
`.smo` files begin `BIKi`, every dimension lands between 1 and 4095, and no description contains
"fps".

## Sources and repeatable evidence

- Installed bytes and full per-file probes: `artifacts/research/stage2-external-media.json` (ignored by git).
- Python WAV verification uses the standard library [wave reader](https://docs.python.org/3.12/library/wave.html).
- Bink header fields and recognition bounds checked against [FFmpeg's Bink demuxer](https://raw.githubusercontent.com/FFmpeg/FFmpeg/master/libavformat/bink.c).
- Example commands: `ffprobe -v error -show_streams -show_format -of json <file>` and `ffmpeg -v error -xerror -i <file> -f null -`.
- Probe/comparison recipes are saved under `scripts/research/`. They read source and references and write JSON in their working directory.
