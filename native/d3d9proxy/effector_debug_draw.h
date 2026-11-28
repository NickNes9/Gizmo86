/* Opt-in game-side drawing of effectors such as level triggers. This is not
 * collision geometry: the feature is the game's own Effectors Debug Draw flag. */
#ifndef GIZMO86_EFFECTOR_DEBUG_DRAW_H
#define GIZMO86_EFFECTOR_DEBUG_DRAW_H

static volatile BYTE *bridge_effector_flag;
static BYTE bridge_effector_before;

static BOOL BridgeSetEffectorDebugDraw(BOOL enabled) {
    if (!enabled) {
        if (!bridge_effector_flag) return TRUE;
        if (!BridgeRange((const void *)bridge_effector_flag, 1, TRUE)) return FALSE;
        *bridge_effector_flag = bridge_effector_before;
        bridge_effector_flag = NULL;
        return TRUE;
    }
    if (bridge_effector_flag) {
        if (!BridgeRange((const void *)bridge_effector_flag, sizeof(*bridge_effector_flag), TRUE)) {
            bridge_effector_flag = NULL;
            return FALSE;
        }
        /* The active checkbox request already set the game flag. Avoid per-frame writes. */
        return TRUE;
    }

    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    static const BYTE expectedMatrixFunction[] = {
        0x55, 0x8B, 0xEC, 0x83, 0xE4, 0xF0, 0x83, 0xEC, 0x50, 0x89, 0x4C, 0x24
    };

    if ((uintptr_t)base != 0x400000 || !BridgeFingerprint()) {
        Log("effector debug draw: skipped; executable fingerprint does not match the measured PC game");
        return FALSE;
    }
    if (!BridgeRange(base + 0x234AA0, sizeof(expectedMatrixFunction), FALSE) ||
        memcmp(base + 0x234AA0, expectedMatrixFunction, sizeof(expectedMatrixFunction)) != 0) {
        Log("effector debug draw: skipped; code signatures do not match the measured call sites");
        return FALSE;
    }

    volatile BYTE *flag = base + 0x520F3C;
    if (!BridgeRange((const void *)flag, sizeof(*flag), TRUE) || *flag > 1) {
        Log("effector debug draw: skipped; measured global flag is unavailable or unexpected");
        return FALSE;
    }

    bridge_effector_before = *flag;
    bridge_effector_flag = flag;
    *flag = 1;
    Log("effector debug draw: enabled the measured game flag at +0x520F3C; this draws effectors, not collision meshes");
    return TRUE;
}

#endif
