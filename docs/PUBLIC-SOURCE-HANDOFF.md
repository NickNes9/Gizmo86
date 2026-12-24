# Public source handoff

This repository contains the application, helper, tests, build scripts and technical research. The Windows release ZIP is distributed separately.

Game-derived interface artwork, the optional Easter egg, raw captures, installations and saves are excluded. The app builds with a generic application mark. Optional images are loaded when present at the paths listed by the conditional EmbeddedResource entries in src/Gizmo86.Next/Gizmo86.Next.csproj. Supply only artwork you have permission to use. These paths are ignored by Git.

Private issue-tracker links and machine-specific paths were removed from the source handoff. Public author credits remain. Integration tests require explicitly configured local fixtures.

Build instructions are in README.md. Live gameplay acceptance remains separate from build and package verification.
