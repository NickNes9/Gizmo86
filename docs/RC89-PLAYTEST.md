# Gizmo86 1.0.2-rc.89 playtest

This is a focused retry for the item chooser paging issue from RC88.

1. In Pitfall gameplay, open the `Map which item to ...?` screen shown in the report.
2. While that screen is visible, look near the top center for `PGUP < PAGE 1/2 > PGDN`.
3. Press Page Down once. The label should change to page 2 and may say `REOPEN`.
4. If it says `REOPEN`, close and reopen that same chooser. Check that the page-two center choice is the Hand icon and any owned Pogo/Crystal entry is available.
5. Press Page Up to return to page 1; close and reopen if the label says `REOPEN`.

This build now tracks the actual `EUIHudInventoryMapping` chooser render, not only the separate `EUIInventoryMenu` render. If the label still does not appear or Page Up/Down does not change it, stop there and send the `gizmo86-d3d9.log` from the Pitfall game folder; the log distinguishes missing chooser-render callbacks from key polling or native list rebuilding.
