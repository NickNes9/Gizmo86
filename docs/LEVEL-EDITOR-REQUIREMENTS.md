# Level Editor

Open Level Editor as a dedicated menu under Game. Start with an empty scene, a visible ground grid and axes, and a camera ready to orbit, pan, and zoom.

## Place and edit objects

- Browse characters, enemies, plants, structures, props, items, and interactive objects by category. Drag an asset into the viewport and place it where the cursor hits the scene or grid.
- Select objects in the viewport or scene list. Move, rotate, scale, duplicate, and delete them. Show editable X, Y, and Z position, rotation, and scale for the selection.
- Provide perspective and orthographic cameras, including top, front, and side presets. Add wireframe, collision, and effector visibility options.
- Give objects an explicit collision setting. Preview the collision shape independently from the visible mesh.

## Effectors and scripts

- Place and size trigger volumes. Configure entry, exit, or interaction events, then link each event to its target.
- Support level changes with an explicit destination level and entrance, doors and levers, collectible pickups, messages, cutscenes, and script calls. Show the links in the scene and flag broken references before export.

## Import and export

Save and reopen editable scenes with stable object IDs and asset references. Support a Blender exchange workflow for scene geometry, objects, and their transforms. Plan import and export for models, textures, and sounds. Establish a round trip into a disposable PC game copy for one scene with a prop, collision, and a linked level trigger before expanding to complete levels and custom characters.

## Script-free level authoring design (2026-12-21)

### Current foundation

Modtest 9 confirmed the visible portal, its transition to Native Jungle and vanilla restoration. The earlier Altar idol move was also confirmed. The PC placement reader resolves recognized objects to stable IDs, positions and script references. Its writer changes existing XYZ fields and preserves the other serialized bytes. The Level Editor currently previews decoded models and saves a single selection and transform in its own project. It needs a complete editable scene and export integration. Existing PC scripts can be decoded and browsed, but general script compilation and entity/event registration remain research tasks.

### Workspace

Use the Editor level workspace as a scene editor. Keep the top toolbar for New, Open level, Open .croc, Save .croc and Validation. The main canvas shows the loaded level in 3D, with orthographic top/front/side views and optional collision and trigger overlays. The left column hosts the scene hierarchy and asset browser. The inspector on the right displays properties of the selected object, trigger or event. The scene hierarchy distinguishes native objects, modified objects, new objects and Gizmo-managed triggers.

- Load an existing level from the selected installation. Select an existing editable object in the viewport or scene list. Use the translation gizmo or enter XYZ. Save the changed properties using the existing placements contribution. Unsupported transforms remain read-only until their encoding is established.
- Drag a supported asset from the browser onto the scene. The editor assigns an ID and shows its mesh, transform, collision and intended entity class. Adding a native entity requires validation of its serialized record and its dependent assets before the exporter can mark it playable.
- A new trigger is a visible sphere or box. Move or resize the volume and configure its event and action in the inspector. Start with the existing sphere portal, which already works at runtime. A box shape requires a verified detector before being enabled.
- Double-click an entity or trigger to open its event rules. Display references visually as links in the viewport, and keep the underlying names and IDs available for technical users.

### Event builder

Each rule has an event, optional conditions and one or more actions. The UI consists of dropdowns, object selectors, numeric inputs, checkboxes and Add action. Users can start with templates such as Portal, Collectible reward, Door and switch, Timed encounter, and Message on entry. Use a sequential action list first. A node graph can later show conditional branches and links to other events using the same rule data.

| Event | Condition examples | Action examples | Initial implementation |
| --- | --- | --- | --- |
| Player enters an area | Current level, one shot, item owned | Teleport to selected level/entrance | Existing portal route |
| Player leaves an area | Player left the same volume | Reset a rule, show message | Add verified exit detection |
| Player interacts with an object | Interact pressed near selected object | Open door, toggle lever | Requires verified interaction and object binding |
| Collectible picked up | Specific object's ID, count threshold | Mark rule complete, grant reward | Requires authoritative pickup event and grant readback |
| Level entered | Correct committed world | Show message, initialize local variable | Existing level observation; validate each action |
| Timer elapsed | Rule active, elapsed time | Execute next action, spawn enemy | Timer and spawn bindings need validation |

For level changes, use the existing destination/entrance route picker. For inventory actions, use the existing game item catalog. For doors, NPCs and effects, resolve the chosen entity or asset using its actual game class and supported fields. Disabled templates can still be designed in a project, with a validation message that explains the unsupported action.

A user-created rule might display in the editor as follows.

**Jungle entrance**

- When Player enters trigger "Jungle gate"
- If player owns Torch
- Then Display message "The gate is open"
- Then Load Native Jungle via Altar of Huitaca entrance
- Repeat policy Once per visit

Each rule has a stable ID, explicit scope (once per visit, once per session, repeat with cooldown), a source world and an enable state. Persistent completion flags need an explicit save/profile contract. An action list defines order, failure behavior and whether a delayed action is still applicable after a transition. The preview mode can step through a rule with mocked conditions so a modder can see which branch runs before testing.

### Package and execution

Keep .croc as the editable project and playable mod. Extend the manifest with supported contribution types when the corresponding loader has been implemented. Separate existing-object edits, new-entity definitions, trigger volumes and event rules into level-local JSON files, for example:

```text
JungleGate.croc
  manifest.json
  README.md
  levels/a04/placements.json
  levels/a04/triggers/jungle-gate.json
  levels/a04/events/jungle-entrance.json
  models/...
  textures/...
  sounds/...
```

The new trigger/event files above are a proposed format. The existing loader currently accepts placement and level-portal contributions, not generic event files. The editor can compile a simple portal template into the already-supported level-portal definition. For more complex behavior, use a bounded typed rule interpreter with an explicit action registry. Each action must have a verified game interface, supported build checks, execution preconditions, clear result and resource lifetimes. The runtime binds rules to the currently committed world and discards transient actions on a transition. The existing helper supplies the verified portal dispatch route. No arbitrary DLLs, executables, or untrusted scripts need to run.

Treat each edit as a claim on a target entity and property, or a unique new object/rule ID. The top enabled package controls overlapping property edits; independent changes coexist. Cross-mod object or rule references must be declared and validated before launching. Rule priority resolves simultaneous triggers; a rule repeats only according to its configured policy. Preview and package validation should catch missing targets, incompatible classes, unreachable level references, duplicate IDs, unsupported actions, and excessive or cyclic delayed execution.

For game-native scripts in a later phase, lower the same event/action representation to verified VM instructions. Begin with existing isolated scripts and round-trip their understood operands, branches and call signatures. Validate the compiler, script resource IDs, event attachment, world context and archive discovery in a disposable game before exposing each template. New native geometry, collision and entity insertion additionally need writable scene and archive structures, resource identities, and verified level entry and exit. Reading a script call in the corpus establishes availability inside the game, while the invocation and writeback contract still requires proof.

### Implementation order

1. Connect the actual loaded-level scene to existing recognized placements, with move gizmos, object picking, undo/redo and export of the placement contribution. Reopen the same .croc.
2. Add the visual Portal template with editable sphere, destination/entrance picker and visible Local Map marker. Export the already-tested portal definition.
3. Add an event-rule preview and validation system. Implement enter/exit and repeat/cooldown handling using guarded committed-world samples.
4. Verify and add one action at a time through existing supported interfaces, beginning with messages and inventory actions. Require real readback and proper rule lifecycle.
5. Decode and write specific new entity records, beginning with one prop and one collectible using known assets. Then verify interaction, collision and persistence separately.
6. Establish native script compilation and new level registration only after their individual read/write and launch contracts are established.

This design requires no user-authored script code. Advanced users can inspect the generated data and use the eventual script disassembly panel. Each unsupported capability remains visible as an unfinished template rather than a playable promise.

## Implemented first level-editor slice

The Level Editor now reads recognized PC placement records from levels.arc and shows their positions in a top-down, draggable view. XYZ fields and undo/redo operate on the same placement edits. The editor writes only recognized position fields through the existing placements contribution and validates the original archive during packaging. The view currently shows placement markers, not level geometry or collision.

The Trigger graph tab has connected Enter area and Change level nodes. Move the nodes, connect their ports, set the sphere and choose a supported destination/entrance. The graph and its compiled portal are saved together inside the .croc. Existing portals can be reopened and edited. The graph currently compiles only this supported portal template; arbitrary scripts, new entities, and other event actions remain unimplemented.

The Mod Editor now has a folder tree and previews for PNG, OBJ and WAV/GEB. Project-only JSON, text and Markdown can be edited and retained in the package. README is editable and the generated manifest is read-only. Project-only files have no effect on the game. OBJ preview does not follow external material references.

Focused synthetic round-trip tests are in LevelAuthoringTests.cs. Desktop compilation succeeded. The focused test host could not start because access was denied, so execution and live game behavior remain unverified.

## Level and Events implementation plan · Modtest 11 follow-up

1. Audit mixed project loading, contribution identity, merge priority and rollback. Keep unsupported files inert.
2. Load the named PC level mesh and verified placements. Keep the top-down placement view available. Separate mesh coverage from entity markers.
3. Share selection between a categorized hierarchy, Level viewport, XYZ inspector and Events. Q selects, W moves, E rotates, R scales. Persist only verified transform fields.
4. Show matching native script disassembly read-only. Author connected portal nodes using the existing supported route table. Save object edits, portals and compatible model replacements together.
5. Test against copied archives and disposable projects. Check saved data after reopening and applying overlays offline. Visual acceptance and gameplay belong to separate tests.

### First integrated 3D build evidence

The offline harness in artifacts/verification/level-scene-offline loaded copied PC resources from rc170-kbhook-ab-20261204-235025/Game-helper/data. A04 yielded 68,234 static triangles and 52 textures. A01 yielded 28,586 static triangles and 48 textures, plus five flat water footprints. It saved an A04 idol X offset and a portal graph together, reopened the package and checked the merged position and compiled portal X. See result.log and tests-final.log (16 focused tests passed). No game launched.

Level shows the scene, Plan retains marker editing, Events displays selected object coordinates and supports inspecting a unique script CRC match. E/R affect only the marker. Native rotation, scale, generic placed mesh rendering, per-instance model reassignment and arbitrary native script edits are pending. Import OBJ replaces a matching asset globally with compatible topology. Verify projection, camera and input interactively before release.
