# Harry animation rotation inspection

Small research helper that prints the rest, first-key, and midpoint quaternions for compressed channels in HarryAnimIdle and HarryAnimRun. It expects a PC game Game\data directory and reads the archives only.

Run from the repository root: dotnet run --project scripts/research/animation-rotation-inspection -- "D:\Games\Pitfall - TLE\Game\data"

The tool is a diagnostic aid; its output is not a runtime retarget profile.