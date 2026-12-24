# Gizmo86 1.25.0

Windows companion toolkit for the PC edition of Pitfall: The Lost Expedition.
The game is not included. Select a legitimately installed copy in Gizmo86.

## Build

Install the .NET SDK pinned in global.json and LLVM-MinGW with x86 and x64
toolchains. On Windows, run:

    .\scripts\publish-v1.ps1 -Version 1.25.0 -Archive

The script writes the self-contained Windows x64 package under artifacts/releases.
The application requires the full Desktop folder and its Data directory.

## Research

See docs/RESEARCH.md for the research index, docs/LEVEL-EDITOR-REQUIREMENTS.md
for editor capabilities and limits, and docs/ for format and runtime notes.
Research findings and historical test reports do not establish live acceptance
of this version. The Level Editor edits supported existing placements and
portal templates; new entity insertion and moving-platform authoring remain open.

## Local data and artwork

Game-derived interface artwork is excluded from this source repository. Optional locally supplied artwork is embedded when present; see the public source handoff.
Game installations, saves, archives and logs are excluded. The original
Easter egg is included. Obtain any permissions needed before distributing this package.
Set GIZMO86_FIXTURE_ROOT, GIZMO86_LOOSE_TREE and GIZMO86_RESEARCH_TREE to
local test fixtures when running optional integration tests.

See [public source handoff](docs/PUBLIC-SOURCE-HANDOFF.md) for distribution checks.
