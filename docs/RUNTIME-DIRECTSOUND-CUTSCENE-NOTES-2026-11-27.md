# DirectSound and cutscene crash notes — 2026-11-27

## What the supplied images show

The first image shows the PC game's DirectSound initialization: it calls `DirectSoundCreate8`, requests cooperative level `3`, releases the device if that call fails, then passes the global DirectSound pointer to the Bink sound setup routine. This is a lead, but it does not show the returned HRESULTs or prove that a failure at this point causes the reported cutscene crashes.

The second image is Gizmod 0.3.0 reporting that cleanup call site `0x679A5A` would have crashed for channels 26 and 24. In the preserved PC executable analysis, the relevant channel tables initialize 48 entries (`0..47`), so 24 and 26 are in range. The cleanup helper itself lacks an upper-bound check, which remains a potential hardening concern for an out-of-range index, but these two reported values do not demonstrate that case.

## Local crash evidence

Windows Error Reporting has two Pitfall dumps from 2026-11-23 with the same `0xC0000005` access violation at executable address `0x005073BA` (RVA `0x001073BA`). The captured exception is a read from address `0x270`. The dump's frame chain goes through the game's local `d3d9.dll` and Pitfall code; the captured frames do not include `DSOUND.dll` or `binkw32.dll`.

Those dumps are real crash evidence, but they predate these supplied screenshots and are not tied to a cutscene or the same run. They must not be used to conclude that the current cutscene crash is caused by DirectSound. The local Bink DLL's `BinkOpenDirectSound` path also has a branch for a null DirectSound parameter, so the unconditional handoff after device failure is not, by itself, proof of a null dereference in Bink.

## Current conclusion and provenance

The screenshot's DirectSound lead is recorded for later, as requested. No audio or game binary has been patched. A confirmed fix needs a crash record from the affected cutscene run (exception code, fault address/module, and contemporaneous stack), plus the DirectSound creation/cooperative-level results from that same run. Do not change the cooperative level or channel cleanup based only on channels 24 and 26.

Static PC addresses refer to the preserved analysis image documented in [`RUNTIME-R00B.md`](RUNTIME-R00B.md#recovery-and-provenance), based at `0x00400000`. The two local WER records and dumps were read without modifying them. Microsoft documents `DirectSoundCreate8`'s HRESULT/device result and `SetCooperativeLevel`'s expected window/level behavior: [DirectSoundCreate8](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee416762%28v%3Dvs.85%29), [IDirectSound8::SetCooperativeLevel](https://learn.microsoft.com/en-us/previous-versions/windows/desktop/ee418049%28v%3Dvs.85%29). The diagnostic mod is [DaveUltra's PTLE repository](https://github.com/DaveUltra/ptle).
