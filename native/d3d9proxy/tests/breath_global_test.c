#include <windows.h>
#include <stdint.h>
#include <stdio.h>
#include <string.h>

static BYTE tree[12], nodes[3][32];
static LONG value;
static BOOL valueWritable = TRUE;
static BOOL BridgeRange(const void *p, SIZE_T n, BOOL writable) {
    uintptr_t x = (uintptr_t)p;
    if (p == &value && n == sizeof(value)) return !writable || valueWritable;
    if (writable) return FALSE;
    if (x == (uintptr_t)tree && n <= sizeof(tree)) return TRUE;
    for (unsigned i = 0; i < 3; ++i)
        if (x == (uintptr_t)nodes[i] && n <= sizeof(nodes[i])) return TRUE;
    return FALSE;
}
#include "../breath_global.h"
static void put(BYTE *p, unsigned offset, uintptr_t x) { *(uintptr_t *)(p + offset) = x; }
static int check(BOOL ok, const char *name) {
    if (!ok) { printf("FAIL %s\n", name); return 1; }
    printf("PASS %s\n", name); return 0;
}
int main(void) {
    if (sizeof(void *) != 4) return 2;
    int failures = 0;
    memset(tree, 0, sizeof(tree)); memset(nodes, 0, sizeof(nodes));
    failures += check(!BridgeFindBreathGlobal(tree), "empty tree");
    put(tree, 8, (uintptr_t)nodes[0]);
    put(nodes[0], 0x18, 0x100);
    put(nodes[0], 4, (uintptr_t)nodes[1]);
    put(nodes[1], 0x18, 0xffffffff);
    put(nodes[1], 0, (uintptr_t)nodes[2]);
    put(nodes[2], 0x18, 0xaf09e1b0);
    put(nodes[2], 0x1c, (uintptr_t)&value);
    value = 1;
    failures += check(BridgeFindBreathGlobal(tree) == &value, "ordered lookup");
    value = 2;
    failures += check(!BridgeFindBreathGlobal(tree), "unexpected value");
    value = 0; valueWritable = FALSE;
    failures += check(!BridgeFindBreathGlobal(tree), "read-only value");
    valueWritable = TRUE; put(nodes[2], 0x18, 0x123);
    put(nodes[2], 4, (uintptr_t)nodes[2]);
    failures += check(!BridgeFindBreathGlobal(tree), "self cycle");
    put(nodes[2], 4, 1);
    failures += check(!BridgeFindBreathGlobal(tree), "invalid child");
    return failures ? 1 : 0;
}
