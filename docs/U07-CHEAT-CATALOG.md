# U07 — Pitfall cheat catalog and PC keyboard candidates

Updated 2026-10-14. Research and test preparation only. No cheat was entered automatically and no process memory was written.

## Exact target and confidence

The target is the disposable PC executable at
D:\Games\Pitfall - TLE - disposable\Game\PITFALL The Lost Expedition.exe
(SHA-256 0cd03152b19d72a9d68430e7be40d501dc511a29b1423288a5c7729bcfa0eaf7).
The installed game remains read-only.

The user supplied a screenshot of the game's Configuration window with the Keyboard tab and cheat list visible below it. The screenshot's key assignments match a read-only 2026-10-14 registry read of the live PC install. This is now the primary PC cheat list. The screenshot proves the list was presented alongside this keyboard layout. Nicole was later confirmed by the user; other individual outcomes remain partly unresolved.

**Notation:** E> means hold E for the complete code. The user confirmed that KP8+letters means hold Numpad 8 and tap each following key in order (for example, KP8+AWSW means hold KP8 while tapping A, W, S, W). Release KP8 at the end of that group; release E after the complete code.

## PC codes transcribed from the user-supplied screenshot

All entries begin by holding E. The remaining keys are copied in the screenshot's notation. Do not translate these through console button labels.

| Result label in screenshot | Keyboard sequence as shown | Status |
| --- | --- | --- |
| Nicole | E> KP8+AWSW Z KP8+WW | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Old School | E> C KP8+AS Ctrl Z C C KP8+A | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Native | E> Z KP8+WADS Z KP8+DWS | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Hyperpunch | E> KP8+AD Z KP8+W Z KP8+DA | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Stink Bombs | E> KP8+A Space Z Ctrl Space KP8+W Space | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |

Stink Bomb's memory value was confirmed during cheat-code capture, but Gizmo does not expose it as an independent cheat now. The game-owned live inventory Add/Remove path owns the internal lookup gate; direct bulk cheat writes could disable the item after granting it.
| Bottomless Canteen | E> KP8+A Ctrl Z KP8+S Ctrl Space Ctrl Z | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| SlowMo | E> C Space KP8+W Ctrl Ctrl KP8+W Z Ctrl | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Super SlowMo | E> KP8+W Ctrl KP8+W Ctrl KP8+W Z Z C KP8+WW | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Fast Motion | E> C KP8+WDS Ctrl Ctrl KP8+W Z | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Pitfall 1 | E> Z Z KP8+AD Z Ctrl Space KP8+W Z | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |
| Pitfall 2 | E> KP8+ADAD CCC | User-confirmed; persistent PC flag changed 00 to 01 in whole-process capture |

The current registry matches the screenshot: Up/Down/Turn Left/Turn Right = arrow keys; Item Up/Down/Left/Right = W/S/A/D; Jump = Space; Crouch = C; Strike = Left Ctrl; Run = Z; Look = V; Sneak = X; Look Left = E; Look Right = Q; Toggle Item = KP 8.

## Separate low-confidence PC list that conflicts with the screenshot

The unrated Scribd upload claims these alternate entries, all with “Hold 7 +”. They do not match the user-supplied screenshot. Keep them as a separate source variant and test them only if the screenshot list fails.

| Claimed result | Scribd entry | Status |
| --- | --- | --- |
| Unlimited canteen | Hold 7 + Q 4 6 S 4 2 4 6 | Low confidence; conflicts with screenshot list |
| Nicole outfit | Hold 7 + Q Z S Z 6 Z Z | Low confidence; conflicts |
| Original Pitfall outfit | Hold 7 + 6 6 Q 6 4 2 Z 6 | Low confidence; conflicts |
| Hyper Punch mode | Hold 7 + Q D 6 Z 6 D Q | Low confidence; conflicts |
| Pitfall II mini-game | Hold 7 + Q D Q D 8 8 8 | Low confidence; conflicts |

## What the published cheats page tells us about entry

The Pitfall Wiki [Cheats page](https://pitfall.fandom.com/wiki/Cheats) says its console sequences are entered at the title screen while holding L + R. Its indexed text repeats several console codes also listed by GameFAQs, so it corroborates the hold-modifier-plus-sequence format but is not independent proof of PC behavior. It does not describe how the executable recognizes a sequence or changes memory. The page also lists Pitfall II as separately unlockable by collecting and using all Idols; record that as a gameplay unlock path distinct from the title-screen cheat.

## Console references and fallback PC-key translations

The GameFAQs table lists PS2, Xbox, and GameCube codes. Those are not the primary PC test list now that the screenshot provides PC-specific keys. The translations below are fallbacks derived from the published control descriptions and the current keyboard bindings; they are not proof that the PC game accepts the same logical input events.

Title-screen directions map to the current menu arrow keys. On the PC build, D-pad/right-stick item actions are also merged into keyboard item keys and require Toggle Item, as noted by the PC speedrunning guide. The console codes below are kept in their original platform notation so differences remain visible.

PS2 control mapping used: Square = Strike / Left Ctrl; Circle = Sneak / X; X = Jump / Space; Triangle = Look / V; L1 = Run / Z; R1 = Crouch / C; title-screen directions = arrow keys. Hold L1 + R1 translates to hold Z + C.

| Result | PS2 code | Candidate PC keys; hold Z + C |
| --- | --- | --- |
| Fast mode | Triangle, Up, Right, Down, Square, Square, Up, Circle | V, Up, Right, Down, Ctrl, Ctrl, Up, X |
| Faster punches | Left, Right, Circle, Up, Circle, Right, Left | Left, Right, X, Up, X, Right, Left |
| Slow mode | Triangle, X, Up, Square, Square, Up, Circle, Square | V, Space, Up, Ctrl, Ctrl, Up, X, Ctrl |
| Slowest mode | Up, Square, Up, Circle, Circle, Triangle, Up, Up | Up, Ctrl, Up, X, X, V, Up, Up |
| Unlimited canteen | Left, Square, Circle, Down, Square, X, Square, Circle | Left, Ctrl, X, Down, Ctrl, Space, Ctrl, X |
| Native costume | Circle, Up, Left, Right, Up, Down, Circle, Right, Up, Down | X, Up, Left, Right, Up, Down, X, Right, Up, Down |
| Nicole costume | Left, Up, Down, Up, Circle, Up, Up | Left, Up, Down, Up, X, Up, Up |
| Oldschool costume | Triangle, Left, Down, Square, Circle, Triangle, Triangle, Left | V, Left, Down, Ctrl, X, V, V, Left |
| Pitfall II | Left, Right, Left, Right, Triangle, Triangle, Triangle | Left, Right, Left, Right, V, V, V |
| Stink Bomb | Right, X, Circle, Square, X, Up, X | Right, Space, X, Ctrl, Space, Up, Space |
| Original Pitfall game | Circle, Circle, Left, Right, Circle, Square, X, Up, Circle | X, X, Left, Right, X, Ctrl, Space, Up, X |

Xbox control mapping used: A = Jump / Space; B = Punch / Left Ctrl; X = Heroic Dash / Z; Y = Crouch / C; Z = Look / V; title-screen directions = arrow keys. Published Xbox guide describes L/R as camera rotation; for a candidate hold chord, map L + R to hold Q + E together.

| Result | Xbox code | Candidate PC keys; hold Q + E |
| --- | --- | --- |
| Bottomless Canteen | Left, X, B, Down, X, A, X, B | Left, Z, Ctrl, Down, Z, Space, Z, Ctrl |
| Classic Pitfall game | B, B, Left, Right, B, X, A, Up, B | Ctrl, Ctrl, Left, Right, Ctrl, Z, Space, Up, Ctrl |
| Global Show Motion | Y, X, Up, X, X, Up, B, X | C, Z, Up, Z, Z, Up, Ctrl, Z |
| Hyper Punch mode | Left, Right, B, Up, B, Right, Left | Left, Right, Ctrl, Up, Ctrl, Right, Left |
| Nicole | Left, Up, Down, Up, B, Up, Up | Left, Up, Down, Up, Ctrl, Up, Up |
| Original Pitfall Harry | Y, Left, Down, X, B, Y, Y, Left | C, Left, Down, Z, Ctrl, C, C, Left |
| Pitfall II | Left, Right, Left, Right, Y, Y, Y | Left, Right, Left, Right, C, C, C |

GameCube uses the same action mapping stated in the cited guide: A = Jump / Space; B = Punch / Left Ctrl; X = Heroic Dash / Z; Y = Crouch / C; Z = Look / V; directions = arrow keys; L/R = camera rotation, tentatively mapped to hold Q + E.

| Result | GameCube code | Candidate PC keys; hold Q + E |
| --- | --- | --- |
| Canteen always full | Left, B, X, Down, B, A, B, X | Left, Ctrl, Z, Down, Ctrl, Space, Ctrl, Z |
| Classic Pitfall game | X, X, Left, Right, X, B, A, Up, X | Z, Z, Left, Right, Z, Ctrl, Space, Up, Z |
| Global Show Motion | Y, X, Up, B, B, Up, X, X | C, Z, Up, Ctrl, Ctrl, Up, Z, Z |
| Pitfall II | Left, Right, Left, Right, Y, Y, Y | Left, Right, Left, Right, C, C, C |
| Retro Harry | Y, Left, Down, B, X, Y, Y, Left | C, Left, Down, Ctrl, Z, C, C, Left |
| Nicole | Left, Up, Down, Up, X, Up, Up | Left, Up, Down, Up, Z, Up, Up |
| Super Punches | Left, Right, X, Up, X, Right, Left | Left, Right, Z, Up, Z, Right, Left |

A separate Reddit post reports that Up, Up, Down, Down, Left, Right, Left, Right is accepted as a code but has no visible or persistent effect. The author says it was captured on GameCube and also works on PC; treat PC acceptance as unverified. The keyboard candidate is the same arrow sequence with no modifier.

## Read-only memory observation

The next whole-process capture is now implemented as Gizmo's U08 Memory Watch page and CLI. It
provides a full readable-region baseline, bounded live deltas, direct table labels, and manual
address naming; see [MEMORY-WATCH.md](MEMORY-WATCH.md). Use the disposable build for the first
code-correlated session.

The user-supplied Cheat Engine candidate is now labeled by the additional PC table: `Health Value` is a 4-byte field at module + `0x517034` with pointer offset `0x638`; `Health Max` is at offset `0x634`. The table groups these under Player/Position Data and uses the module address as a pointer-chain root. The earlier small XML calls the `+0x638` record a byte and hotkeys it to 16, so the width/write recipe conflicts with this table and remains unverified. Do not write it. The current `scripts/research/capture-cheat-candidate.ps1` reads only one byte at `+0x638`; it is not yet a valid capture of the table's full 4-byte Health Value. It does not send keys, scan memory, or write memory.

Before/after capture example:

    pwsh -ExecutionPolicy Bypass -File scripts/research/capture-cheat-candidate.ps1 -Label before-Nicole
    pwsh -ExecutionPolicy Bypass -File scripts/research/capture-cheat-candidate.ps1 -Label after-Nicole

The CSV is written under artifacts/research. A changed value is only a lead until its meaning is established. No change at these addresses does not mean the cheat changed no other memory.

## Runtime test observations (2026-10-14)

The user entered all eleven screenshot codes in one session and later confirmed every code worked. Gizmo Memory Watch saved a full readable-memory snapshot after each code. The persistent state bytes and corrected Old School/Native labels are documented with provenance and exact addresses in [RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md](RUNTIME-U08-CHEAT-MEMORY-ANALYSIS.md). This supersedes the earlier uncertainty about which manual entries succeeded.

The entry timing remains: when an attract video is playing, press Escape to return to the “Press ESC to Begin” screen; hold E throughout the code; for each KP8+ group, hold Numpad 8 and tap the following letters sequentially; release KP8 before the next token; release E after the code.

The earlier automated replays remain inconclusive: they failed to visibly reproduce even the user-confirmed Nicole success. That result reflects the automation/capture attempt and does not contradict the manual memory-backed session. Earlier narrow checks of the health-pointer candidate and two opaque sampled blocks saw no changes; they did not cover the whole process and are superseded for cheat-state identification by the full snapshots.

The whole-process capture identifies the state selectors. Static code inspection also traces the three character choices to resource keys and a resource manager, but the snapshots were taken on the title screen before a gameplay actor was loaded. Therefore the current evidence does not yet identify the live actor pointer or prove that an arbitrary resource key can safely replace a character. See the U08 analysis for the exact path and the planned clean Harry-versus-Nicole comparison.
## Sources and provenance

- User-supplied screenshot attached 2026-10-14: Configuration Keyboard page and eleven PC cheat strings. Its bindings match the read-only registry values.
- GameFAQs platform cheat table: https://gamefaqs.gamespot.com/gamecube/589496-pitfall-the-lost-expedition/cheats
- Pitfall Wiki cheats page: https://pitfall.fandom.com/wiki/Cheats (indexed result reviewed 2026-10-14; direct fetch unavailable; console entry note only)
- PS2 control guide: https://gamefaqs.gamespot.com/ps2/589540-pitfall-the-lost-expedition/faqs/29058
- Xbox control guide: https://gamefaqs.gamespot.com/xbox/589541-pitfall-the-lost-expedition/faqs/62102
- GameCube control guide: https://gamefaqs.gamespot.com/gamecube/589496-pitfall-the-lost-expedition/faqs/62102
- PC input guide: https://www.speedrun.com/ptle/guides/godzr
- Low-confidence PC keyboard list: https://www.scribd.com/document/468698122/Cheat-Codes-For-Pitfall-PC-version-docx
- Community no-op report: https://www.reddit.com/r/videogamehistory/comments/1h8j3mq/pitfall_the_lost_expedition_has_an_undocumented/
