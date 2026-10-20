# Playable roster probe

Run from the repository root with `GIZMO86_FIXTURE_ROOT` set to a PC game folder containing `Game/data`:

```powershell
$env:GIZMO86_FIXTURE_ROOT = '<game-folder>'
dotnet run --project scripts/research/roster-probe -- scripts/research/roster-probe/requests.json
```

The probe reads the original archives only and writes generated reports and retarget packets beside its executable under the build output directory. It references the current `Gizmo86.Core` project.
