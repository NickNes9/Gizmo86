# Game asset and function lookup

Use the generated lookup before investigating a Gizmo or Pitfall feature. Search it for the feature name, likely script call, model, shader, texture, or resource ID first. If its recorded archive hashes differ from the game data being investigated, rebuild the lookup against that data directory before relying on it.

## Build and search

From the Gizmo86 repository root:

~~~powershell
$data = 'D:\Games\Pitfall - TLE\Game\data'
$lookup = '.\artifacts\research\game-asset-lookup\asset-function-lookup.json'

dotnet run --project .\src\Gizmo86.Cli -- lookup build $data --out $lookup
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup shadow
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup SetBeastShadowRadius scripts
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup harryshadow shaders
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup Nicole models
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup RisingStrike scripts
dotnet run --project .\src\Gizmo86.Cli -- lookup search $lookup SmashStrike scripts
~~~

Search checks script names, disassemblies, resolved calls, strings, and the full embedded engine-function table; shader definitions and texture layer references; model names and material-to-shader-to-texture links; and texture names/IDs. Results include concise excerpts and resource IDs. The category argument is optional and accepts scripts, shaders, models, or textures.

## What the index contains

The JSON records the source directory and SHA-256, size, and name of scripts.arc, models.arc, shaders.arc, and textures.arc. It also fingerprints the embedded ScriptTables.json function catalog. It includes:

- Every script entry, its decoded disassembly, named calls, string table, and whether the disassembler marked it partial.
- Every known engine function signature, indexed by table and function number, including entries unused by the installed scripts.
- Every shader entry, its structured definition, and each layer's texture ID and resolved texture name where available.
- Every model entry, parsed geometry counts, skinned-part count, and each material's shader and texture links.
- Every texture entry's name, stored ID, and size.

Game scripts are compiled data. Gizmo's disassembler makes their instructions and resolved calls searchable, but this is not original editable source code. Shader entries are structured definitions, not HLSL source. Unresolved IDs remain visible in the index rather than being guessed.

## Feature investigation routine

1. Search this lookup for the feature and candidate engine calls or resource names.
2. Inspect the matching decoded entries and the relevant Gizmo parser or runtime hook to establish what the archive evidence means.
3. If the feature has no readable static reference, document that result and use a bounded live trace to identify the missing runtime link.
4. Keep the index fingerprinted to the exact game archives used and regenerate it after those archives change.

This routine prevents repeated full-archive browsing while keeping static evidence separate from live-game behavior.

## Item-grant runtime lead

The decoded table lists `HarryAddInventoryItem(resource)` and the preserved PC mod source intercepts its game-owned call at `0x4E9E51`, routing the object and resource hash through `CollectItem`. This is a game-thread grant path, not a callable address for Gizmo. See [PC item and move codes](PC-ITEM-CODES.md#game-owned-item-grant-hook) for the next investigation.

## Other player-state clues

HarryTogglePowerGloves(int) is present in the embedded function table and appears in story scripts; the preserved EIHarry.h declares m_powerGloves at derived player offset +0x19B4. The user identifies this as Super Harry, which can punch pillars in the final boss fight; Gizmo now exposes a separate experimental toggle, pending live verification of its effect and script side effects. The user thinks Fast Runner is Dash; the a03-fast_runner_init_override script assigns a move animation through SetMoveAnim but does not expose an independent unlock flag.

For the idol counter, table 6 / functions 340 and 371 decode as SetHarryIdolCount(int) and IncHarryIdolCount(). Only the increment function appears in the decoded s58-treasure grab script. The counter’s visible HUD owner and update call are still unresolved; see [idol HUD refresh research](RUNTIME-IDOL-HUD-REFRESH.md).

## Purchased player-move lead

The embedded function table includes `IsHarryRisingStrike()`, `HarryBlockAction(string)`, and `HarryUnBlockAction(string)`. A scan of scripts that call the block/unblock functions found these action-string candidates: `look`, `items`, `strike`, `sling`, `superrun`, `empty`, `pickaxe`, `tnt`, `view`, `crouch`, `sneak`, `all`, and `raft`. The current disassembly does not resolve the copied stack arguments well enough to assign every string to a specific block or unblock call; treat these as candidates, not a verified one-to-one map. This action API is separate from the user-provided global movement-bitfield excerpt (roll, look-behind, sneak, item draw, dash, attack, jump); that excerpt's platform and PC runtime correspondence are unverified. The table also contains `HarryTogglePowerGloves(int)`. For the source-backed player fields and live-test status, see [PC item and move codes](PC-ITEM-CODES.md#pc-player-move-unlocks).

## On-screen hint message source trail

A focused read of the PC script and QuickData entries identified the swim hint copy and its script lifecycle:

- `a100_hint_swim_fast` contains `QueueDialogHint(string)` at instruction 0036 (offset `0xF6`, table 6/function 352). The same script record carries `ESDResource 0x211B74FC` and the key `a100 swimming fast hint` in its initial data.
- `a100_hint_swim_stop` contains `DismissDialogHint(string)` (table 6/function 353) and the same resource/key. `a100_hint_swim_kill` also contains a dismiss call. The disassembler does not yet trace every copied stack operand back to its source value, so this documents the matching call/key evidence rather than a full VM execution trace.
- The PC `quickdat.arc` entry `ui` contains the ASCII key at byte offset `0xEB93` and the UTF-16LE message template at `0x1F412`: `<justify align=center>Press<prompt cmd=SWIM>rapidly to swim fast!`. This is the game’s own message, with a SWIM prompt token instead of a hard-coded key name.

The key and wording are now identified from the game files. The QuickData structure is not decoded, so the key-to-value binding has not been verified by parsing its record references. A safe Gizmo-triggered route to queue or display the hint during gameplay is also still unknown; the script VM function ID is not an external callable address.

## Player action block/unblock call-site inventory

The script lookup found these callers of the two table 6 functions:

- `HarryBlockAction(string)` (function 332): `o01`, `o02`, `o03`, `o04`, `o05`, `a02`, and `s58_start_raft`.
- `HarryUnBlockAction(string)` (function 333): `o01_exit`, `o02_exit`, `o03_exit`, `o04_exit`, `o05_exit`, `a02-level_exit`, `s58`, `s58_exit`, `s58-exits51b`, and `s58_raftdone`.

The compiled callers contain the action-string candidates listed above, including `look`, `strike`, `items`, `superrun`, `crouch`, `sneak`, `sling`, `pickaxe`, `raft`, and `tnt`, plus group-like values `all`, `none`, `empty`, and `view`. These are literal values found in scripts that call the functions. Since the current disassembly does not resolve every copied stack operand into the string passed at each call, it does not prove a complete action-to-function mapping or identify exact bit masks. Keep these candidates separate from the global movement bitfield until a source or runtime trace connects them.
