# DirectInput property identifier correction - 2026-11-16

DirectInputGamepadCapture defined DIPROP_RANGE as a Guid with Data1=4 and passed it by reference to GetProperty. DirectInput's SDK instead defines MAKEDIPROP(prop) as (*(const GUID *)(prop)) in C++ and ((REFGUID)(prop)) in C, and DIPROP_RANGE=MAKEDIPROP(4). It requires the pointer value 4, not a pointer to an allocated Guid containing 4.

Provenance: installed LLVM-MinGW include/dinput.h, lines 831-842, toolchain version llvm-mingw-20260616-ucrt-x86_64. The Core/native registry axis identifiers are unrelated to this COM property encoding.

Changed the COM GetProperty declaration to accept IntPtr and passed new IntPtr(4). Other COM methods retain their existing ABI. This allows supported devices' reported minimum/maximum to reach the existing center/deadzone logic rather than incorrectly falling back after an invalid query. Also widened axis delta and range subtraction before arithmetic to avoid overflow on signed ranges. Existing 20% detection deadzone and native axis/button binding codes remain intact. No guessed signed native registry format introduced.

This fixes a source-level property-query error; it does not prove all devices now work or explain the in-game Look latch. No runtime test yet. Next run: inspect centered raw axis values/ranges; detect both stick directions, POV and stick clicks; verify capture releases and actual gameplay separately.