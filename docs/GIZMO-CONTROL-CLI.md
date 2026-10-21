# Gizmo 86 control CLI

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
    "stinkBombs": false,
    "pitfall1": false,
    "pitfall2": false
  },
  "launchAfterApply": true
}
```

Every setting and cheat is optional. Omitted values keep the current Gizmo selection. `installRoot` accepts the game folder or its parent folder. Resolution is `"native"` or a width/height string such as `"1280x720"`. Video scaling is `Fit`, `Crop`, or `Stretch`; presentation is `Windowed` or `BorderlessFullscreen`. Distance is 1–100 and FOV scale is 0.5–2.0. Cheat character names must exactly match a character option shown in Gizmo. Speed presets are Normal (100%), Super Slow Motion (33%), Slow Motion (50%), and Fast Motion (150%). Set `speed` to `Custom` and `speedPercent` to any integer from 10 to 1000 to choose a custom rate; `speedPercent` can also be supplied alongside a preset.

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

Keyboard values are DirectInput scan codes; `-1` means unbound and `0` means not assigned. The example values are `E` and `F1` under the shipped defaults; `control apply` checks the current table and rejects duplicate keyboard assignments.
Gamepad values are DirectInput button numbers 0–19; `-1` means unbound. A gamepad value of `0`
explicitly selects button 0 (commonly A), although an existing stored zero can also represent an
unassigned slot. Keyboard assignments must be unique across labelled actions. Unlabelled rows 17
and 19 cannot be edited and remain as currently loaded. A settings change is rejected while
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
```

The supported item IDs are `canteen`, `sling`, `torch`, `shield`, `gas-mask`, `raft`, `pickaxes`, and `tnt`. Read/add/remove require the matching verified PC executable and initialized gameplay. Add/remove reread all ownership flags first, then queue Pitfall's own inventory routine through the verified game-thread helper and return ownership/quick-slot readback. `OWNED_NO_SLOT` means Pitfall accepted ownership but the item did not enter one of its four quick slots; gameplay use and save/transition persistence still need a live check. Stink Bombs are excluded because no PC inventory item grant route has been established for them.

Published 2026-10-21: these commands are included in the rebuilt CLI and desktop release folders. Gameplay use, wheel assignment, equipped removal, and persistence still need live acceptance. The UI remains available for the same operation.

## Read current level and player position

With Gizmo 86 connected to the supported PC game, request one guarded, read-only snapshot:

```powershell
dotnet run --project .\src\Gizmo86.Cli -- control telemetry read
```

The JSON response includes `currentLevel` as the validated ERLevel resource CRC and `harryPosition.x/y/z` from the preserved EIPlayer position field. It also includes `currentLevelName` from the retail CRC/name table. The reader requires the exact supported executable, initialized gameplay, the verified player actor, and the ERLevel vtable; it rechecks the actor and level pointers before returning. The position and level changes still need live comparison against a known movement path. While Pitfall is open, Gizmo samples these fields once per second and exposes them in `control status`.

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
