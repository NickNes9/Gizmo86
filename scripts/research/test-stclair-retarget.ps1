[CmdletBinding()]
param([string]$Packet = '', [string]$Header = (Join-Path $PSScriptRoot '../../native/d3d9proxy/animation_retarget.h'),
      [string]$OutputDirectory = (Join-Path $PSScriptRoot '../../build/retarget-test'))
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Resolve-Path $Header))
$end = $source.IndexOf('static DWORD bridge_retarget_last_poll')
if ($end -lt 0) { throw 'Native math boundary not found.' }
$matrixStart = $source.IndexOf('typedef struct BridgeRetargetMatrix {')
$matrixEnd = $source.IndexOf('static BOOL BridgeRetargetMatrixFromPose', $matrixStart)
if ($matrixStart -lt 0 -or $matrixEnd -lt 0) { throw 'Native contact solver boundary not found.' }
$contactMath = $source.Substring($matrixStart, $matrixEnd - $matrixStart)
$prefix = "#include <stddef.h>`n#include <stdint.h>`n#include <stdio.h>`n#include <stdlib.h>`n#include <string.h>`n#include <math.h>`n#include <float.h>`ntypedef unsigned char BYTE;`ntypedef uint32_t DWORD;`ntypedef size_t SIZE_T;`ntypedef int BOOL;`n#define TRUE 1`n#define FALSE 0`n#define ZeroMemory(p,n) memset((p),0,(n))`nstatic DWORD testTick;`nstatic DWORD GetTickCount(void) { return testTick; }`nstatic BOOL BridgeRange(void *p, SIZE_T n, BOOL write) { (void)n; (void)write; return p != NULL; }`n"
$tests = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'retarget-tests.c'))
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$testSource = Join-Path $OutputDirectory 'stclair-retarget-test.c'
$testExecutable = Join-Path $OutputDirectory 'stclair-retarget-test.exe'
[IO.File]::WriteAllText($testSource, $prefix + $source.Substring(0,$end) + $contactMath + $tests, [Text.UTF8Encoding]::new($false))
$compiler = (Get-Command i686-w64-mingw32-clang -ErrorAction Stop).Source
& $compiler --target=i686-w64-windows-gnu -std=c11 -O2 -Wall -Wextra $testSource -o $testExecutable
if ($LASTEXITCODE -ne 0) { throw 'Native retarget test compilation failed.' }
if ($Packet) { & $testExecutable $Packet } else { & $testExecutable }
if ($LASTEXITCODE -ne 0) { throw 'Native retarget assertions failed.' }
