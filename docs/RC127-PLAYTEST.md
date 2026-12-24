# Gizmo86 1.0.2-rc.127 test checklist

Open `PLAYTEST.html` from the extracted candidate folder for the interactive checklist. It saves locally, supports notes, and has **Copy report** and **Download JSON** actions.

Candidate: `Desktop/Gizmo86.exe`

This candidate includes the current workplan implementation plus bounded cutscene/shadow diagnostics. The trace is read-only and is for gathering evidence; it does not fix separate cutscene actors or replace the player shadow.

Known incomplete items: Magic Crystal still requests the Coconut projectile class; live collision-mesh drawing is not established; arbitrary actor spawning/morphing and faithful installable font export are not implemented; weather control still lacks a verified safe scheduler route. The checklist says which of these to skip or treat as a known issue.

For any runtime issue, include the level/scene, exact action, observed result, and relevant Game Log or `gizmo86-d3d9.log` lines. Do not overwrite unknown game helper/config files if settings ownership validation rejects them.
