# U08 — Read-only memory watch

**Status: two-system UI implemented; monitoring is opt-in and off by default. The next live actor comparison remains open.**

Gizmo 86 has a dedicated **Memory Watch** workspace page with two separate systems:

Memory Watch starts **off**. Its page toggle controls process detection, memory reads, and attachment.
Turn it on before launching Pitfall to capture an automatic launch baseline; turning it off stops
polling and active scanning, cancels a baseline capture in progress, and waits for a manual snapshot
already underway before detaching. Saved snapshots remain available for comparison while monitoring
is off.

- **Real-time scanner:** Start, Pause and Stop controls. Start scans once per second, Pause suspends
  the scan while keeping the process attached, and Stop ends live scanning while leaving manual
  snapshots available. It re-enumerates committed readable ranges on every scan, so newly allocated
  ranges are included when first observed. New ranges appear with `NEW` as the previous value.
- **Snapshots:** while Memory Watch is enabled, the app detects a single running Pitfall process and
  captures its launch baseline automatically. **Take snapshot** saves another full memory state on
  demand. When multiple Pitfall
  processes are present, select the intended copy and start the scanner or take a snapshot to attach
  to it. The snapshot page lets the user choose any two saved states and compare them.

The comparison lists changed four-byte cells, known names and saved labels, and summarizes readable
bytes added or removed between captures. Saved snapshots and their metadata remain available after
the game or app closes. The live scanner and snapshot capture use the same read-only process handle;
neither system writes to Pitfall.

## What a session records

The **Clear all logs** button asks for confirmation, then removes Gizmo-managed session folders from
the portable logs directory, Gizmo86's AppData logs directory, and the earlier AppData MemoryWatch
directory. Memory Watch must be fully stopped first. The button keeps the log-folder README, saved
memory labels, game settings, and CLI output directories.

Each new desktop session gets its own directory below `logs` beside the portable `Gizmo86.exe`.
When the app runs from the package's `Data` folder, it writes to the sibling package root. If that
folder cannot be written, it falls back to `%LOCALAPPDATA%\Gizmo86\logs`. Existing sessions from
the earlier `%LOCALAPPDATA%\Gizmo86\MemoryWatch` location remain available in the comparison list.
The CLI uses its `--out` root. A session directory contains:

- `session.json`: process ID/name/path, executable SHA-256, module base, baseline coverage, table
  source and confidence, and the memory-read permissions requested.
- `baseline.memory.gz`: initial bytes from each captured region, encoded as repeated little-endian
  `u64 address`, `u32 byte count`, and that many bytes, wrapped in gzip.
- `baseline.snapshot.json`: timestamp, name, executable identity and coverage for the automatic or
  attached baseline.
- `snapshot-*.memory.gz` plus matching `snapshot-*.snapshot.json`: manually requested full states
  and their labels. Each capture is a sequence of reads, not an atomic freeze.
- `events.jsonl`: baseline summary, one scan summary per poll, detailed changed cells, and labels
  applied while the session is open.

Gizmo also writes game-affecting app actions into this same `events.jsonl` file as `gizmo_action`
events. These include changed cheat selections, settings Apply, game launch/exit, and launch-time or
live cheat application. Each event has a UTC `at` timestamp, action stage and outcome, target game
path/PID when known, and requested values. The `correlationId` is shared by the start and completion
entries for one apply or launch operation. Actions made just before the game is detected are held
until the matching process session attaches, then copied after its automatic baseline; their
timestamps preserve when the Gizmo action actually happened. Turning Memory Watch off discards
still-pending actions. Settings Apply records the saved configuration, while live
cheat Apply records the process-memory operation and its service result. The scanner remains
read-only and writes its `scan` and `change` events alongside these app actions. Turn Memory Watch on
to record the combined timeline.

The scanner opens the process with `PROCESS_QUERY_INFORMATION` and `PROCESS_VM_READ`; it never
requests process write or operation rights. It walks the 32-bit address range and captures all
committed readable regions. Guarded and inaccessible regions are skipped; byte and region coverage
and whether the full x86 address walk completed are reported. A process can change during the scan, so the baseline is a sequence of reads rather
than an atomic freeze. The live comparison keeps the uncompressed baseline in memory, so additional
RAM use is approximately the number of readable bytes; the compressed baseline is also written to
the session folder.

The UI polls about once per second. The live scanner compares aligned four-byte cells and writes up
to 5,000 detailed changed cells per scan. Each summary preserves the total changed-cell count and
the number of omitted details when the cap is reached. A cell observed changing at least four times
is marked frequent and hidden by default; it remains in the session log. This reduces renderer and
animation churn in the live list without pretending those bytes did not change.

Snapshot comparison streams the two gzip files in address order, keeping only a pair of blocks in
memory at once. It reports changed cells plus byte counts for ranges readable in only one snapshot;
the visible detail list is capped at 5,000 rows. A snapshot records the readable ranges at that
moment, so it can detect newly readable or no-longer-readable regions even if they appeared between
real-time scans.

For CLI use, run:

```powershell
Gizmo86.Cli.exe memory watch --table "C:\Users\Nick\Downloads\PitFall - The Lost Expedition.CT" --wait
```

The command waits for a process whose name contains `Pitfall`; `--exe` can select a particular
executable path/name. `--interval-ms` changes the poll delay, `--out` chooses the session root, and
`--show-noisy` prints repeated changes in the console. Ctrl+C stops capture.

## Known-address matching and labels

The user supplied `C:\Users\Nick\Downloads\PitFall - The Lost Expedition.CT` (2,017,061 bytes,
SHA-256 `D57B368D4C73FA90BE558B288135B481B47498C150A8F0BBEF093765F98DEA3A`). The file was parsed
as XML data only; Cheat Engine was not opened and table scripts or hotkeys were not executed. The
table has direct module-relative fields and pointer chains. Gizmo imports direct `.exe+RVA` entries
and their displayed names, but skips pointer chains until the chain semantics and read widths have
been validated. These names are community candidates: the table has no target executable hash.
The reader was run against the supplied file and imported 17 direct labels while identifying 25
pointer chains to leave unresolved. It matches a table entry only when its module filename matches
the running executable.

User labels are saved below `%LOCALAPPDATA%\Gizmo86\memory-labels.json`, keyed to the executable
hash and module-relative address where possible. A manually named address outside the main module
is saved by absolute address; heap addresses can move between runs, so those labels are useful
evidence but are not proof that a later process uses the same field.

The pinned [Avasam Dolphin Memory Watch file](https://github.com/Avasam/ptle-tools/blob/177a47c1a06eb75ffc70e2fc36c6d79c5aec16f7/Dolphin%20Memory%20Watches%20(DMW)/Pitfall%20-%20The%20Lost%20Expedition%20(US).dmw)
is for the GameCube US version running in Dolphin. Its `0x8045D9xx` speed and cheat fields are
emulated GameCube addresses and are deliberately not matched against the PC process. Keep the
PC Cheat Engine table and GameCube DMW as separate platform catalogs.

## Successful live capture

On 2026-10-14, Gizmo captured the installed PC game with one automatic launch baseline and eleven manual snapshots after the user's eleven cheat entries. The read-only session, executable fingerprint, corrected snapshot labels, changed bytes and resulting code-to-resource trace are recorded in [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md). The user reported all eleven codes succeeded, and each code's persistent byte flag appears in the corresponding whole-process snapshot.

This validates live process attachment, automatic baseline capture, manual snapshots and offline comparison on one PC executable. It does not establish repeatability across builds or identify the loaded gameplay actor. Each snapshot is a sequence of reads, not an atomic freeze. The twelve compressed captures in this session occupy about 1.58 GB on disk; large full-process sessions need an explicit retention policy before they accumulate.

## Limits and next live check

The observer remains read-only. A single successful session is not proof that every process/build or long-running scan behaves identically. The current character capture was taken on the title screen, so it records selector flags but not the actor instance after loading into a level. The next useful runtime observation is the clean default-Harry versus Nicole comparison described in the U08 analysis. Record actor +0x104, +0x12C, +0x130, +0x1B4 and +0x2F4, plus the resource pointer contents.

Do not turn the observed resource keys into memory writes or a general model selector until a controlled run confirms the actor and companion-resource lifecycle. Keep PC executable RVAs separate from GameCube/Dolphin addresses.

## Verification

The solution build and focused snapshot-comparison tests passed when the feature was implemented. In the 2026-10-14 live run, Gizmo created the launch baseline and eleven manual snapshots from PID 14884 using query/read access only. The user reported all eleven codes were accepted. No build or automated test was rerun for this research update.
