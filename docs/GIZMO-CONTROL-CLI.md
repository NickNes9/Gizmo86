# Gizmo 86 control CLI

> These commands target the legacy desktop host and its named-pipe server.
> The current Windows playtest app uses the WinForms host, which does not expose that server.
> For current builds, use Game → Cheats, Game → Inventory, and Memory → Game Log.

The CLI can control the running desktop app from scripts or a JSON file. Start Gizmo 86 first; commands are sent over a local named pipe restricted to the current Windows user, then handled by the same settings, cheat, launch, and exit code as the desktop UI.

The CLI is published at `artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe`. From PowerShell, these commands work from the repository root:

```powershell
$gizmo = '.\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe'
& $gizmo control status
& $gizmo control validate '.\gizmo-settings.json'
& $gizmo control apply '.\gizmo-settings.json' --launch
```

`status` reports the selected executable, whether it is running, pending settings, selected character and speed cheats, current level/position telemetry, and speedrun timer state. `validate` checks and prints a JSON file without connecting to Gizmo or changing anything. `apply` applies the fields present in the file. `--launch` asks Gizmo to launch the game after the settings and cheat selections are accepted. `launch` refuses to start a second game process, and `stop` uses Gizmo's immediate Exit Pitfall action.

Example `gizmo-settings.json`:

```json
{
  "installRoot": "D:\\Games\\Pitfall - TLE - disposable",
  "settings": {
    "resolution": "1280x720",
    "videoScaling": "Stretch",
    "presentation": "Windowed",
    "fovScale": 1.0,
    "skipIntro": true,
    "modernHudCorners": true,
    "showFpsCounter": false,
    "distance": 50,
    "graphics": {
      "enableFog": true,
      "enableDistanceClipping": true,
      "highQualityModels": true
    }
  },
  "cheats": {
    "character": "StClaire (retarget test)",
    "speed": "Custom",
    "speedPercent": 400,
    "bottomlessCanteen": false,
    "hyperpunch": false,

    "pitfall1": false,
    "pitfall2": false
  },
  "launchAfterApply": true
}
```

Every setting and cheat is optional. Omitted values keep the current Gizmo selection. The legacy `cheats.stinkBombs` field is accepted for older JSON files but ignored; use `control inventory add/remove stink-bomb` instead. `installRoot` accepts the game folder or its parent folder. Resolution is `"native"` or a width/height string such as `"1280x720"`. Video scaling is `Fit`, `Crop`, or `Stretch`; presentation is `Windowed` or `BorderlessFullscreen`. Distance is 1–100 and FOV scale is 0.5–2.0. Cheat character names must exactly match a character option shown in Gizmo. Speed presets are Normal (100%), Super Slow Motion (33%), Slow Motion (50%), and Fast Motion (150%). Set `speed` to `Custom` and `speedPercent` to any integer from 10 to 1000 to choose a custom rate; `speedPercent` can also be supplied alongside a preset.

When the game is open, changing `cheats` sends one batched update through Gizmo's live cheat path. Settings that change the display helper are rejected while Pitfall is running. Gizmo's current ownership check, rollback, and process-path checks still apply.

If the desktop app is not running, the CLI prints a connection error. Start Gizmo 86 and rerun the command.

## Change keyboard and gamepad bindings

Bindings can be supplied as sparse slot-to-value maps under `settings`. Slot numbers are the
zero-based controls rows shown in Gizmo. Omitted slots keep their current values; only labelled
rows can be changed. Gizmo merges the edits into the current full tables and applies them through
the same captured settings transaction and rollback used by the Controls page.

```json
{
  "installRoot": "D:\\Games\\Pitfall - TLE - disposable",
  "settings": {
    "keyboardBindings": {
      "0": 18,
      "8": 59
    },
    "gamepadBindings": {
      "8": 0,
      "10": -1
    }
  }
}
```

Keyboard values are DirectInput scan codes; `-1` means unbound and `0` means not assigned. The example values are `E` and `F1` under the shipped defaults; `control apply` checks the current table and rejects duplicate keyboard assignments. Keyboard slot 17 is exposed as **Menu Back** because the user confirmed its old Space binding triggered Back. Set it to `-1` to prevent Space from invoking menu Back; the gamepad's slot 17 is still preserved as unlabeled.
Gamepad values use the game's measured input codes: `1`–`10` are axes `LX`, `LY`, `LZ`, `PVX`,
`PVY`, `RX`, `RY`, `RZ`, `S1`, `S2`; `11`–`30` are buttons 1–20; `0` means `(none)` and `-1`
means unbound. The user's Configuration Utility screenshot and saved `gp0_*` values cross-match
this table. Keyboard assignments must be unique across labelled actions. Unlabelled rows 17
keyboard slot 19 and gamepad slots 17 and 19 cannot be edited and remain as currently loaded. A settings change is rejected while
Pitfall is running. `control validate` checks the JSON structure without applying it; `control
apply` also checks slots, values, and keyboard uniqueness against the loaded binding tables.

For a safe test and restore, run `control status` before editing and save its
`details.keyboardBindings` and `details.gamepadBindings` maps. Status reports the values currently
loaded in Gizmo, including any unsaved editor changes, and omits unlabelled rows. After changing one
slot, restore it by putting that slot's saved number into the
same sparse JSON map and running `control apply` again. For example, to restore keyboard slot 8,
use `"keyboardBindings": { "8": 57 }` if the saved status showed 57 for slot 8. This keeps the
restore focused on the changed labelled row.

## Read and change gameplay inventory

With Gizmo 86 connected to the intended Pitfall install, use:

```powershell
& $gizmo control inventory read
& $gizmo control inventory add canteen
& $gizmo control inventory remove canteen
& $gizmo control inventory selector unlock
& $gizmo control inventory selector auto
```

The supported item IDs are `canteen`, `sling`, `torch`, `shield`, `gas-mask`, `raft`, `pickaxes`, `tnt`, and `stink-bomb`. Read/add/remove require the matching verified PC executable and initialized gameplay. Add/remove reread all ownership flags first, then queue Pitfall's own inventory routine through the verified game-thread helper and return ownership/quick-slot readback. `OWNED_NO_SLOT` means Pitfall accepted ownership but the item did not enter one of its four quick slots; gameplay use and save/transition persistence still need a live check. Stink Bomb uses a source-derived ninth-row candidate; its live ownership and wheel behavior remain unverified. The helper manages its internal lookup gate from ownership. The legacy `cheats.stinkBombs` field is ignored so later cheat batches cannot overwrite item ownership.

Published 2026-10-21: these commands are included in the rebuilt CLI and desktop release folders. Gameplay use, wheel assignment, equipped removal, and persistence still need live acceptance. The UI remains available for the same operation.

`inventory selector unlock` enables the verified item-choice gate for the current Pitfall process, even before the five-item progression point. `inventory selector auto` clears that override and reapplies the five-ordinary-item rule immediately. Both require stable gameplay and the matching verified helper; the response reports the gate value read back from Pitfall. Restarting Pitfall also clears the session-only override. This control is implemented in the candidate but still needs a live wheel-access and add/remove acceptance run.

## Read, watch, or set health from the CLI

While Gizmo and the supported Pitfall PC game are running in initialized gameplay, read the live health and canteen values, set health current/max, or watch health memory without writing to the game. The set operation first reads the current pair and preserves both live canteen values, then uses Gizmo's verified resource writer and requests a guarded HUD refresh. It validates the executable and game process and reports the actual values read back. A successful memory write does not mean the visible maximum meter refreshed; the current LifeMeter refresh path is skipped when its provider is null.

The read-only health watch takes a starting read and samples current/max health about every 100 ms for a bounded duration. It defaults to 2 seconds; an optional duration from 1 to 10 seconds can be supplied. Use it immediately after changing only maximum health in Gizmo to determine whether the game retains or overwrites that maximum while separately observing the HUD.

    & $gizmo control health read
    & $gizmo control health watch 2
    & $gizmo control health set 1 1
    & $gizmo control health read

Current health must be from 0 through the maximum; Gizmo accepts maximum health 1–10. The 2026-10-23 helper trace sampled 1/1 in game memory, then later sampled 1/2; the user reports that 1/1 was not achievable in the visible game. Treat 1 HP as unconfirmed until a timed readback shows it persists. The visible maximum meter may stay stale or redraw away from its normal HUD position; see [health HUD findings](RUNTIME-HUD-TRACE.md#health-maximum-edit-and-detached-bars-2026-10-23).
## Read current level and player position

With Gizmo 86 connected to the supported PC game, request one guarded, read-only snapshot:

```powershell
dotnet run --project .\src\Gizmo86.Cli -- control telemetry read
```

The JSON response includes `currentLevel` as the validated ERLevel resource CRC, `currentLevelName` from the retail CRC/name table, `idolCount` when available, and `harryPosition.x/y/z` from the preserved EIPlayer position field. The reader requires the exact supported executable, initialized gameplay, the verified player actor, and the ERLevel vtable; it rechecks the actor and level pointers before returning. The position and level changes still need live comparison against a known movement path. While Pitfall is open, Gizmo samples telemetry every 100 ms with an overlap guard and exposes the latest values in `control status`.

## Speedrun timers

The global clock and per-level visit splits can be controlled from the CLI. They count only while a matching Pitfall process has fresh `CurrentLevel` telemetry. Each observed level entry appends a split; returning to a level adds a new visit. Timer state and history are saved in Gizmo's `Settings/speedrun-timers.json`, independently of the game save.

```powershell
dotnet run --project .\src\Gizmo86.Cli -- control timer status
dotnet run --project .\src\Gizmo86.Cli -- control timer global enable
dotnet run --project .\src\Gizmo86.Cli -- control timer global disable
dotnet run --project .\src\Gizmo86.Cli -- control timer global clear
dotnet run --project .\src\Gizmo86.Cli -- control timer splits enable
dotnet run --project .\src\Gizmo86.Cli -- control timer splits disable
dotnet run --project .\src\Gizmo86.Cli -- control timer splits clear
```

Use `all` instead of `global` or `splits` to operate on both. `status` returns the cumulative elapsed time, current enabled states, current level, and ordered per-visit splits. These commands are available in the current source build; rebuild the CLI and desktop app before using them from a packaged release. The three-second telemetry freshness window and level-load behavior need live accuracy testing. See [speedrun timer details](RUNTIME-TIMER-FEASIBILITY.md).

## Show a custom gameplay message

The CLI can queue a user-written message over the selected Pitfall window, then clear it immediately:

```powershell
dotnet run --project .\src\Gizmo86.Cli -- control message 'Press [space] rapidly to swim fast!' 8
dotnet run --project .\src\Gizmo86.Cli -- control clear-message
```

The duration is optional (default 6 seconds; accepted range 1–30). Messages are limited to 240 characters and display only while the selected Pitfall process is foreground. The desktop app and CLI must both include this change. The `dotnet run` examples use the current source tree; republish the existing packaged CLI and desktop app before using the feature from a release package. See [custom message behavior](RUNTIME-CUSTOM-ONSCREEN-MESSAGES.md).

## Search the game asset and function lookup

The CLI can build and search the reusable script, shader, model, and texture index:

~~~powershell
dotnet run --project .\src\Gizmo86.Cli -- lookup build 'D:\Games\Pitfall - TLE\Game\data' --out '.\artifacts\research\game-asset-lookup\asset-function-lookup.json'
dotnet run --project .\src\Gizmo86.Cli -- lookup search '.\artifacts\research\game-asset-lookup\asset-function-lookup.json' shadow
dotnet run --project .\src\Gizmo86.Cli -- lookup search '.\artifacts\research\game-asset-lookup\asset-function-lookup.json' SetBeastShadowRadius scripts
~~~

The optional final argument limits results to scripts, shaders, models, or textures. See ASSET-FUNCTION-LOOKUP.md for indexed fields and the source-first investigation routine.
