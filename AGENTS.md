# Gizmo 86 contributor notes

- Preserve the game's source data. Use the installed PC game read-only until archive writing, validation, and rollback pass on a disposable copy.
- Treat `.TNT` as Gizmo 86's package extension. The game is not known to read it directly.
- Keep parsers, codecs, package logic, and filesystem transactions in `Gizmo86.Core`, independent of Avalonia.
- Cross-platform editor target: Windows, macOS, and Linux. Game launching on other operating systems needs separate verification.
- Do not mark an asset type replaceable based only on successful extraction or preview. Require encode/decode parity and a repeatable in-game check.
- Do not commit game assets or modified game archives.
- Tracked files are stored and checked out with LF; the policy is `.gitattributes` as `* text=auto eol=lf`.
- A working copy checked out before that change may still be CRLF. Re-clone, or delete the files and `git checkout -- .`; the usual re-checkout commands do not rewrite them. Do not run `git add --renormalize .` - it is a no-op here.
- For a byte-exact read use `[System.IO.File]::ReadAllBytes`, or `cmd /c "git cat-file blob <rev>:<path> > file"` for a blob. Never use PowerShell `>` redirection; it is a text pipeline that converts LF to CRLF and mangles non-ASCII bytes.
- Follow `docs/ROADMAP.md`, working one measurable milestone or ticket at a time.
- Write research down. Any finding about the game, its data, or its formats - behavior observed, a field's meaning settled, a probe result, a spec detail, a why - lands in `docs/` as it is discovered, with provenance (where the bytes came from, how the claim was verified). Treat memory as unreliable across sessions; future work reads `docs/RESEARCH.md` for where any topic's knowledge lives rather than re-deriving it.

