# Gizmo86 release status — 2026-11-14

## Current Windows candidate

- Candidate: artifacts/candidate-builds/release-candidate-20261114-runtime-baseline-r1
- Desktop app: artifacts/candidate-builds/release-candidate-20261114-runtime-baseline-r1/Desktop/Gizmo86.exe
- CLI: artifacts/candidate-builds/release-candidate-20261114-runtime-baseline-r1/CLI/Gizmo86.Cli.exe
- Package README and verification steps: candidate README.md and ACCEPTANCE-PLAN.md
- Build identity and hashes: candidate build-manifest.json
- Source base: main, commit 31e8f62d9ce4; the checkout was already dirty. This package therefore includes the working-tree changes that existed at publish time. No source changes were staged or committed during packaging.

### Separate runtime-performance experiment

- Candidate package: `C:\Users\Nick\Documents\ChatGPT\Personal Projects\Gizmo86-runtime-on12-candidate-20261114-r2\package\Gizmo86`
- Desktop app: `...\Desktop\Gizmo86.exe`
- Acceptance sheet: `...\ACCEPTANCE-PLAN.md`
- This is an isolated test package based on the release candidate above. It replaces only the packaged x86 D3D9 proxy with the compiled runtime r2 helper. The helper contains the VSync pacing adjustment and the inventory ownership diagnostic used to investigate the last-item wheel visibility report. Native D3D9 remains the default; D3D9On12 is enabled only by the optional sidecar.
- Proxy SHA-256: `A06BD7FF7AD5730530161C415B75C212F48D6ED76463EB37BA88FCD42422AC0A`.
- Compile and package hash match are confirmed. Pitfall launch, automated tests, frame-rate measurements, and D3D9On12 acceptance have not been performed. This experiment is not the accepted release build.

## Build state

The self-contained Windows x64 Desktop and CLI publishes succeeded. The trace-free 32-bit D3D9 helper compiled and was included for the 32-bit game. The native helper is i386 by design; Gizmo's x64 architecture does not change Pitfall's architecture.

Automated tests were not run. Pitfall was not launched, so this candidate has not passed live gameplay acceptance. See the candidate acceptance plan for a single-run checklist.

## Runtime status

The earlier 15–16 FPS view-dependent regression was isolated to Gizmo's cached HUD replay hook path. The optimized trace-free path restored the user's reported stable 60 FPS, and the user later confirmed widescreen HUD behavior without the old 4:3 jump. This is a user-reported acceptance result for the tested location/profile, not a guarantee for every scene.

Jira G86-35 is now Done, scoped specifically to that accepted camera-dependent regression. The separate 165 Hz/VSync-off issue remains open as G86-85. The runtime capture helper selects the actual Pitfall process name and records the executable path/hash, loaded module base, and community entity-update RVA-to-VA lead with its ETL and one-second per-thread CPU CSV; `scripts/summarize-pitfall-thread-samples.ps1` summarizes CPU time by capture phase. The helper now offers a non-elevated `-CpuOnly` mode if WPR permissions prevent ETW capture. Microsoft documents that WPR error `0xc5585011` can occur when the shell is not elevated, so that is a plausible explanation of the earlier failure, not a confirmed diagnosis. WPA/GPUView/PresentMon were not found in the usual locations; no new capture exists yet, so no new engine-thread or GPU-bottleneck conclusion is claimed.

A read-only binary comparison found the supported executable and the disposable copy differ in one byte: the supported copy has Large Address Aware enabled, while the disposable copy has it cleared. On 64-bit Windows that changes the x86 process address-space limit from 2 GB to 4 GB. This is a memory-headroom/stability variable, not an FPS fix; the profiler records the game path and SHA-256 so captures can be compared against a fixed executable.

The archived PC Ghidra notes now provide a candidate profiling lead: a world entity-update loop at `PTLE+0x227EB0` calls per-entity ticks indirectly through vtables. This is not yet mapped to the supported executable or confirmed as a bottleneck. The next valid CPU trace should inspect those stacks after verifying the runtime address mapping; no gameplay update loop has been patched or parallelized.

165 Hz remains unresolved: the user reported VSync-on at 165 Hz stayed at 60 FPS, and VSync-off caused severe stalls. The next safe comparison uses VSync ON and 60 FPS. Do not use the VSync-off/high-cap profile for acceptance.

## Current focus

UI work is paused per the user's instruction. The active engineering focus is Pitfall runtime stability, Present/update cadence, modern Windows compatibility, and evidence-led threading research. See RUNTIME-MODERN-SYSTEMS-PLAN-2026-11-14.md, RUNTIME-THREADING-RESEARCH.md, and RUNTIME-PERFORMANCE-RESEARCH.md.
