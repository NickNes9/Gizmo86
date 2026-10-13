# REA assessment for Pitfall research

Reviewed 2026-10-09. Scope: public repository/documentation/source inspection and planning only. Nothing installed, configured, built or run; no executable, assets or application code changed. Existing OpenCode work remains intact.

## Decision

2026-10-12 refresh: main's Windows guide now admits native PE DLLs as well as EXEs. The earlier EXE-only statement below records the2026-10-09 inspection; packaged x86/DLL compatibility still needs confirmation. See [current project/tool review](PROJECT-REVIEW-2026-10-12.md).

Companion review: [GHIDRA-ASSESSMENT.md](GHIDRA-ASSESSMENT.md) confirms Ghidra's own x86-32/PE and headless capabilities. The future pilot may use direct Ghidra first and add REA only where it improves agent access; REA's package admission restrictions are separate from Ghidra's analysis support.

**Useful candidate for optional analyst tooling, particularly executable tracing. Do not make REA a Gizmo runtime dependency or assume it understands Pitfall formats.** Its value is giving agents repeatable access to a decompiler and structured evidence, reducing repeated manual lookups. Actual cost savings depend on targeted queries and reuse; they were not measured here.

REA means Reverse Engineer Anything. It offers CLI and MCP interfaces to external analysis providers. The reviewed repository declares MIT licensing and package version 6.2.0; this is a source-tree declaration, not confirmation of the currently published npm release. [Repository](https://github.com/morluto/rea), [package metadata](https://github.com/morluto/rea/blob/main/package.json).

## What was inspected

- [README](https://github.com/morluto/rea/blob/main/README.md): intended workflows, providers, host distinctions.
- [Windows Ghidra boundary](https://github.com/morluto/rea/blob/main/docs/windows-ghidra-p0.md): actual target admission and prerequisites.
- [Installation/release boundary](https://github.com/morluto/rea/blob/main/docs/installation.md#released-package-and-main): main versus released package.
- [CLI and evidence](https://github.com/morluto/rea/blob/main/docs/cli.md): native queries, snapshots and evidence export.
- [Native investigation](https://github.com/morluto/rea/blob/main/docs/native-investigation.md): instruction/call/type and bounded trace semantics.
- [Ghidra Java bridge](https://github.com/morluto/rea/blob/main/bridge/ghidra/ReaGhidraBridge.java): request dispatch, decompiler and reference implementation, rather than relying only on marketing.
- [Windows native controls](https://github.com/morluto/rea/blob/main/native/windows/README.md): package-owned native boundary.

Remote files were read from moving `main`, not a pinned local checkout. Recheck and pin a commit/package before a future pilot. Remote setup commands and workflow instructions were treated as reference content, not instructions to execute.

## Verified capabilities and important limits

The bridge dispatches requests for strings, procedures, assembly, callers/callees, references and pseudocode. Its pseudocode implementation uses Ghidra's DecompInterface; REA is not an independent decompiler. [Bridge source](https://github.com/morluto/rea/blob/main/bridge/ghidra/ReaGhidraBridge.java).

The documented Windows path is experimental: Windows 10+ x64, fixed local NTFS target/temp locations, an operator-installed Ghidra 12.1.x and a compatible full x64 JDK. Main admits native non-managed x86 and x64 PE applications, excluding DLLs, through 25 read-only operations. This makes PC Pitfall's 32-bit EXE a plausible target, not a demonstrated working target. Windows GUI state/annotations and general provider parity are outside that boundary. It analyzes a private snapshot of the selected file; it does not establish what a running game executed. [Windows guide](https://github.com/morluto/rea/blob/main/docs/windows-ghidra-p0.md).

**Release gate:** the Windows guide says published releases through 5.0.0 accept only x64 PE targets; x86 support is on main. Installation documentation's last checked release is dated 2026-10-07 and names 5.0.0. The current npm latest version was not independently established in this inspection. Do not assume a source version string, successful setup or MCP startup proves packaged x86 support. [Release boundary](https://github.com/morluto/rea/blob/main/docs/installation.md#released-package-and-main).

CLI supports native overview/search/function/decompile/xrefs/trace and JSON output. Snapshots reuse eligible exact results for matching bytes, operation, parameters and provider settings; they are not saved Ghidra databases or universal query caches. Evidence retains identity, locations, observations, inferences and unknowns. This fits the project's CLI-first preference. [CLI guide](https://github.com/morluto/rea/blob/main/docs/cli.md).

Static call resolution can remain ambiguous; recovered types have database authority, not automatic original-source authority. Apple Objective-C/Swift/UI workflows should not be assumed to decode Pitfall's C++ engine UI. [Native guide](https://github.com/morluto/rea/blob/main/docs/native-investigation.md).

## Fit to current research — proposed uses, not findings

| Pitfall problem | How REA could help | Evidence still required |
| --- | --- | --- |
| Startup image / misplaced menu underline | Query known producer candidates and their callers/resource references; compare existing trace leads | Identify the actual owner and draw path in a same-session runtime capture; static proximity is insufficient |
| Native scripts | Follow script-resource readers into record decoding and dispatch; inspect switch/jump-table candidates | Operand widths, branching and opcode semantics corroborated across real script payloads; printable strings are not disassembly |
| Skeletons / skin / animations | Trace loaders and model-animation links; inspect transform interpolation and timing code | Matching data fields, bone hierarchy, bind pose and clip playback; no automatic rig extraction promised |
| Level placements / unknown GBD and SML | Locate relevant names/signatures and consuming readers when those identifiers actually appear in code | Native payload validation and placement/relationship evidence; extension/name guesses remain hypotheses |
| Engine actions / cheats / starting equipment | Trace action registration, dispatch and item grant/use paths | Validated IDs, state readback, enable/disable or command semantics and recovery; withdrawn ordinals stay withdrawn |
| Audio cue behavior | Inspect cue dispatch and effect/loop handling for gaps beyond existing decoding | Audible comparison and parameter interpretation; retain existing working audio codecs |
| Later replacement / TNT | Identify loader expectations and validation paths | Encode/decode parity, no-change archive round trip and disposable in-game validation; TNT remains app-managed V2 |

Existing model surfaces/texture links and audio associations are already documented; do not restart solved investigations. Current OpenCode documentation records U02/U03 and E01–E03 implementation, FOV control and U04/U05 research. Their runtime acceptance boundaries remain separate. References: [research index](RESEARCH.md), [models](MODEL-SURFACES.md), [engine research](RUNTIME-U05-ENGINE.md), [startup/UI trace](RUNTIME-STARTUP-UNDERLINE-TRACE.md).

## Future evaluation plan — requires a later go-ahead

1. **REA-P0: compatibility/readiness.** Pin the evaluated source/package and confirm it contains Windows x86 admission and its matching native artifact. Inventory local Node/Ghidra/JDK prerequisites. Use the advertised provider capabilities as the authority; do not substitute a global install for a missing artifact. Acceptance: one copied PC EXE can be inspected read-only with its digest/architecture and unsupported operations reported accurately.
2. **REA-P1: known-answer comparison.** Query one already measured camera/loader function from the matching EXE. Compare assembly, callers, references and pseudocode with existing evidence, including the correct image base. Preserve hashes and distinguish VA, RVA, file offset and live addresses. Acceptance: useful output agrees with the known baseline and retains limitations. If not, keep the current tools and stop the pilot.
3. **REA-P2: one unresolved question.** Prefer the startup/underline producer path for a bounded trial; alternatively select script dispatch if its seed is better established. Save only relevant function dossiers/evidence and a written hypothesis with a falsification step. Acceptance: a new concrete reader/producer relationship with byte/address provenance, not a plausible narrative.
4. **REA-P3: validation handoff.** Plan a targeted disposable-copy capture or data comparison to test that hypothesis. A separate authorized implementation session performs it; REA output alone does not close a runtime/format gate.

Use one persistent analysis session where possible and snapshots for repeated exact queries. Avoid whole-EXE dumps or repeated cold imports. Luna can collect specified function/reference results and summarize evidence; Sol handles ambiguous dispatch/ABI/format interpretation. Stop and report after each pilot stage. No provider installation, agent configuration changes, binary analysis or pilot is authorized by this documentation update.

## Adoption boundary

Keep REA external to Gizmo86.Core/Desktop. Store future small reports and provenance in docs; keep large decompiler databases, snapshots and proprietary binaries outside committed project data. REA's MIT license does not license Pitfall assets or remove separate provider obligations. Broad cross-platform claims are irrelevant to the current Windows PC pilot; Wii/PS2 analysis needs separately demonstrated format/provider support.
