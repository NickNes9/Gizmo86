# Gizmo extension boundary research — 2026-11-24

## Scope

This is a design note only. It does not add a loader, execute third-party code, change game
archives, or install a package. The goal is to identify the smallest extension boundary that can
grow from Gizmo's existing package and runtime code without giving packages arbitrary access to
the PC game process.

## What exists today

- `Gizmo86.Core.Packages` reads and writes `.TNT` ZIP packages. The package schema carries a
  supported-game fingerprint, content-addressed asset payloads, dependency/conflict labels, and
  optional runtime-settings text. Payload hashes and package paths are validated. The package
  format is app-managed; the Pitfall executable is not known to read `.TNT` directly.
- `Gizmo86.Core.Gameplay.GameplayEventLedger` records typed observations with stable IDs, UTC
  timestamps, level/visit context, subject, quantity, and diagnostic details. Duplicate event IDs
  are rejected. This is a usable host-owned event surface, not an extension callback API.
- The native helper uses build-specific guards and process-bound IPC for selected built-in
  operations. Its function addresses, state transitions, and shared-memory channels are owned by
  Gizmo. No package currently registers native hooks or arbitrary operations.

## Recommendation

Keep `.TNT` as a declarative data package. An eventual extension system should let a package add
validated data to host features, while the desktop app and native helper retain control over every
operation that touches Pitfall.

Good first extension payloads are map annotations, randomizer profiles, asset replacement recipes,
and event/stat display definitions. A package may describe a request for a built-in capability,
but the host must validate the request against a fixed, versioned allowlist and the selected game
fingerprint. Unknown capabilities should be displayed as unsupported and ignored; they must never
become implicit commands.

Do not load DLLs, native libraries, executable scripts, or arbitrary bytecode from `.TNT` in this
boundary. Avoid package-provided memory addresses, function signatures, hook patches, and raw game
memory writes. Those would turn an ordinary data package into code execution inside a fragile,
32-bit game process, bypassing the current build guards and user-visible safety checks.

## A narrow future contract

If a data-only extension is approved later, the contract should have:

1. A distinct `extensionType` and explicit schema version, separate from the existing asset package
   schema.
2. A required game fingerprint and named data capabilities; no executable entry point.
3. A host-owned registry that validates each capability and payload before the UI exposes it.
4. Size, count, path, and identifier limits, plus deterministic ordering and rejection of duplicate
   identities.
5. Explicit user enable/disable state and a clear explanation of unsupported or mismatched data.
6. A host-owned adapter that maps accepted declarative data onto existing Gizmo features. Any
   runtime action still goes through the same guarded game-thread request path as built-in UI.

This keeps extension data useful even when the game is closed: map overlays and randomizer profiles
can be authored and inspected offline. It also gives Gizmo room to add a capability later without
promising a general plugin ABI now.

## Open design questions

- Should data extensions share the `.TNT` container, or use a new extension type within it? The
  current package manifest is oriented around replacement assets and does not type runtime data.
- Which host features should be first-class extension data: maps, randomizer rules, event displays,
  or asset recipes? Avoid a generic key/value bag until concrete consumers exist.
- Should package signatures be required for distribution, or should the UI clearly label all
  unsigned local packages? No signature scheme is implemented or selected here.
- How should extension versions compose with the game's executable/archive fingerprint and the
  host application's capability version? These should be separate fields rather than one opaque
  version string.

## Evidence and status

This recommendation is derived from the checked-in package types/reader/writer and gameplay event
ledger. It is architecture guidance only, not proof of a complete trust boundary. No loader,
installation workflow, signature verification, dynamic loading, build, or runtime test was performed.
