# U05 research — engine switches and actions

2026-10-07. Status: research-only; no app/UI changes.

## Established boundaries

- The engine imports no registry/configuration write API at all
  (`GetProcAddress`/`RegQueryValueExA` read-only evidence,
  `docs/GAME-RUNTIME.md` §14, §18).
- The historical action ordinals (120/134 and the 76–135 range) were
  **withdrawn** (`docs/RUNTIME-R00.md`, `docs/RUNTIME-R00B.md`); the
  engine's action names exist but have no validated IDs, no validated trigger
  path, and no proven persistent state.
- `SKIP_ALL_INTRO_SCREENS` is currently an R09 research candidate with no
  validated trigger/binding/dispatch.

## What U05 requires before any toggle ships

1. A same-session module+region capture from a disposable copy; the
   2026-10-05 map's protection/ownership labels are invalid
   (`docs/RUNTIME-R00B.md`).
2. For each candidate toggle: an enable operation, a disable operation,
   observed state readback at runtime, and recovery to the prior state.
3. Any exposed control reports its real semantics: persistent toggle,
   momentary command, or unavailable. Named-but-unexposed entries carry a
   concise reason in the UI.

## Current app behavior (correct for now)

`GameSettingsViewModel.EngineActions` is bound from
`GameSettingsVocabulary.EngineActions`, which carries `null` ordinals and
`null` meanings until a launcher trace or same-session capture proves them.
The dialog shows these rows as informational only. No switch is fabricated.

## 2026-10-12 startup-skip request

The 2026-10-13 cold-launch-to-CREDITS trace records successful Bink opens for six PC `.smo` movies, correcting the earlier claim that no startup video payload exists. Which clips belong exclusively to startup is still unverified, as is the `SKIP_ALL_INTRO_SCREENS` dispatch. Gizmo has not added a skip control or config key. Correlate movie owners/selectors with startup and menu state, then verify a startup-only bypass through the normal completion path while leaving credits and in-level story cinematics unaffected.
