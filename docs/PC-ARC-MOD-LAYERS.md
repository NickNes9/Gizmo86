# PC ARC mod layers

## Desktop

Choose a folder of trusted .croc files under Files → Mods. Enable model-coordinate or single-level DXT1 packages and drag to reorder. Changes take effect at the next launch. Top rows win overlapping edits. Other contribution types remain unapplied.

The launcher stages one temporary copy per affected archive, verifies every byte, then swaps it with the original before starting Pitfall. Keep enough free space for each archive copy. The original stays beside it as .gizmo-original with hashes recorded in .gizmo-pending. On confirmed exit, failed start or the next idle recovery, the original is restored only if both hashes still match. If either changes, keep both and review the session log. Closing Gizmo first can leave modded archives in place until recovery.

## CLI authoring

Use a pristine copy. Adjust the path and use fresh output names.

    dotnet build src/Gizmo86.Cli
    $cli = 'src/Gizmo86.Cli/bin/Debug/net10.0/Gizmo86.Cli.dll'
    $arc = 'C:\test\data\models.arc'
    dotnet $cli arc checkout $arc harrymodel obj base.obj

Keep the printed SHA256. Make two independent edits from base.obj, keeping vertex order, triangle order, indices and source axes. Change the first vertex X in one copy and Y in the other.

    $sha = 'paste the original entry SHA256 here'
    dotnet $cli arc delta $arc harrymodel obj edit-x.obj $sha author.x.croc
    dotnet $cli arc delta $arc harrymodel obj edit-y.obj $sha author.y.croc
    dotnet $cli arc overlay $arc harrymodel merged.bin author.x.croc author.y.croc

Overlay writes only the resolved raw entry. The in-memory equivalent is CrocArcDelta.ReadMergedEntry. Omit a mod to disable it. To inspect the result with an ordinary ARC reader, optionally stage a disposable archive.

    dotnet $cli arc compose $arc staged.arc author.x.croc author.y.croc
    dotnet $cli arc checkout staged.arc harrymodel obj inspected.obj

Compose copies the archive once, writes only changed spans and compares every byte against the expected result before publishing the new file. It never rebuilds the directory. Existing files are refused. The separate replace command stages a single edit directly.

## Compatibility

- Author each package from the pristine entry. Target is archive basename plus exact entry name. The payload starts with GZAD1 and the 32-byte base SHA256, followed by sorted entry-relative int32 offset, int32 length and bytes, terminated by int32 -1. Integers are little endian. One contribution per package. Use a unique filename stem suitable as a manifest ID.
- CLI order is descending manifest priority, then command-line order. Desktop uses the displayed order. The first layer claiming a byte wins. Shadowed byte counts are reported. Independent edits in one entry survive.
- OBJ imports positions only. UVs, normals, materials, skinning, opaque tails, collision and bounds remain original. External material files are never opened. Each changed coordinate claims a whole scalar. Topology changes and general FBX imports are unsupported.
- For single-level PC DXT1 textures use rgba in place of obj. Edit raw RGBA8 pixels at the original dimensions. A changed pixel claims its complete compressed 4x4 block. DXT1 is lossy. Other blocks retain their original encoding.
- Raw is for known equal-size native data. It claims changed bytes only. Avoid overlapping raw and typed edits within a field. Structural verification cannot prove arbitrary data safe. The launcher restricts changes to the allowed model or texture regions.
- Adding entries requires new resource identities, external references and engine discovery. PositionPortalTrigger is an offline detector only. A map node with no drawn links does not establish that its level is unused or safe to load.

## Embedded archive propagation and recovery (Modtest 2)

The original test staged models.arc successfully, but the player appearance did not change. The installed PC corpus has 51 byte-identical copies of Harry's C9252A08 model in datasets.arc, including HarryPlayer. The desktop launch transaction now resolves the enabled layers once and propagates their model or DXT1 texture changes into matching embedded section records. Matching requires the section type, stored key, length and original bytes. Different resource variants are preserved. The dataset directory, headers and record lengths are unchanged.

Both load orders were verified on copied PC archives. All 51 embedded copies matched the resolved flat model. The original models.arc and datasets.arc SHA-256 hashes were restored after each order. The model remains to be checked visually in-game. A source regression also covers a same-key, different-byte variant which receives no edit.

A confirmed-exit restoration failed on the installed archive because the original backup is SYSTEM-owned and the file replacement operation merges metadata. A verified same-directory rename restores the original file with its existing metadata. The user's original installed models.arc was restored to SHA-256 F6C29545001DECB78B051DE6B576524071C465718139D8B995A4B01198A1D963, with the completed journal cleared. The Mods page now summarizes the catalog and preferences without enumerating transient native ListView rows during checkbox notifications.

## Level object and portal contributions (Modtest 3)

Modtest 2 user acceptance on 2026-12-20 passed enabling/reorder, Wide Harry, Skinny Harry and restoration with both disabled. The next build displays numbered rows and visible round enable indicators and removes the Status column.

The placement writer handles the existing named PC entity groups decoded by PcLevelPlacementReader. It records the precise position offset and writes only finite XYZ scalars. Object identity, class, script and other serialized bytes stay intact. It supports recognized idols, artifacts, explorers, shamans and effectors. Full static geometry and unknown serialized classes remain outside this editor. Changes to levels.arc propagate to exact matching Levels records in datasets.arc and participate in the same reversible launch staging.

Example authoring (from repository root):

    dotnet $cli arc placements $levelArc a04
    dotnet $cli arc move $levelArc a04 F6FD4063 12.982772 -25.693918 -28.247406 altar-idol-move.croc
    dotnet $cli arc portal 70EBFCA3 0AF1CCFF 70EBFCA3 9.982772 -25.693918 -29.247406 3 altar-jungle-portal.croc

The first example lists editable object IDs. The second moves the Altar of Huitaca idol three units on X and one on Z. The launcher propagated the edit into one exact embedded level copy and restored both original archive hashes in the copied-data test. A portal is a data-only .croc with one level-portal contribution. The app resolves the declared destination and entrance against its existing route table at launch. A session-scoped detector requires an observed outside-to-inside crossing, valid nonloading telemetry and a matching source level. It dispatches the existing verified-helper manual level request once per launched session. Row order breaks simultaneous triggers. The current implementation requires Gizmo to remain open. Portal arrival and idol movement in gameplay are awaiting user tests, and the existing route table does not establish that arbitrary developer levels are safe to load.

The local test build includes both new example packages and the previously accepted Harry mods. The checklist covers only new behavior.

## Portal visibility (Modtest 4)

Modtest 3's relocated idol was confirmed in gameplay. The new helper exposes a PID-scoped, sequence-checked visual channel. It renders a cyan sphere outline and vertical beacon using the existing engine world camera and restores the D3D9 state after drawing. It accepts at most sixteen portal definitions, requires a matching committed world and expires stale snapshots after two seconds. The visible volume uses the same center and radius as the managed trigger. Local Map shows the same radius with its destination label while the launched portal is armed. The marker disappears after firing. Native and managed builds succeeded. Rendering, portal entry and arrival are pending the Modtest 4 gameplay check.
