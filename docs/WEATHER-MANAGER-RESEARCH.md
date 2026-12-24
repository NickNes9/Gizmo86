# Pitfall PC weather manager research

## Confirmed script API

The extracted PC `ScriptTables.json` contains these weather-facing script functions:

| Function | Script arguments |
| --- | --- |
| `StartSnow` | float, and a zero-argument overload |
| `StopSnow` | none |
| `SetSnowIntensity` | float |
| `SetSnowFluffiness` | float |
| `StartRain` | float, and a zero-argument overload |
| `StopRain` | none |
| `SetRainIntensity` | float |
| `SetRainSplashiness` | float |
| `SetWind` | three floats |
| `SetPlayerInRain` | integer |
| `SetPlayerSplashIntensity` | float |

This establishes that the game has script-level weather controls and parameter setters. It does not establish their numeric ranges, whether snow and rain can be active together, or whether a level's weather controller is ready outside its own script context.

## Recovered PC script callers

The broader local call census at `artifacts/research/archive/2026-11-28/root-experiments/gizmo-function-census/all-calls.csv` does contain callers. The earlier “no callers” statement referred only to the narrower checked-in gameplay index and was incomplete. Caller names below are script resource names; their prefixes often resemble level IDs, but that alone does not prove the player's current level owns the call.

| Function | Script resources with callers | Static values recovered from disassembly |
| --- | --- | --- |
| `StartSnow(float)` | `c53_snow_on`, `s04`, `s06`, `s19`, `s51`, `s51_snow_on`, `s58`, `s58b` | `c53_snow_on`, `s51_snow_on`, and `s58b` pass `1`. Other listed calls use a stack value not resolved by the bounded static analyzer. |
| `StopSnow()` | `c53_snow_off`, `s51`, `s51_snow_off` | No arguments. `s51` has a stop call later in the same script. |
| `StartRain(float)` | `a100`, `a100_cave_droplets`, `a202_drop_water_ambient_drips`, `a202_tree_droplets`, `a60_hidden_tunnel_rain_on`, `b03`, `b03_cave_droplets`, `b62_waterfall_droplets_on`, `c06`, `m01a` | Recovered: `a100_cave_droplets=0.2`, `a202_drop_water_ambient_drips=0.1`, `a202_tree_droplets=0.01`, `a60_hidden_tunnel_rain_on=0.01`, `b03_cave_droplets=0.17`, `b62_waterfall_droplets_on=0.1`. Other calls use unresolved stack values. |
| `StopRain()` | `a100_cave_droplets_stop`, `a202_drop_water_ambient_drips_off`, `a202_raise_water_05`, `a202_tree_droplets_off`, `a60_hidden_tunnel_rain_off`, `b03_cave_droplets_stop`, `b62_waterfall_droplets_off` | No arguments. Several paired “off” scripts also set `SetPlayerInRain(0)`. |
| `SetRainIntensity(float)` | `m01a` | `m01a` passes `1`. |
| `SetWind(float,float,float)` | `a14`, `a63`, `a63_outside_off`, `a63_outside_on`, `b15`, `c53_snow_off`, `c53_snow_on`, `s19_wind_off`, `s19_wind_on`, `s50_wind_off`, `s50_wind_on`, `s51`, `s58b` | Recovered vectors: snow/wind-on `(-10,-1,2)` in `c53_snow_on` and `s19_wind_on`; `(-5,0,0)` in `s58b`; `(-7.5,0,0)` in `a63_outside_on`; off/reset vectors `(0,0,0)` in `c53_snow_off`, `s19_wind_off`, `s50_wind_off`, and `a63_outside_off`. Other calls use unresolved stack values. |
| `SetPlayerInRain(int)` | `a100_cave_droplets`, `a100_cave_droplets_stop`, `a202_drop_water_ambient_drips`, `a202_drop_water_ambient_drips_off`, `a202_raise_water_05`, `a202_tree_droplets`, `a202_tree_droplets_off`, `b03_cave_droplets`, `b03_cave_droplets_stop`, `b62_waterfall_droplets_off`, `b62_waterfall_droplets_on` | Paired “on” scripts pass `1`; corresponding “off” scripts pass `0`. |

The full census reports no callers for `SetSnowIntensity`, `SetSnowFluffiness`, `SetRainSplashiness`, or `SetPlayerSplashIntensity`. This is a statement about the extracted PC script set, not proof that the native routines are unused by code outside scripts.

## Safe implementation boundary

Caller evidence now explains how shipped scripts start and clean up weather, but does not provide a safe way for Gizmo to invoke those calls. The extracted table entries are script-VM functions, not native addresses. Existing script research distinguishes the game's VM from Gizmo's process-memory control path: it has not established the current VM object, active script context, thread affinity, or ownership rules needed for an external dispatch. Calling an arbitrary function-table index from Gizmo or writing guessed weather fields is therefore still unsafe.

## Next research step

The next useful capture is a runtime trace of one known weather script executing in its owning level, including the live VM/context pointer, thread, and script owner before and after its weather calls. With that established, the control can queue the script through the game's own execution path and use its matching stop/reset script on level changes. Until then, the caller and value research is complete, but a live weather control is not implemented.

## 2026-11-29 helper-path review

Read-only source search of `native/d3d9proxy` found no generic script-VM dispatcher, script-context acquisition, or queued script-event API. The sole current patch named `scriptCall` is the narrowly verified item-randomizer hook at the game's item-award call site; it is not a general script call facility and cannot safely dispatch weather functions. This confirms the source does not already contain a reusable safe weather route. The next needed evidence remains a runtime trace of a real weather-script invocation or a documented native API that owns VM scheduling; no new memory call or guessed weather field was added.

No game build or runtime test was performed for this research note.
