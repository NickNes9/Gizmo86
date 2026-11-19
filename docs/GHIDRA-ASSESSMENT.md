# Ghidra assessment for Pitfall

2026-10-09. Repository, official documentation and selected source inspected only. No installation, configuration, executable import, analysis run, build or app-code changes.

## Recommendation

**Use Ghidra as a candidate primary static-analysis workspace for PC Pitfall, independently of REA.** REA supplies an optional agent/CLI interface; Ghidra supplies the underlying executable analysis. Direct Ghidra is also a fallback if REA's packaged Windows x86 bridge is unavailable.

Ghidra offers disassembly, decompilation, graphs and scripting on Windows/macOS/Linux, with interactive and automated workflows. The repository is Apache-2.0 licensed; distribution includes separately licensed components. [Official repository](https://github.com/NationalSecurityAgency/ghidra), [README](https://github.com/NationalSecurityAgency/ghidra/blob/master/README.md), [licenses](https://github.com/NationalSecurityAgency/ghidra/tree/master/licenses).

## Concrete PC suitability

Source inspection confirms the language definition `x86:LE:32:default`, including the Windows/Visual Studio compiler specification. The PE loader parses executable headers, image base and sections. These are the appropriate architecture/format capabilities for Pitfall's PC EXE; importing our exact binary successfully has not been demonstrated in this inspection. [x86 definitions](https://github.com/NationalSecurityAgency/ghidra/blob/master/Ghidra/Processors/x86/data/languages/x86.ldefs), [PE loader](https://github.com/NationalSecurityAgency/ghidra/blob/master/Ghidra/Features/Base/src/main/java/ghidra/app/util/opinion/PeLoader.java).

Ghidra's native x86 support must be distinguished from REA's narrower experimental Windows provider admission. The REA release caveat in [REA-ASSESSMENT.md](REA-ASSESSMENT.md) does not imply Ghidra cannot analyze 32-bit applications.

The official latest-release URL resolved to **12.1.4** when inspected. Moving master README now requests JDK 25; this is not evidence that every released version requires that JDK. Choose a stable release compatible with the selected REA bridge if used, and follow that release's packaged Java requirements. Prefer the official prebuilt release over building the large source tree. [Release observed](https://github.com/NationalSecurityAgency/ghidra/releases/tag/Ghidra_12.1.4_build), [master README](https://github.com/NationalSecurityAgency/ghidra/blob/master/README.md).

## CLI-first workflow

Release-specific source confirms 12.1.4 declares Java minimum/compiler 21, with no maximum in application.properties. This reconciles the newer master README's JDK 25 recommendation with REA's documented 12.1.x/JDK 21+ lane; use the actual chosen distribution's requirements. [12.1.4 properties](https://github.com/NationalSecurityAgency/ghidra/blob/Ghidra_12.1.4_build/Ghidra/application.properties).

The Headless Analyzer supports importing or processing project binaries, pre/post analysis scripts, explicit processor/compiler choices, time and CPU limits, and log output. `-readOnly` controls saving program changes to the project; it is not a filesystem sandbox for arbitrary scripts. Persistent projects can retain analysis, while read-only passes can query an existing project. Keep project access sequential because an open GUI project can block headless use. [Official headless guide](https://github.com/NationalSecurityAgency/ghidra/blob/master/Ghidra/RuntimeScripts/support/analyzeHeadlessREADME.md).

Proposed outputs: bounded function assembly/pseudocode, caller/reference lists, inferred structure layouts and a report with executable hash, image base, Ghidra version and analysis settings. Store explicit confidence/unknowns alongside each inference. Use reviewed scripts and copied binaries; do not generate a whole-game C dump as the default workflow.

## How this helps our actual work — proposed applications

| Investigation | Useful analysis | Proof boundary |
| --- | --- | --- |
| Scripts | Find readers, opcode dispatch and operand consumption | Derive semantics against multiple native payloads; Ghidra does not automatically decompile Pitfall bytecode |
| Rig/animation | Trace resource loaders, associations, transform updates and interpolation | Validate skeleton, weights, timing and playback against data/runtime |
| Levels/GBD/SML | Find consuming functions, record traversal and resource references | Names and guessed structures are leads, not format specifications |
| Startup image/menu underline | Inspect candidate producers and their callers | Actual rendering owner still requires targeted capture |
| Cheats/inventory | Trace action tables, dispatch, grant/use functions | Validate state, trigger semantics and recovery before shipping controls |
| Later modding | Understand loading/validation expectations | No-change round trip, encoding parity and disposable in-game acceptance still required |

Decompiler output is reconstructed pseudocode, not recovered original source. Optimization, indirect dispatch and missing types can obscure behavior. Annotated database types and names are analyst claims unless supported by stronger evidence. Static analysis does not show which path ran in a live scene, and changes to a Ghidra database do not automatically patch or modernize the game.

## Proposed plan adjustment

Use the same bounded pilot as REA-P0–P3, with a direct-Ghidra alternative; do not create a second overlapping investigation:

1. Later authorized readiness session: identify any existing installation/database before installing anything; select/pin a compatible stable release. Keep the installed game untouched.
2. Import a copied, hashed PC EXE and compare one already measured function. Confirm architecture, compiler convention and image base; distinguish file offsets, RVAs and live virtual addresses.
3. Reuse community annotations/database only after matching executable identity and address mapping. DaveUltra/ptle's existing Ghidra reference is a starting lead, not blanket authority.
4. Preserve a local project for reusable analysis. Decide whether direct headless scripts are sufficient or REA reduces repeated agent work. Choose one unresolved startup/UI or script-dispatch question and stop after reporting the evidence.
5. Runtime validation stays a separately authorized disposable-copy task. Debugger setup, game patches, REA registration and asset parsers are outside this review.

No Gizmo runtime dependency is needed. Keep proprietary binaries and large databases outside committed source; commit small research reports and safe analysis scripts only when later authorized. Console/Wii analysis is a separate loader/architecture question and is not established by this PC review.

## New DaveUltra PC database — 2026-11-16

The user supplied a newer `PTLE Ghidra PC.gzf`, identified as DaveUltra's. A
hash-verified copy is in ignored `artifacts/research/ghidra/daveultra-ptle-pc/`;
the original download was retained. It is a packed Ghidra program database
whose outer metadata names `PITFALL The Lost Expedition.exe`. This file's
36,747,390-byte size and SHA-256 differ from the older archived database
recorded in `EXE-REBUILD-RESEARCH.md`, so identity must be checked before
reusing labels or addresses. See
[`research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md`](research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md)
for provenance, safe-use limits and the targeted Gizmo crosswalk plan.

Ghidra 12.2 and its portable Java 25 runtime were used to import DaveUltra's database into an isolated project. The program is x86 PE32 with image base 00400000, 22,762 functions and 157,659 symbols. The GZF's embedded executable SHA-256 is 9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbea. It does not match the installed game's SHA-256 (1EEF7C5CE53072068F6BB6A624F1B6A4711D6DD6F703DA52D5449A38C54DCB0F); targeted code-byte comparison also failed for sampled health/inventory functions. Use its labels and call chains as static leads only. The database exposes useful ResourceArchive lookup, QuickData level-description, inventory grant, action-bitfield, and HUD function names, but it has not yielded a verified runtime or ARC parser change. See [DaveUltra Ghidra database notes](research/DAVEULTRA-GHIDRA-PC-DATABASE-2026-11-16.md) for the crosswalk and evidence limits.

The official Ghidra 12.2 release is patched for the packed-GZF memory-allocation issue and requires Java 25. The portable tools and imported project are kept under ignored artifacts; no system-wide installation or PATH change was made.