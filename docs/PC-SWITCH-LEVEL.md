# PC Switch Level investigation

## What the game and the mods do

On the archived R00B PC flat image, the retail script command `LoadLevel(resource)`
queues a load. The handler at `0x53E0E0` supplies the global engine owner
`0x917028`, the requested resource, and option byte 1 to `0x5ED5D0`. That
function writes a pending byte at owner + `0xA0`, destination at + `0xA4`
and option byte at + `0xA8`. The engine update beginning at `0x5ECB30`
consumes the request, calls `0x5EBA90` at `0x5ECC70`, and clears the pending
byte. The consumer skips the call if its requested resource equals owner +
`0x60`. A same-level restart needs its own proven path.

The archived CheatLab command palette has a precedent for going straight to a
selected level. It calls the **lower-level** `0x5EBA90` with option 0. Gizmo's
preferred first prototype should enqueue the same way retail level scripts do
and let the engine own when the request is consumed.

The archived PC randomizer intercepts the existing load and changes both its
destination and a **separate script global** keyed by `0x174CD628`. Its code
calls that global the previous area and uses it to choose an arrival branch.
The byte parameter stays unchanged. Some doorways use special values rather
than the previous area's ordinary CRC.

## Arrival candidates with PC script evidence

| Natural transition | Destination resource | Value written by exit script | Destination script evidence |
|---|---|---|---|
| Jungle Trail → Flooded Courtyard via ice wall | `ECC9D759` | `83A6748F` | `a55-exit_b03` assigns the global before loading. `b03` includes an arrival branch with `MoveHarryToStartInstance`, then uses this value as a walk marker. |
| Flooded Courtyard → Jungle Trail via cave | `7A9B3870` | `402D3708` | `b03-exit a05` has the destination and selector constants. `a55` includes `MoveHarryToStartInstance` and then uses this value as a walk marker. The outgoing walk marker in `b03-exit a05` is different, `5792775C`. |

The community code also names `1AAF2535` for Jungle Trail → Flooded
Courtyard via the cave. The PC script `a55_a57bexit` includes that value,
but its statically resolved load argument is `735D1064`, an unmatched
resource. Capture that route before reducing it to a direct request for
`ECC9D759`.

The raw global instruction pair `072D6283 000174C4` resolves to
`174CD628`. The native VM's `CreateGlobalAndPush` at `0x6C3190` masks
the first operand to 16 bits before combining it with the second half.
Gizmo's old display included the object type bits and printed `177ED628`.
The decoder was corrected. Previously exported listings retain the old label
until regenerated.

## First runtime proof

1. On a disposable save, capture the ordinary ice-wall transition. Record the
   current level, queued destination and option, previous-area global, then
   the loaded level and initial Harry XYZ. Capture the cave return separately.
2. Repeat through a one-shot command consumed on the game thread. Require a
   matching executable fingerprint, active gameplay, no pending native load,
   an exact destination and entrance pair, and a verified script-global
   lookup. The game update must consume the request once. Confirm completion
   using the active-level readout and arrival position.
3. Enable the Map button for demonstrated pairs. Identify entrance options by
   destination plus the selector value, with separate evidence for special
   case aliases. For future randomized doorways, use the same arrival contract
   while preserving the game's incoming transition option.

Static inspection only. The exact addresses above were checked against
`artifacts/research/runtime-r00b-20261005/module.bin` (SHA-256
`5F52450C7FC026DF7E955661274928213F9E9FBB84F46937447A3ACE40E97909`).
Script evidence is from the local November 19 PC ARC lookup documented in
[Level Select Research](RANDOMIZER-LEVEL-SELECT-RESEARCH.md). Cross-checks use
DaveUltra's Ghidra project and the preserved DaveUltra/PTLE ModLoader, CheatLab
and Randomizer source. Credit for the randomizer transition research goes to
Avasam and creepy koala. No runtime call or forced load was performed.

## Natural transition capture in the 1.0.2-rc.1 acceptance run

The November 19 checklist reports travel between Altar of Huitaca and Native
Jungle. The matching local `Game/gizmo86-d3d9.log`, lines 363, 372, 407 and
424 in that capture, records four native requests in alternating order:
`0x0AF1CCFF`, `0x70EBFCA3`, `0x0AF1CCFF`, `0x70EBFCA3`.
Gizmo's CurrentLevel table names those Native Jungle and Altar of Huitaca.
All four requests used option byte 1 and the same engine owner. The observer
forwarded the requests unchanged. This run confirms real requests in both
directions. The observer did not capture the previous-area selector or arrival
XYZ, so the evidence does not yet identify which entrance was chosen or
qualify the route for the Switch Level allowlist.

For both the manual picker and seeded randomizer, store a route as source,
destination, transition option, and arrival selector. The live request is
stronger destination evidence than the static stack listing here:
`a04-exita50` contains Native Jungle's CRC and a separate walk marker, but
the old listing labels the marker `50FFB345` as the load argument. The
corresponding request actually seen by the loader is `0AF1CCFF`. The
archived community default also lists different arrivals for Native Jungle
and Altar of Huitaca, so it cannot fill the missing selector automatically.

The 1.0.2-rc.6 candidate includes the read-only arrival observer in the
fingerprinted PC bridge. For each observed request (up to 128 per process), it
logs a shared sequence number, source resource, destination resource,
transition option and a `selector` value for global `174CD628`, or
`selector=unavailable` if the bounded ModLoader-layout and R00B-vtable checks
do not validate. The helper forwards the original request and option without
changing either. Apply the current settings once while Pitfall is closed to
stage the candidate helper beside the game; then capture natural transitions
in `gizmo86-d3d9.log`. The live selector read is now confirmed for the ordinary
Altar of Huitaca ↔ Native Jungle route, as recorded below. The selector still
needs comparison across distinct exits before the Map picker can be enabled;
the randomizer remains a preview rather than a live level router.

## Live selector trace from Gizmo86 1.0.2-rc.6

The installed log at `D:\Games\Pitfall - TLE\Game\gizmo86-d3d9.log` confirms
that the observer was installed. The user's run report names Altar of Huitaca
to Native Jungle; matching log records are:

| Sequence | Source | Destination | Option | Selector |
|---:|---|---|---:|---|
| 1 | Altar of Huitaca (`70EBFCA3`) | Native Jungle (`0AF1CCFF`) | 1 | `70EBFCA3` |
| 2 | Native Jungle (`0AF1CCFF`) | Altar of Huitaca (`70EBFCA3`) | 1 | `0AF1CCFF` |
| 3 | Altar of Huitaca (`70EBFCA3`) | Native Jungle (`0AF1CCFF`) | 1 | `70EBFCA3` |

For these ordinary transitions, the selector matched the previous area's
resource CRC, and the repeated Altar-to-Native request produced the same value.
This confirms the read path and repeatability for this route. The report does
not identify the exact physical exit, and no alternate exit into the same
destination was captured. That comparison is the remaining useful test before
assigning stable entrance IDs to routes; do not repeat the three captured
transitions.

## Manual Map picker candidate

Gizmo offers three source-specific routes from the RC9 live trace: Altar of
Huitaca to Native Jungle, Native Jungle to Altar of Huitaca, and Altar of
Huitaca to Great Tree. The second dropdown includes the observed entrance
for each destination. Script candidates remain visible for research.

The Map page sends an expiring request tied to the current Pitfall process.
The existing keyboard poll handles it on the game thread, checks the live
source world and pending load state, sets the arrival selector to the
observed source CRC, then calls the engine's queue function with option 1.
Gizmo reports arrival when the live world CRC matches the destination.
See [the RC9 trace](PC-LOAD-REQUEST-TRACE-2026-11-16.md) for source evidence.

## Expanded Map picker

The expanded picker keeps the three original routes and adds experimental
entrances from the [PC entrance and exit atlas](PC-ENTRANCE-EXIT-ATLAS.md).
To qualify, a route must have an attached PC exit script with one load call,
one catalog destination literal that matches its load argument, an explicit
arrival selector assignment and a matching directed route in the archived PC
randomizer data. A destination also used as a walk marker is excluded.

The generator writes one table shared by the desktop and game helper. The
request carries the chosen source, destination and selector. The helper checks
the exact combination before setting the selector and queuing the load.
Experimental entries require explicit selection in the entrance dropdown.

## Default loads for the complete PC archive

All 90 entries in `levels.arc` are picker destinations, including entries
whose archive IDs had no CurrentLevel display-name mapping. Their resource
IDs come from the installed ARC table. The 62 community defaults supply a
previous-area selector. For the remaining 28, Gizmo submits zero so the
destination can take its own startup path. The atlas retains known start
markers separately from selectors. A zero selector does not establish that
an isolated test map is playable.

Default requests work from any active, different source level. Gizmo still
checks the source world and pending queue before dispatch. The picker reports
the first observed XYZ when the destination becomes active. Same-level
restart uses a separate game path and remains outside the picker.

## Checking and naming entrances

Select a destination in Game → Map. The entrance list uses the bundled
PC atlas and displays the archive ID, CRC, and numbered options. Number
1 is the default. The order is fixed for this build and does not depend
on the current level or on custom names. The report includes an ID for
each record so it can be matched across builds if the list changes.

Choose an entry and use Save name to label the doorway. Copy entrance
report includes the names, selector and marker evidence, and the latest
switch result recorded for each option during this session.

## Automated default arrival survey

`scripts/research/survey_pc_levels.py` uses the RC16 Map request against a
loaded PC save and checkpoints its report after each request. The sweep
visits ordinary levels first, waits for a stable player world, and uses a
15 second initial timeout. An accepted request whose target is already
assigned can wait up to 60 more seconds for a playable world. Re-running it
resumes pending entries and can recover a late arrival from the live world
when the game log contains the matching request. The
report includes the atlas's incoming and outgoing route names, with live
arrival coordinates recorded separately.

The first pass requested Chameleon Temple from Altar of Huitaca. The game
reported the new level ID before its spawn coordinates were ready. A Monkey
Temple (Spirit) request was rejected during the transition, and the next
Scorpion Temple (Spirit) request reached the engine loader. After the
opening cutscene, the live world was Scorpion Temple and Harry's active
actor had changed to `EIPlayerScorpion`. The first sweep only accepted the
regular Harry actor, so it missed this arrival. The live read recorded
`(107.99, -207.31, -0.91)` after the intro and matched the arrival selector
`0x4B08BBEB`.

RC16 checks the matching PC constructors' Monkey, Penguin, and Scorpion
vtable IDs in the Map helper and survey. The Scorpion actor ID also matches
the live observation. Spirit dispatch still needs a live run with the
updated helper. These labels were cross-referenced with DaveUltra's
provided PC Ghidra database and the preserved R00B image.

The completed checkpoint covers attempts for all 90 PC archive entries.
There were 87 observed arrivals, 85 with usable XYZ. The Viracocha Monoliths
cutscene automatically advanced to Viracocha Monoliths with selector
`0x7652BAFC`. The game exited on `0-jason` and `0-quentin`, so their
default arrivals remain unconfirmed. The retry confirmed Monkey Temple
(Spirit), St. Claire's Excavation Camp (Night), and Twin Outposts.
These records describe default arrivals. Alternate doorway positions
still require separate gameplay evidence.

## Map evidence from the completed survey

The [Map survey bundle](data/pc-survey-map.json) keys the results by PC
archive ID. It records the observed outcome, default selector, and first
usable XYZ. Map entrance #1 shows this evidence alongside the default
load option. Two nodes, `0-jason` and `0-quentin`, are red and their
picker loads are disabled while the process exits are investigated.

Of the 62 defaults with a named selector origin, two match a previously
observed natural doorway, 58 agree with a directed atlas route, and two
identify a previous-area candidate without a matching directed route.
The 28 remaining entries use selector zero. The source of a forced
survey jump is intentionally excluded from the inferred route. A
successful default spawn confirms a destination and selector combination,
while the exact physical doorway still needs a natural crossing.

| Destination | Default entrance evidence |
| --- | --- |
| Altar of Huitaca | Native Jungle, naturally observed |
| Great Tree | Altar of Huitaca, naturally observed |
| Scorpion Temple (Spirit) | Scorpion Temple (Harry), selector and atlas agree |
| St. Claire's Excavation Camp (Night) | St. Claire's Excavation Camp (Day), selector and atlas agree |
| Twin Outposts | Flooded Courtyard, selector and atlas agree |

Green arrows on the Map show the three previously observed natural
transitions and the automatic exit from Viracocha Monoliths (Cutscene).
The ice-wall and cave candidates retain their separate selector IDs in
the [entrance atlas](PC-ENTRANCE-EXIT-ATLAS.md).

## Main menu and opening Supai fight

At the main menu, choose a default entrance on the Map and click
**Set New Game Start**. Then select **New Game** in Pitfall within 60 seconds.
The one-shot request is tied to the current process. The helper intercepts
the native New Game call at `0x5EB9ED` in `GlobalStruct_FUN_005eb710`, which
normally gives `GlobalStruct_ScheduleWorldLoad` the opening Supai CRC
`0x99885996` and option 0. The save-driven constructor branch is separate.
If the previous-area script global is available at startup, the helper
sets the selected default selector; otherwise it logs that startup used
the destination without setting the selector.

The opening fight uses the world controller for the Map's source level.
The helper polls for its request in the game-owned world update ahead of
queue consumption. It waits for pending loads and resets to clear and
checks the live `ERLevel` type and CRC. Both changes need gameplay
confirmation from the main menu and a fresh opening fight.

The `Route leads` toggle shows blue arrows for the 58 inferred default
origins. Green arrows still mark the observed transitions.


## Direct launch into a level

The requested launch mode should boot into a selected level without title, main-menu, or save-slot input. Keep the game's world loading step. The existing guarded New Game hook at 0x5EB9ED only substitutes the destination of a New Game already started by Pitfall. Its process-bound request is consumed at that call, and the normal live world request needs an active world. Neither route starts a game from the title sequence.

The remaining native boundary to trace is the front-end action that starts the New Game session and initializes the world controller before 0x5EB9ED. Compare it with Load Game, which sets up save-derived state through a separate constructor branch. The first launch mode should use fresh session state and a default entrance, with completion based on matching destination telemetry. Confirm title-to-world initialization, selector use, and failure recovery in a disposable run before exposing the option.


Offline follow-up: scanning the unpacked PC module at artifacts/research/runtime-r00b-20261005/module.bin for direct calls to 0x5EB710 found 0x5155E7 and 0x51560E. Disassembly confirms they are alternatives in the same initialization block. The first branch pushes 0 and the value from 0x910594 in caller stack order right-to-left as arguments (0, saved value). The second pushes 0 then 1, so the fresh-session call receives (1, 0) with ECX=0x917028. A third route calls 0x5EB610 when 0x90F5BC is set. All routes converge at 0x515613 and call 0x5ED3A0 on the controller. The block is already inside game initialization, so a launcher must still identify the earlier front-end transition that reaches this block instead of invoking the world constructor from the title screen.

Front-end cross-reference follow-up in the same unpacked module: instruction 0x48B08F sets byte 0x910590 to 1, then stores its stack argument at 0x910594 via 0x48B099. Instructions 0x488F7A, 0x48B3E9 and 0x48BCE3 clear both values. Initialization branches on 0x910590 at 0x5155CE and reads 0x910594 only for the alternate constructor path. Trace the two menu callbacks around 0x48B3E9 and 0x48BCE3 to distinguish normal New Game from other transitions before choosing a direct-launch entry.

Front-end candidate elimination: the code after 0x48B3E9 looks up 0x9D20FCAE, the texture referenced by OPMExitScreenNotAll; the code after 0x48BCE3 looks up 0x12D1A370, referenced by OPMTitleScreen. The archived PC asset index supplies both correlations. These are demo-screen leads and should not be used as retail New Game entry points. The 0x488F7A path clears both save arguments and the alternate mode byte at 0x90F5BC, initializes the front-end object, and remains a lead for tracing retail menu state. A clear of those globals by itself is insufficient evidence of a New Game action.

Retail front-end follow-up: 0x488F7A is inside constructor 0x488B60, whose direct caller is a branch of game factory 0x48CF30 at 0x48CFD8. This is setup, not a menu action. The factory dispatches seven game types after subtracting 1 from the argument. Its direct caller at 0x51107B pushes the value at 0x910584, stores the returned object at 0x910580, then clears 0x910584. This identifies a pending game-type field and the engine-owned mode switch. The next boundary to validate is the retail New Game writer of that field and its prerequisites, before any launch-time automation uses it.

Pending-mode writer scan: immediate stores of mode 1 to 0x910584 occur at 0x435BAB and 0x48C312. The first is gated by 0x917008, chooses mode 1 or 2, and calls 0x522B70 afterward. The second lives inside a state dispatcher, immediately alongside transition fields +0x14 and +0x18. Mode 2 and clear stores also exist. Neither writer alone establishes the retail New Game command. To resolve it, capture which writer and caller actually execute when a disposable session starts via the New Game menu.

Mode-writer attribution: the error strings referenced by the immediate-store dispatchers identify them as ECreditsGame::Update (0x435BAB) and EFrontEndOPMGame::Update (0x48C312). The retail lead is the indirect store at 0x4898C8, which copies object field +0x18 to pending mode 0x910584. Trace the writers of that object field to recover the menu action and setup. Another indirect store at 0x518C23 is followed by calls to 0x5EC1D0 and 0x522B70 and needs separate attribution.

The retail EFrontEndGame message handler is 0x48B060 (pointer reference at 0x877458, ret 8). Its error string identifies the class. Message 0 sets phase +0x10 to 8; message 1 sets the save flag and stores its payload in 0x910594; message 2 stores its payload as the game-type field +0x18. The retail Update dispatcher later copies +0x18 to the pending factory field. This separates the save path from the gameplay type request. Capture the order and parameters of messages 0 and 2 during actual retail New Game before invoking them from a launcher.

Factory handoff follow-up: the native dispatcher immediately before 0x51107B first calls the old game object virtual slot 0 with argument 1, if an object exists. It then calls 0x522CA0 on 0x910850, followed by 0x5EB0E0(1) and 0x5EB150(), before passing pending mode to the factory. The factory result replaces 0x910580, then the dispatcher clears pending mode. A direct launch should request this native handoff and preserve these steps. A standalone factory call would skip them. RC67 logs the retail messages and the stock fresh-start call for a live order comparison.
