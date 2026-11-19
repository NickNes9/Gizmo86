# Inventory priority correction - 2026-11-16

Source inspection of native/d3d9proxy/live_inventory.h found that selector relocking depended on Gizmo having previously observed its own unlocked state. An empty loaded inventory with a native-enabled selector could therefore bypass relocking. Manual override could also enable an empty selector.

The selector now closes whenever all nine verified ownership flags are empty. Immediate-unlock request verification follows the same nonempty rule. Existing last-removal override clearing is preserved. Ownership checks now validate the contiguous nine-row memory span once rather than querying each row independently; row identities and boolean validation remain intact and unknown state still fails open.

This is a source correction, not gameplay acceptance. No build, tests or game launch performed in this batch. The cached/render wheel may have an additional cause and remains unaccepted. Next runtime checks: empty save with previously unlocked selector; manual unlock with zero items; add one item; remove final item; fifth-item unlock; level change. Max-health redraw and gamepad remain open.

Follow-up review found cached-root registration, lookup, and hook installation were conditional on modern widescreen placement. Those conditions now depend on available backbuffer size and the existing replay configuration instead; original/4:3 placement also tracks inventory roots and suppresses empty-inventory replay. Matrix consumers retain their positioning guard. This fixes a source-level configuration gap; cached replay disabled by diagnostic settings remains intentionally disabled. No gameplay acceptance yet.

User proposes event-driven native HUD refresh after inventory edits. Existing BridgeInventoryApply is already the common game-thread Add/Remove path and is the intended integration point. A supported-build native menu rebuild method is still unverified; no guessed call added.

Compilation checkpoint: both native corrections compiled together using the project's LLVM-MinGW build script in the writable staging folder. Output native/out-priority/d3d9.dll is i386, 443904 bytes, with expected Direct3DCreate9/Ex exports. No game launch or runtime acceptance. This supersedes the earlier no-build statement for this batch only; no release published.
