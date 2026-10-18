# HUD position regression captures - 2026-10-14

These raw D3D9 proxy traces were loose in the project-level logs folder. They are now filed here as research evidence. Each run used the same configured mode: windowed 1280x720, skip_intro=1, hud_position=modern, with helper logging enabled. The process/tick values and hashes identify the exact captures.

The traces record successive checks of the 16:9 HUD corner behavior. Their interpretation and the later accepted HUD behavior are in [RUNTIME-HUD-TRACE.md](../../RUNTIME-HUD-TRACE.md); the project knowledge index is [RESEARCH.md](../../RESEARCH.md).

| Capture | PID | Tick | SHA-256 |
| --- | ---: | ---: | --- |
| **hud-position-regression-1280x720-20261014-2335.log** | 34116 | 38980140 | E10A6FD2AECA174EF34C7393560D3992A5D5421BE9324D178324E2AF80EBD388 |
| **hud-position-regression-1280x720-20261014-2352.log** | 48072 | 40000843 | FDF96F9A2E85B2A91F1BA79911E82DF39EF05FF2B355D88DD94E93D00478A16B |
| **hud-position-regression-1280x720-20261014-2357.log** | 47384 | 40343515 | 3299EC22A3CFE3C55A3E857C2155C857E7CC9F166B4CF9F5399FCC1905EE118F |
| **hud-position-regression-1280x720-20261014.log** | 37772 | 37627812 | 18854B519AABC17988A7380E22D905F2315BFF4A2A37C5A8C618CE915377196C |
