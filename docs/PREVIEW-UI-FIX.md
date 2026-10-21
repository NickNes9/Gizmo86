# Preview UI correction — 2026-10-05

## Before

User reported the published EXE lacked render-mode controls and audio playback. Source had a render-mode ComboBox whose ItemsSource contained PreviewRenderModeItem objects while SelectedItem bound to PreviewRenderMode enum; selection values were incompatible. Model controls sat below the preview in a horizontal row that could overflow a narrow inspector. AudioPlayer existed but no catalog selection, controls or lifetime wiring used it. Two published paths contained different output types; the canonical artifacts output and bin/Release publish copy could show different builds.

Additional defects: pan used an uninitialized base scale; wireframe mode still filled triangle interiors, making it a shaded model with edges. Script research completion was incorrectly attributed to QuickBMS archive/index work.

## After

- Enum-valued, explicit TwoWay mode selector now above the preview in a wrapping toolbar. Textured/Shaded/Wireframe, Fit/Reset and Show helpers/Helpers only are visible for structured model surfaces. Drag/pan/zoom hint stays visible. Fit button resets orbit, pan and zoom; pan scale follows model bounds and displayed image size.
- Wireframe writes triangle depth without solid colour fill, then depth-aware triangle edges; off-screen lines are clipped before stepping. Modes and helper toggles keep camera state. Helper classification remains shader-name heuristics, not a decoded collision system.
- Catalog selections load supported PCM RIFF/WAVE into an audio view model. Play/Pause, Stop, seek slider and elapsed/duration/status are wired. Selection changes and window close stop/dispose playback. Bink media gets an explicit unavailable state, not a playback claim.
- Text inspection shows valid UTF-8 text or ASCII string candidates with offsets from its bounded4096-byte prefix. Binary script opcodes are not decoded; this is not recovered source.
- Window title identifies this build as `Gizmo 86 — Preview controls (2026-10-05)`.

## Publish and acceptance

Canonical EXE: `artifacts/archive/legacy-publish-20261020/Desktop/win-x64/Gizmo86.Desktop.exe`. Published Release/win-x64 with self-contained=true, PublishSingleFile=true, IncludeNativeLibrariesForSelfExtract=true and DebugType=none. The former bin/Release/net10.0/win-x64/publish EXE is refreshed with the same executable for compatibility. Native libraries extract automatically at runtime; optional game runtime shim remains a separate component. Standard scripts/publish.ps1 still produces a folder build; this correction uses the explicit single-file publish command.

Desktop publish succeeded. No test suite or new tests were run. Visual control operation and audible playback acceptance remain pending on the updated executable; earlier reported test counts do not prove these bindings worked. WAV format-choice export, Bink playback, script disassembly, rigs and animation playback remain open. Installed game and collection untouched. No commit/push.
