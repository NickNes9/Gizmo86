# Local Map player path

Gizmo now keeps a bounded, session-only XY trail from the existing live telemetry samples. The Local Map has a **Harry's path** toggle, off by default. When enabled, the trail is drawn over the level geometry and below the player/location icons. It follows the selected local-map level, survives visits to other Gizmo pages, and resets when the active Pitfall process or level changes.

Sampling keeps meaningful movement points, caps the trail at 2,048 points, and drops 512 oldest points at a time when full. Long jumps are not connected by a line, so teleports do not draw a false path across the level. The height cut does not hide the trail or player markers because both are rendered as map overlays after the geometry.

This is source-only. No build or runtime check was performed. A later gameplay check should confirm the line follows Harry on the X/Y map plane, resets on level changes, remains visible with any Z cut, and can be toggled without affecting the separate Ghost page.
