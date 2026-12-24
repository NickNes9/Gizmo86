# R09 — Intro skip investigation

Status: **movie skip integrated and visually accepted on the disposable copy** (2026-10-13).

## Goal and safety boundary

Add an optional startup sequence skip while preserving title/menu initialization, credits, attract playback, `.dee` audio, and in-level story cinematics. The setting is off by default and is exposed in Gizmo's Video tab.

## Evidence before this diagnostic

The disposable PC run opened six loose Bink `.smo` files in this order: `001b.smo`, `001.smo`, `001c.smo`, `002.smo`, then later `003.smo` and `004.smo`. `001b.smo` reached the existing video aspect hook at 640×480. The trace did not timestamp events, record first/last renders, or mark visible states; opening a file alone does not prove it played or completed. See [RUNTIME-BINK-TRACE.md](RUNTIME-BINK-TRACE.md#2026-10-13-cold-launch-to-credits-movie-open-capture) and [GAME-RUNTIME.md](GAME-RUNTIME.md#what-this-means-for-a-safe-skip).

The movie owner stores its selector at `owner+0x40`, Bink handle at `owner+0x64`, and dimensions at `owner+0x68/+0x6c`. The six selector branches are documented in [RUNTIME-BINK-TRACE.md](RUNTIME-BINK-TRACE.md#selector-and-filename-mapping); `001b`, `001`, and `001c` share a selector, so filename must remain part of the identity. The known final movie draw path is scoped by the existing movie-owner TLS and `DrawIndexedPrimitiveUP` wrapper in `native/d3d9proxy/video_crop.h`.

No action ID, key binding, registry setting, or engine dispatch is validated for the strings `SKIP_ALL_INTRO_SCREENS`, `SKIP_THIS_INTRO_SCREEN`, or `SKIP_CINEMATIC`. The older ordinal/action-ID table in `GAME-RUNTIME.md` §12 is withdrawn by §14 and must not be used. `scripts.arc` contains `play intro`, but its consumer remains unknown. The Bink library also serves `.dee` streams, so the implementation matches the five observed startup movie filenames and does not bypass Bink globally.

The separate “Skip real-time cutscenes” setting is not implemented yet. Realtime scripted scenes are not Bink videos, so this setting must operate on the game's cinematic state/update path and must not suppress Bink playback.

**Community implementation lead:** DaveUltra's archived `PTLE_Mods/src/CheatLab/command_palette.cpp` has an `Auto Skip Cutscene` toggle. It changes the float read at VA `0x42FE84` to `0.1F` (the comment identifies the stock delay as 2 seconds) and redirects the five bytes at VA `0x42FE93` to VA `0x42FF45`, which the author describes as the cutscene skip call after the delay. This is a concrete real-time cutscene route, separate from the Bink startup-movie path. The archived CheatLab assumes fixed addresses and saves/restores bytes without a build fingerprint; the Ghidra database is known not to match Gizmo's supported executable, and the on-disk game image has packed/high-entropy code at these RVAs. Therefore the lead is not yet safe to transplant: it needs a matching-build runtime capture, instruction/signature validation, and an idempotent reversible patch before Gizmo can expose it as an active option. Until then, the UI remains disabled and Bink playback is unaffected.

## Diagnostic build

`native/d3d9proxy/build.ps1 -R09Trace` opts into a bounded runtime trace and automatically enables the existing startup trace used to recognize the five main-menu text rows. The trace records:

- each successful `.smo` open with a process-relative millisecond tick, filename, handle, and generation (to expose handle reuse);
- the movie owner's pointer, selector, handle/generation, dimensions, and first/every-30th observed movie draw;
- at each subsequent `.smo` open and the main-menu marker, the last observed draw tick and draw count for previously seen movie owners.

It does **not** alter playback, suppress Bink calls, change the game executable, or instrument `.dee` audio. Draw records are render submissions, not decoded-frame or Bink-close events. A last-seen tick bounds when an owner was rendered, but does not prove a movie's exact completion time. Visible clip roles still need to be correlated with the user-observed screen sequence.

The diagnostic is for the disposable PC game copy only. It must not replace the installed game's proxy. Keep the prior disposable proxy available for rollback. After the capture, classify clips from the open/draw/selector evidence and user-visible startup states; then investigate a state-scoped route that follows the game's normal completion transition. Only after that may a skip prototype be built and tested against the title/menu and an in-level cinematic.

## Skip prototype and visual correction

The user-confirmed startup order and the timestamped trace correlate the first five movie names with the four studio logos and Pitfall cinematic: `001b.smo`, `001.smo`, `001c.smo`, `002.smo`, then `003.smo`. The sixth file, `004.smo`, remains active for the title-prompt transition. The user confirmed the intended stopping point is the **Press ESC to Begin** page, with one Escape press to enter the Main Menu.

With `skip_intro=1`, `BridgeVideoOpen` returns null for those five startup names, using the engine's existing failed-open cleanup. On the first `004.smo` open, the startup skip scope ends permanently for that process; the video is allowed to play normally and later `.smo` files are not intercepted. The Bink function itself is not replaced, and `.dee` audio is not affected.

The first prototype suppressed every draw through `BridgeStartupStillPrimitive` whenever skipping was enabled. The user then saw a blank Press ESC instruction, a black Main Menu background, and no selected-item squiggle. Removing that broad suppression restored the still/title graphics; the user confirmed the prompt text, menu background, and squiggle were back while the movie skip remained active. A narrower attempt to hide only the cached, fingerprinted `Splash.arc` still produced a black screen for the same startup hold duration. The user chose to keep the opening still visible, so the final behavior does not suppress it.

The normal disposable run's log records the five skip decisions, a rendered `004.smo`, and the `main_menu` marker. A later `003.smo`/`004.smo` open-and-draw pair in the same process also remained active after the startup boundary. That is evidence the scope closes correctly; direct visual acceptance of every later story/attract/credits movie is still pending.

The Video tab setting is named **Skip intro sequence**, is off by default, persists as `skip_intro=0/1` in Gizmo's config, keeps the opening still visible, and skips the five startup movies while leaving the Press ESC page visible. The original brief hold remains, now with the still displayed. No original install or game archives were changed.

## Remaining acceptance

### Follow-up — startup scope and real-time auto-skip

The existing default-off setting is now labeled **Skip startup movies**. It uses
the helper's Bink-open path and never sends Escape. The gate accepts only the
observed ordered sequence `001b`, `001`, `001c`, `002`, `003`. An unexpected
`.smo` closes the gate for the rest of the process; `.dee` audio does not
advance it. `004.smo` and later movies remain untouched. The initial copyright
screen is outside this movie gate. The existing `skip_intro` profile/config key
is retained.

The native gate was exercised with synthetic ordered, disabled, unexpected,
case-varied and audio inputs. The x86 helper and the managed Debug app compiled
in isolated verification output. No game or live settings were used. This
follow-up still needs a fresh startup visual check.

Real-time auto-skip remains unavailable. the tester observed Escape skipping the Crash
Site cinematic after focus, while the opening boss scene did not visibly skip
immediately. Neither observation proves a universal skippable state. The
archived CheatLab branch modification is build-dependent; the saved R00B image
contains a candidate `EICinematic_SkipCutscene` call but does not establish a
safe current-object lifetime, eligibility gate, or invocation contract for the
supported build. Do not send repeated Escape keys into menus or gameplay.
Next verify the native action's eligibility and game-thread ownership on a
skippable scene and a progression-sensitive scene before enabling a separate
default-off real-time option.

The user confirmed the prompt text, Main Menu backdrop, and selection squiggle are correct with the opening still visible and the five movie skips active. Next verify the published Gizmo executable exposes and saves the checkbox and launch through Gizmo with it enabled and disabled on a disposable copy. Confirm disabled startup follows the original full sequence and enabled startup reaches Press ESC, then Main Menu after Escape. Later story, attract, and credits movies remain outside the skip scope by filename boundary; test them if runtime validation reaches those scenes.
