# Gizmo86 1.25.0 local package

## Package verification

The Windows x64 self-contained package was built locally. The release verifier
checked 297 files, the SHA-256 manifest and checksums, the x64 launcher and app,
and the x86 game helper. The build reported Windows-platform analyzer warnings
in the native-settings transaction code. No game was launched for this package.

## Editor status

The Level Editor can edit supported existing placements, scale recognized
platform records, author supported level portals, and change a bounded set of
existing script operands. It cannot create moving-platform behavior or insert
arbitrary new model instances. OBJ imports replace a compatible existing model
resource wherever it is used. See [the editor requirements](LEVEL-EDITOR-REQUIREMENTS.md)
and [placement evidence](research/PC-LEVEL-PLACEMENT-TRANSFORMS.md).

Earlier RC196 offline checks covered project reopen, mixed archive staging and
hash restoration, placement transforms, platform scale and an event operand.
Those results are historical and do not establish gameplay acceptance of 1.25.0.
Live mixed-mod, collision, event, launch and recovery checks remain separate.

## Research references

[Research index](RESEARCH.md) collects the retained format and runtime findings.
[ProdigyWill / PTLE Multiplayer](https://github.com/ProdigyWill/ptle-multiplayer)
is an independent reference for multiplayer and custom-skin workflows. It is not
integrated into this release.

## Distribution

This local package retains the existing game-derived interface artwork.
The original Easter egg artwork is included. Game installations, saves and raw
runtime captures are excluded. Verify redistribution permissions before sharing game-derived art.
