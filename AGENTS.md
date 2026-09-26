# Gizmo 86 contributor notes

- Preserve the game's source data. Use the installed PC game read-only until archive writing, validation, and rollback pass on a disposable copy.
- Treat `.TNT` as Gizmo 86's package extension. The game is not known to read it directly.
- Keep parsers, codecs, package logic, and filesystem transactions in `Gizmo86.Core`, independent of Avalonia.
- Cross-platform editor target: Windows, macOS, and Linux. Game launching on other operating systems needs separate verification.
- Do not mark an asset type replaceable based only on successful extraction or preview. Require encode/decode parity and a repeatable in-game check.
- Do not commit game assets or modified game archives.
- Follow `docs/ROADMAP.md`, working one measurable milestone or ticket at a time.

