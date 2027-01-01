# Third-party notices

## Jost and Manrope fonts

The desktop UI bundles the variable font files from the Google Fonts repository:

- Jost, designed by Owen Earl: `src/Gizmo86.Next/Assets/Fonts/Jost-Variable.ttf`.
  Source metadata: https://github.com/google/fonts/tree/main/ofl/jost
- Manrope, designed by Mikhail Sharanda: `src/Gizmo86.Next/Assets/Fonts/Manrope-Variable.ttf`.
  Source metadata: https://github.com/google/fonts/tree/main/ofl/manrope

Both families are distributed under the SIL Open Font License 1.1. The original
license texts are included beside each font in the same assets directory and are
copied to the application output with the font files.

## Controller shell artwork

`docs/ui/assets/xbox360-controller-shell.svg` adapts the shell outline from [ChetasLua/xbox360-svg-controller](https://github.com/ChetasLua/xbox360-svg-controller/blob/main/source/controller-base.svg), source blob `b028ee0476d636343925a8258649f8b7d70832c5`. Gizmo rotates and scales the outline, applies its own colors, and draws the interactive input indicators separately. The upstream project uses the MIT license.

```text
MIT License

Copyright (c) 2026 Chetas Lua

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Script function-name table

`src/Gizmo86.Core/Scripts/ScriptTables.json` is copied without modification from [Helco/Pitfall](https://github.com/Helco/Pitfall), commit `5f1b9412d760bb99e2ab48410e8f9b52932e1025` (`ScriptDisassembler/ScriptTables.json`). It supplies function names, argument type codes, and return type codes for the Pitfall event-script disassembly. The upstream repository identifies this material as MIT licensed. The upstream license text contains unfilled `[year]` and `[fullname]` placeholders; they are preserved below as published rather than guessed.

```text
MIT License

Copyright (c) [year] [fullname]

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
```

## Research references

- [Wilster / ProdigyWill — PTLE Multiplayer](https://github.com/ProdigyWill/ptle-multiplayer) — independent multiplayer and custom-skin research reference. No code from this project was incorporated in this package.
