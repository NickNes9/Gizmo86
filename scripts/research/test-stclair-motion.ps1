[CmdletBinding()]
param(
    [string]$Header = (Join-Path $PSScriptRoot '../../native/d3d9proxy/animation_retarget.h'),
    [string]$OutputDirectory = (Join-Path $PSScriptRoot '../../build/motion-test')
)
$ErrorActionPreference = 'Stop'
$source = [IO.File]::ReadAllText((Resolve-Path $Header))
$start = $source.IndexOf('static void BridgeRetargetScaleSourceMotion(')
$end = $source.IndexOf('static BOOL BridgeRetargetResolveTarget(', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Native motion function was not found.' }
$nativeFunction = $source.Substring($start, $end - $start)
# Compile the actual source function, not a second implementation of its formula.
$prefix = @'
#include <stdint.h>
#include <stddef.h>
#include <string.h>
#include <math.h>
#include <stdio.h>
#include <stdlib.h>
typedef unsigned char BYTE;
typedef size_t SIZE_T;
#define BRIDGE_POSE_STRIDE 0x30u
#define BRIDGE_RETARGET_BONE_FIXED_ROOT 1u
static struct {
    struct { uint16_t flags; } sourceBones[128];
    float sourceRotationRatios[128];
} bridge_retarget_profile;
'@
$tests = @'
static int checks;
static void require(int pass, const char *description) {
    ++checks;
    if (!pass) { fprintf(stderr, "FAILED: %s\n", description); exit(1); }
}
static float angle(const BYTE *p) {
    float w = *(const float *)(p + 12);
    return 2.0f * acosf(fminf(1.0f, fabsf(w))) * 180.0f / 3.14159265358979323846f;
}
int main(void) {
    BYTE initial[3 * BRIDGE_POSE_STRIDE] = {0};
    BYTE pose[sizeof(initial)];
    for (int i = 0; i < 3; ++i) {
        float *p = (float *)(initial + i * BRIDGE_POSE_STRIDE);
        p[2] = 0.5f; p[3] = 0.8660254037844386f; /* 60 degree rotation */
        p[4] = 0.125f; p[5] = -2.5f; p[6] = -1.75f;
        *(uint32_t *)&p[7] = 7u;
        p[8] = 1.0f; p[9] = 1.25f; p[10] = 0.75f;
        bridge_retarget_profile.sourceRotationRatios[i] = 0.5f;
    }
    bridge_retarget_profile.sourceBones[0].flags = BRIDGE_RETARGET_BONE_FIXED_ROOT;
    bridge_retarget_profile.sourceRotationRatios[2] = 1.0f;
    memcpy(pose, initial, sizeof(pose));
    BridgeRetargetScaleSourceMotion(pose, 3, 1.0f);
    require(memcmp(pose, initial, sizeof(pose)) == 0, "100 percent remains byte exact");
    float previous = -1.0f;
    for (int percent = 0; percent <= 100; ++percent) {
        memcpy(pose, initial, sizeof(pose));
        BridgeRetargetScaleSourceMotion(pose, 3, percent / 100.0f);
        require(memcmp(pose, initial, BRIDGE_POSE_STRIDE) == 0, "fixed root remains byte exact");
        for (int bone = 1; bone < 3; ++bone) {
            require(memcmp(pose + bone * BRIDGE_POSE_STRIDE + 16,
                           initial + bone * BRIDGE_POSE_STRIDE + 16,
                           BRIDGE_POSE_STRIDE - 16) == 0,
                    "translation, scale, flags and padding survive at every strength");
        }
        float current = angle(pose + BRIDGE_POSE_STRIDE);
        require(current + 0.001f >= previous, "angle is monotonic across entire slider");
        require(current <= 60.001f, "correction never amplifies source angle");
        previous = current;
        if (percent == 0) require(current < 0.001f, "zero retains neutral rotation endpoint");
        if (percent == 50) require(fabsf(current - 22.5f) < 0.001f, "half strength retains proportional correction");
        if (percent == 99) require(fabsf(current - 59.103f) < 0.002f, "99 percent approaches legacy continuously");
        if (percent == 50) require(fabsf(angle(pose + 2 * BRIDGE_POSE_STRIDE) - 30.0f) < 0.001f,
                                  "equal-length bone has ordinary rotation damping");
    }
    memcpy(pose, initial, sizeof(pose));
    BridgeRetargetScaleSourceMotion(pose, 3, NAN);
    require(memcmp(pose, initial, sizeof(pose)) == 0, "non-finite strength preserves source pose");
    printf("PASS: %d native motion assertions\n", checks);
    return 0;
}
'@
New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null
$testSource = Join-Path $OutputDirectory 'stclair-motion-test.c'
$testExecutable = Join-Path $OutputDirectory 'stclair-motion-test.exe'
[IO.File]::WriteAllText($testSource, $prefix + "`n" + $nativeFunction + "`n" + $tests,
    [Text.UTF8Encoding]::new($false))
$compiler = (Get-Command i686-w64-mingw32-clang -ErrorAction Stop).Source
& $compiler --target=i686-w64-windows-gnu -std=c11 -O2 -Wall -Wextra $testSource -o $testExecutable
if ($LASTEXITCODE -ne 0) { throw 'Native test compilation failed.' }
& $testExecutable
if ($LASTEXITCODE -ne 0) { throw 'Native motion assertions failed.' }
