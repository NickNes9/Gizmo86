# Split-screen and multiplayer feasibility

Research date: 2026-10-21. No multiplayer implementation or second player has
been verified in the PC build or Gizmo helper.

## Current evidence

The project’s runtime tooling reads and updates one player actor. Existing
input research traces the game’s keyboard/controller polling, but it does not
show a second independent player, controller state, camera, or HUD. The source
and notes reviewed so far contain no split-screen or networking path. This
supports “unproven”; it does not prove that the engine cannot be extended.

The decoded script corpus and the public function metadata describe game
scripts, but no script-level multiplayer API has been identified. This should
not be interpreted as proof that no lower-level engine route exists.

## Scale and research gate

Local split-screen would require a second player actor with independent input,
character state, camera/viewports, collision/update ownership, HUD separation,
and lifecycle/save handling. If the engine insists on singleton player or
camera state, that likely requires invasive engine hooks. Online play adds
state synchronization, authority, latency handling, and game-version
compatibility.

Before building a feature, inspect the PC executable’s actor, camera, and
controller creation/update paths for a dormant second-player mechanism. A
positive finding should identify a reproducible code/data path and allow a
disposable two-controller prototype. If no such path is found, record the
required engine changes before treating co-op as a feasible roadmap commitment.

## Provenance

- `docs/RUNTIME-CURRENTLEVEL-AND-POSITION.md` — current single-player runtime
  telemetry scope.
- `docs/RUNTIME-INPUT-TRACE.md` — keyboard/controller polling investigation.
- `docs/RUNTIME-U09-HUMANOID-RIG-COMPATIBILITY.md` — current actor-specific
  retarget helper context.
- Repository source review only; no game launch and no runtime mutation.
