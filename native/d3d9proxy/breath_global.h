/* Bounded lookup of the existing R00B breath integer. */
static LONG *BridgeFindBreathGlobal(const BYTE *tree) {
    const DWORD key = 0xaf09e1b0;
    if (!BridgeRange(tree, 0xc, FALSE)) return NULL;
    const BYTE *node = *(const BYTE *const *)(tree + 8);
    for (unsigned depth = 0; node && depth < 64; ++depth) {
        if (!BridgeRange(node, 0x20, FALSE)) return NULL;
        DWORD found = *(const DWORD *)(node + 0x18);
        if (found == key) {
            LONG *value = *(LONG *const *)(node + 0x1c);
            return BridgeRange(value, sizeof(*value), TRUE) && (*value == 0 || *value == 1) ? value : NULL;
        }
        const BYTE *next = *(const BYTE *const *)(node + (found < key ? 4 : 0));
        if (next == node) return NULL;
        node = next;
    }
    return NULL;
}

