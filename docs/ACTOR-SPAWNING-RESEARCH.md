# PC actor spawning and morphing research

Updated 2026-11-29. This review uses Gizmo's existing PC script tables and caller index. It does not use Ghidra or alter the game.

## What the installed script catalog establishes

- `SpawnParticle`, `SpawnEmitter`, `SpawnEmitterFromEvent`, `SpawnEmitterFromInstance`, and `SpawnLimpetEmitter` are effect/emitter operations. They are not character or enemy factories.
- `AddInstanceToPlatform` attaches an existing instance to a platform. Its name does not establish creation or ownership of a new instance.
- The script opcode named `Create` constructs a typed value for the script VM. The script-format notes explicitly distinguish this from creating a game object.
- The script `b05_spawn_native_ambushers` calls `SetInstanceFlags`; this is evidence for activating/configuring level instances, not for allocating arbitrary new actors.
- The catalog's `RespawnBeast` entries describe a beast lifecycle operation, but do not provide the arguments, world-registration contract, or safe generic factory path needed to create an arbitrary class.
- Gizmo already has a separate, user-confirmed Local Map path to teleport Harry to existing Explorer and Shaman instances. That route is suitable for warp-to-target behavior only; it does not imply that cloning or morphing those instances is safe.

## Implementation boundary

The current script corpus and Gizmod feature names do not establish a generic actor constructor for retail PC. Calling an effect spawner, script VM `Create`, or platform attachment as if it were an actor factory would risk corrupting the world object list. Actor spawning and live character morphing therefore remain unimplemented; existing-NPC teleport remains available as its own operation.

## Evidence required before adding a native spawn action

1. Identify a retail-PC constructor/factory that accepts the desired class or resource and allocates the complete instance.
2. Trace how its result is registered with the active level, collision world, entity list, render data, and script context.
3. Determine ownership, destruction, and level-unload cleanup so repeated spawns do not leak or leave stale pointers.
4. Capture one known-good native spawn and one despawn/respawn cycle, then implement a narrowly typed, game-thread request with process and level identity checks.
5. Keep morphing separate: identify the player's supported character-change path, including model, rig, animation, collision, inventory, cutscene actor and restore behavior.

Until those contracts are established, Gizmo should report spawning/morphing as unsupported instead of offering a button that can only be guessed from resource names.

## Caller review — 2026-11-29

The full 3,584-script PC caller census contains five `RespawnBeast(resource)` calls, in four scripts:

| Script | Nearby behavior | What it establishes |
|---|---|---|
| `A62-Summon_Mini_Me` | Composes the `PuscaMinion` resource name, enables flags, calls `RespawnBeast`, then immediately sets the instance state to `pusca minion.wait`. | A script can re-activate a named Pusca minion in its authored encounter context; it does not show arbitrary class allocation. |
| `b15_begin_new_round` | Checks a resource with `BeastIsNotDeadOrDying` before `RespawnBeast`; the stack includes the `BeastNativeZombie` class name and authored encounter resources. | This is a round reset/reuse path for an encounter beast. |
| `b15-nativezombiebeginrun` | Checks the named `Marker Native Zombie Start`, calls `BeastIsNotDeadOrDying`, respawns, restores flags, reads the marker position, then sets the beast position. The pattern occurs twice. | The level already owns a named zombie and marker; the script reuses the zombie and relocates it to an authored point. |
| `b15_break_breakable` | Breaks a named Havok breakable, calls `RespawnBeast` on a resource from the same script context, then restores flags and beast spline/state/position data. | The helper name can cover respawning a pre-existing scripted instance; it is not evidence that it constructs a fresh object. |

Across the embedded PC engine-function table, the only names matching generic spawn/create/instantiate/respawn patterns are the emitter/particle functions, `AddInstanceToPlatform`, `RespawnBeast`, and the script VM `Create` opcode. The caller contexts show that `RespawnBeast` operates on resource identities already present in scripted encounter state. This narrows its useful scope to a possible **reactivate existing authored beast** command; before exposing even that, the native function's null/dead/unloaded behavior and world-registration semantics still need proof. It is not a safe foundation for arbitrary NPC, item, or player creation.

Evidence source: the archived full call census and its `fresh-lookup.json` script disassemblies under `artifacts/research/archive/2026-11-28/root-experiments/gizmo-function-census/`. Static typed stack notes are used only where present; the resource hash `0x79759A04` in the Pusca call does not match a readable ARC key, so its exact runtime target remains unknown. No call was invoked in-game and no native memory was changed.
