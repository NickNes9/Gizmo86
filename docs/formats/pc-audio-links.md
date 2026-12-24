# PC audio identities, cues and playback — 2026-10-05

## Before and after

Loose Geb files had hexadecimal names with no readable aliases. PCM playback was wired, but sounds.arc definitions and audiostr.arc references were treated as non-audio payloads. Bink media was identified, not playable. The installed game and collection were read-only throughout this work.

Now the browser/tree and search expose normalized display aliases for uniquely matched Geb/Dee identities (underscores become spaces, repeated whitespace collapses). Original filenames, archive names and IDs remain unchanged. The audio selector offers each cue's referenced clips individually; it does not simulate random choice, layering, pitch/volume curves or other engine effects.

## Resource tables

Source: `<local-path> - TLE/Game/data`, original installed PC release.

| Source | What it contains | Preview source |
| --- | --- | --- |
| Geb/*.geb, 2061 files | RIFF/WAVE PCM | Direct PCM playback |
| samples.arc, 2084 entries | Xbox IMA ADPCM with a game header | Matching Geb first; archive decode when absent |
| sounds.arc, 1813 entries | Named sound-cue definitions | Sample identities embedded in each cue |
| audiostr.arc, 68 entries | Four-byte reference metadata | Dee file named by entry StoredCrc |
| Dee/*.dee, 68 files | Bink container, typically4x4 video plus audio | First audio stream decoded through installed FFmpeg |

2059 sample IDs match Geb filenames. 25 samples lack loose Geb files; two loose files named cdcdcdcd/ffffffff are not mapped to sample names. Placeholder/ambiguous identities are never given guessed names. All68 AudioStreams IDs match Dee files. For example, audiostr `scene 66 mx`, ID0009ab59, resolves to Dee/0009ab59.dee. The four-byte archive payload is not PCM and must not be played as such.

Third-party decoded q698zc files are corroborating references, not an automatic fallback: sample name matching yields2061 matches,23 unmatched archive names and39 extra WAV names; streamed corpus65 exact matches among68 archive names. Similar-looking names do not establish identity or waveform parity.

## Sound cue schema established across every entry

All1813 payloads start with **six zero bytes**, followed by the lowercase ARC entry name twice, each NUL terminated. Let L be the embedded name length; body begins at8+2L. Tail length is85+24*(N-1), where N is the number of sample references. Little-endian u32 sample IDs occur at body+64+24*k, k=0..N-1. Remaining fields are uninterpreted.

All3301 reference slots resolve to samples.arc StoredCrc values, covering2084 distinct sample IDs. Do not join a cue's own StoredCrc to sample StoredCrc: only334 identities overlap, and that is not the actual relationship. Example scene10leechline2 has cue ID001a020f but references sample6fba25c8 (`10_LEECH_07`) at byte106. bushninjaanimfall_2 references a058d7f7 (`4-PunchChin_8`) and6879fe63 (`BushNinjaVox_88`). Parser rejects unknown shapes/IDs rather than guessing.

## Embedded sample header and WAV wrapper

All2084 samples conform to:

| Offset | Field |
| --- | --- |
|0|u32 compressed data length, exactly payload length minus29|
|4|duplicate sample rate|
|8..27|20-byte WAVEFORMATEX including2-byte extension|
|8|u16 tag0069 (Xbox IMA ADPCM)|
|10|u16 channels:2082 mono,2 stereo|
|12|u32 sample rate:11025,16000,22050 or44100|
|16|u32 average byte rate: **(sampleRate /64 integer division) * blockAlign**|
|20|u16 blockAlign:36 mono,72 stereo|
|22|u16 bits per sample4|
|24|u16 extra size2|
|26|u16 samples per block64|
|28|opaque byte0 (2003 entries) or1 (81); meaning unresolved|
|29 onward|block-aligned compressed samples|

Initial proposed byte-rate formula multiplied before dividing and failed220 entries. Real-data verification corrected the integer-operation order; no validation was relaxed to hide the mismatch.

PcSampleWave preserves fmt bytes8..27 and data29 onward in RIFF/WAVE, with fact frame count derived from full blocks. This is wrapping, not decoding or repacking the archive. Installed FFmpeg identifies and decodes the wrapper as adpcm_ima_xbox. Mono, stereo and both opaque-byte values were sampled. Two available-Geb comparisons have equal decoded lengths and correlation above0.99999, with small nonzero PCM differences (peak11/16); do not claim bit-exact codec parity. A third-party same-name WAV differed significantly and is not a golden.

## Implemented validation and limits

CLI harness in `<local-path> Projects/gizmo-audio-smoke` calls the actual Core resolver/wrapper and Desktop decoder. Results:1813 cues,3301 references,2084 valid wrappers, **all25 missing-Geb samples decoded and all68 streamed tracks decoded** to nonempty PCM. The26 missing loose reference slots represent25 distinct samples. Representative stream scene66mx: stereo44000Hz,7991040 PCM bytes,45.403636s. Missing sample19-SneakersSoftwood_7:14080 PCM bytes/7040frames at16000Hz,0.44s. Packet/container duration estimates are not the decoded PCM duration.

Decoder uses locally installed FFmpeg; it is not bundled or downloaded. Finds app tools/ffmpeg.exe, PATH or existing Gyan WinGet installation. Missing codec yields visible status. It selects the first audio stream, skips video, converts to16-bit PCM while retaining rate/channels, uses unique temporary files and cleans up; selection cancellation stops its owned decoder process. Caps128MiB input, output near256MiB and two-minute decode. Oversized output is rejected, not advertised as a complete clip. Source audio/archive files remain untouched.

FFmpeg stream selection/codec arguments follow its [official documentation](https://ffmpeg.org/ffmpeg.html). This stage verifies mapping and decoding through CLI, not audible device playback or full UI interaction. No unit suite, game launch, mods or source file renames. Publish the corrected Windows EXE and refresh both established publish paths.

Release/win-x64 self-contained single-file Desktop publish succeeded, and the canonical artifacts EXE plus the former bin/Release publish EXE were refreshed together. Window title: `Gizmo 86 — Audio preview (2026-10-05)`. No commit/push. Existing current scene controls are retained.
## PC sample, cue and stream WAV export — 2026-11-29

The desktop Export dialog and CLI include WAV output for selected `samples.arc` entries, embedded Samples records in a selected `datasets.arc` bundle, each confirmed `.geb` clip referenced by a selected sound cue, and linked `.dee` audio streams decoded through a locally installed FFmpeg. The original raw entry remains controlled by the separate original-bytes option. CLI `--formats raw,wav` (or `--formats wav`) uses the same `PcSampleWave` wrapper and local-FFmpeg Bink audio decoder as the desktop app. Sample entries use the guarded `PcSampleWave` wrapper; cue links must resolve through the measured identity index. Unsupported headers, unresolved links, or missing FFmpeg report a conversion note rather than guessing. Conversion identifiers are recorded in the optional manifest.

Prior build evidence: the solution compiled successfully. Against the installed PC files, `19-SneakersSoftwood_7` exported as a 3,989-byte raw record and a 4,020-byte WAV; FFprobe identified Xbox IMA ADPCM, mono, 16 kHz. `004 icepickwinlose` exported five embedded sample WAVs; a representative wrapper was identified by FFprobe as the same codec. These checks exercise the CLI path shared with the desktop exporter; the desktop dialog itself was not opened. Original game files remained read-only.

The 2026-11-29 source update moved the bounded Bink audio decoder into Core and connected it to both desktop and CLI export. Cue-linked `.geb` files are validated as WAVE before copying. `.dee` Bink audio is sent through the local FFmpeg decoder and must return supported PCM WAVE before an artifact is recorded. This source change has not been built or run; no new runtime claim is made.

### Preview decoding coverage — source review, 2026-11-29

The Files preview also routes PC `samples.arc` records through the same local
FFmpeg path: `PcSampleWave` first validates and wraps the Xbox IMA ADPCM payload
as RIFF/WAVE, then `AssetMediaTransport.LoadAudioAsync` detects its non-PCM
format and decodes it to PCM for the waveform and transport. Direct `.geb`
files that are already PCM play without that conversion; cue and stream entries
resolve their linked sample or `.dee` resource before preview. This closes the
source path for every identified PC audio family used by the browser. It does
not add native playback of the compressed formats, nor does this source review
replace a later desktop playback check.

The desktop waveform now also supports drag scrubbing: it pauses once at drag
start, updates the playhead and linked video preview while dragging, then starts
playback from the release point. Losing mouse capture before release cancels the
pending playback start. This is a source-only UI change; audible playback and
pointer behavior have not been checked in a running build.

## PC cue and stream metadata JSON — 2026-11-16

Export As and the CLI now offer optional Text reports for the existing bounded
readers across scripts, shaders, particles, character rigs, animations, sound
cues and audio-stream references. The `.txt` output is the same explanatory
view as the Files Text tab; original bytes remain available separately.

Export As and the CLI also offer optional JSON sidecars for `Sounds` and
`AudioStreams`. A cue sidecar contains the archive entry identity and its
ordered, measured sample references (sample identity, exact sample name, and
relative `.geb` path). An audio-stream sidecar contains the original payload
length and hex bytes, plus the mapped `.dee` identity/name/path when the local
identity index resolves it. The stream payload is explicitly metadata; Gizmo
does not label it as audio or claim its four-byte meaning is known. Raw ARC
entries remain selectable independently. CLI form: `--category Sounds
--formats raw,json` (or `AudioStreams`).

Representative installed exports verified: `scene10leechline2` linked sample
`6FBA25C8` (`10_LEECH_07`) to `Geb/6fba25c8.geb`; `scene 66 mx` linked
identity `0009AB59` to `Dee/0009ab59.dee` and preserved payload `0e000000`.
Both raw and JSON artifact hashes matched their export manifests, and both
referenced loose audio files exist. Outputs were written outside the game
install under `<local-path> Projects\gizmo-pc-audio-cue-json-20261116`
and `...\gizmo-pc-audio-stream-json-20261116`. Desktop visual acceptance was
not performed.
