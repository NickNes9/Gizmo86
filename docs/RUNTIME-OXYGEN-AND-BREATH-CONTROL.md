# Pitfall oxygen / breath control

## Source evidence

The four decoded PC scripts `underwater_breath_go`, `underwater_breath_stop`, `underwater_breath_deplete` and `underwater_breath_replenish` reference the same integer global. The depletion script calls GetHarryCurHealth, subtracts one and calls SetHarryCurHealth before scheduling another event. The replenish script can set health to its maximum. The timing and actual branch behavior still require live confirmation.

The old schema-19 export displayed `AF69E1B0`. Its raw Global words are `069E1B03 000AF094`. The R00B interpreter at 0x6C3190 masks the type byte and combines the two 16-bit pieces, yielding the runtime key `AF09E1B0` and type `i`. The current disassembler masks the type byte as well. The old display included bits from the type byte.

The interpreter resolves through 0x65A5D0 using the global map at 0x91F918 + 0x514. The tree lookup at 0x6F3A50 uses root +8, child links +0/+4, key +0x18 and value pointer +0x1C. The integer pool path is 0x65A487. This is static evidence from the archived R00B module and script corpus.

## Experimental implementation

The helper uses a bounded, read-only tree walk to find the existing integer. It never creates a global. When Infinite oxygen is requested, the game-thread update suppresses a value of one for that key. It leaves health and other globals alone. On disable it restores an interrupted value only for the same actor, world and value, while the player is in a known water state. A world change discards the old pointer. The UI reports a pending state until the helper finds the global.

The control requires the existing guarded helper update hook. A per-update write can miss an event that executes before the next player update. Native timing, restoration and effects remain unverified in gameplay. This implementation is experimental.

## Live acceptance

1. Enter water in a test save with the toggle off. Record ordinary breath depletion and recovery.
2. Enable Infinite oxygen, remain underwater beyond the normal depletion interval and observe health.
3. Confirm unrelated environmental damage still applies, then disable the toggle underwater and check depletion resumes.
4. Leave and re-enter water and change levels. Confirm ordinary behavior after disabling.

## Super Harry

The stock constructor checks for model C51DB329 before binding the Power Gloves render object. The helper attempts the same native binding only for an enabled flag, an unbound object, a registered model and the exact stock Harry rig. The existing native draw path handles the transform. Other rigs and missing resources remain unsupported.

The helper logs when the native draw call site is reached and whether the model and rig are present. This does not prove visible pixels. In Supai 1, check the visual overlay when the story enables Power Gloves, then check that it disappears when disabled. If absent, retain the helper log and a screenshot.
