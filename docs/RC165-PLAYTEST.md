# Gizmo86 RC165 Windows verification

This local test candidate contains RC164 plus a fix for reopening the selected clip without reselecting it. It is not a published release.

- In Files, use copied PC assets only. Open a supported Harry clip and verify the timeline advances, pauses, and seeks. Compare two playback speeds and verify Loop wraps. With Loop off, confirm playback stops at the end and Play restarts it.
- Switch clips or models during playback and confirm the old pose and timer do not carry over. Verify unsupported animation is reported rather than played and does not carry a stale pose. Close the rig preview and confirm its controls and playback stop.
- This is a desktop asset preview test. Do not launch the game or modify native settings, the installed game, or primary saves. Alt-Tab/click-away stability, R6025 on exit and live gameplay features are not verified by this checklist.

- Close and reopen the same clip using both Close rig tools buttons. The toolbar should read Preview clip after either close, and reopen the same clip with transport at frame 1. In Export, the selected asset should still be the clip, not the display model.

