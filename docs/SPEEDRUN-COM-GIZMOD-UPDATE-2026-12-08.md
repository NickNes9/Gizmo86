# Speedrun.com comparison and Gizmod 0.3.1 review — 2026-12-08

## Speedrun.com comparison

Gizmo's Speedrun page now has an optional, read-only comparison against the Pitfall: The Lost Expedition listings. It fetches the category, platform and level catalog on demand, then loads a selected rank (1–10) for either a full-game category or the game's individual-level category. It does not submit, edit, or upload runs.

Implementation uses the documented Speedrun.com REST API v1 game/category/platform/level and leaderboard resources. Full-game requests select the chosen category; individual-level requests enumerate the category's level records and then fetch those level leaderboards, with at most two board requests in flight. JSON bodies are limited to 2 MiB, responses have a request timeout, and the UI only opens HTTPS links on `speedrun.com`.

The current PTLE individual-level page lists six challenge boards: KaBOOM!, Pickaxe Race, Whack-a-Tuco, Tuco Shoot, Raft Bowling, and Mountain Sled Run. These are challenge boards, not a representation of every campaign world. Gizmo therefore matches individual-level references only by normalized exact level name; unrelated campaign levels remain unmatched.

Time deltas are shown only when the local timer is in QPC precision mode, load inclusion matches the selected Speedrun.com timing, and Gizmo is not pausing in the book menu or on focus loss. In-game timing and frame-based Gizmo timing show the reference without a delta. This is a clock-settings compatibility guard, not proof that a live game split boundary matches a category's accepted start/end rules. Live API connectivity and in-app presentation still need a user run.

Sources checked:

- Pitfall levels: <https://www.speedrun.com/ptle/levels>
- Speedrun.com API v1 overview and limits: <https://github.com/speedruncomorg/api>
- Game/category/level resources: <https://github.com/speedruncomorg/api/blob/master/version1/games.md> and <https://github.com/speedruncomorg/api/blob/master/version1/categories.md>
- Full-game and individual-level leaderboard routes and filters: <https://github.com/speedruncomorg/api/blob/master/version1/leaderboards.md>
- Run time fields (`realtime`, `realtime_noloads`, `ingame`): <https://github.com/speedruncomorg/api/blob/master/version1/runs.md>

## Gizmod 0.3.1 update

The latest upstream repository commit found was `3f7ed7daabf9b6bbb19bcb2e7d13e4fb93948073` (`Gizmod 0.3.1`, 2026-12-05): <https://github.com/DaveUltra/ptle/commit/3f7ed7daabf9b6bbb19bcb2e7d13e4fb93948073>.

Changes in that commit:

- Gizmod now requires a plugin's system name to match its DLL filename stem and includes the required version in incompatible-plugin errors.
- Its x86 `MAKE_THISCALL_WRAPPER` was fixed to preserve EDI under the Windows 32-bit ABI.
- Patch-version compatibility handling now distinguishes a newer compatible patch from an incompatible major/minor version.

These are changes to Gizmod's native DLL loader and function-call wrapper. Gizmo's current `.croc` work is a manifest/catalog reader and does not load or execute mod DLLs (`src/Gizmo86.Core/Mods/CrocModCatalog.cs`, `src/Gizmo86.Next/ModsWorkspace.cs`). The DLL-name rule and naked x86 wrapper fix therefore have no safe direct port to that catalog. Do not enforce package filename == manifest/system ID: `.croc` files use their own package identity and are not plugin binaries. If Gizmo later adds an executable native plugin system, this commit is a relevant compatibility/security review reference, not reusable code.
