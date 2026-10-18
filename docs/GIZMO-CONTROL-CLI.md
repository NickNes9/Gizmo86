# Gizmo 86 control CLI

The CLI can control the running desktop app from scripts or a JSON file. Start Gizmo 86 first; commands are sent over a local named pipe restricted to the current Windows user, then handled by the same settings, cheat, launch, and exit code as the desktop UI.

The CLI is published at `artifacts/publish/Cli/win-x64/Gizmo86.Cli.exe`. From PowerShell, these commands work from the repository root:

```powershell
$gizmo = '.\artifacts\publish\Cli\win-x64\Gizmo86.Cli.exe'
& $gizmo control status
& $gizmo control validate '.\gizmo-settings.json'
& $gizmo control apply '.\gizmo-settings.json' --launch
```

`status` reports the selected executable, whether it is running, pending settings, selected character and speed cheats, and the current live-cheat status. `validate` checks and prints a JSON file without connecting to Gizmo or changing anything. `apply` applies the fields present in the file. `--launch` asks Gizmo to launch the game after the settings and cheat selections are accepted. `launch` refuses to start a second game process, and `stop` uses Gizmo's immediate Exit Pitfall action.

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
    "speed": "None",
    "bottomlessCanteen": false,
    "hyperpunch": false,
    "stinkBombs": false,
    "pitfall1": false,
    "pitfall2": false
  },
  "launchAfterApply": true
}
```

Every setting and cheat is optional. Omitted values keep the current Gizmo selection. `installRoot` accepts the game folder or its parent folder. Resolution is `"native"` or a width/height string such as `"1280x720"`. Video scaling is `Fit`, `Crop`, or `Stretch`; presentation is `Windowed` or `BorderlessFullscreen`. Distance is 1–100 and FOV scale is 0.5–2.0. Cheat character names must exactly match a character option shown in Gizmo.

When the game is open, changing `cheats` sends one batched update through Gizmo's live cheat path. Settings that change the display helper are rejected while Pitfall is running. Gizmo's current ownership check, rollback, and process-path checks still apply.

If the desktop app is not running, the CLI prints a connection error. Start Gizmo 86 and rerun the command.
