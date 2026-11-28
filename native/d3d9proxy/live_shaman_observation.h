/* Passive PC Shaman-message trace. It forwards the native message exactly once and
 * records only bounded pre/post state snapshots; it never changes health, items, or saves. */
#ifndef GIZMO86_LIVE_SHAMAN_OBSERVATION_H
#define GIZMO86_LIVE_SHAMAN_OBSERVATION_H

typedef void (__thiscall *BridgeShamanMessageFn)(void *, int, void *, int);
static BridgeShamanMessageFn bridge_shaman_message_original;
static volatile LONG bridge_shaman_observation_installed;

typedef struct {
    DWORD valid;
    DWORD healthMaximum, healthCurrent;
    DWORD canteenCurrent, canteenMaximum;
    BYTE idolCount;
    DWORD smashStrike, superSling, breakdance;
} BridgeShamanSnapshot;

enum {
    BRIDGE_SHAMAN_HEALTH = 1,
    BRIDGE_SHAMAN_CANTEEN = 2,
    BRIDGE_SHAMAN_IDOLS = 4,
    BRIDGE_SHAMAN_MOVES = 8
};

static BOOL BridgeShamanReadSnapshot(BridgeShamanSnapshot *snapshot) {
    if (!snapshot) return FALSE;
    ZeroMemory(snapshot, sizeof(*snapshot));
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL) return FALSE;

    BYTE **playerSlot = (BYTE **)(base + 0x517034);
    if (BridgeRange(playerSlot, sizeof(*playerSlot), FALSE)) {
        BYTE *player = *playerSlot;
        if (BridgeRange(player, 0x19b8, FALSE) && *(DWORD *)player == 0x87d300) {
            DWORD healthMaximum = *(DWORD *)(player + 0x634);
            DWORD healthCurrent = *(DWORD *)(player + 0x638);
            if (healthMaximum >= 1 && healthMaximum <= 10 && healthCurrent <= healthMaximum) {
                snapshot->healthMaximum = healthMaximum;
                snapshot->healthCurrent = healthCurrent;
                snapshot->valid |= BRIDGE_SHAMAN_HEALTH;
            }
            snapshot->smashStrike = *(DWORD *)(player + 0x192c);
            snapshot->superSling = *(DWORD *)(player + 0x190c);
            snapshot->breakdance = *(DWORD *)(player + 0x1914);
            snapshot->valid |= BRIDGE_SHAMAN_MOVES;
        }
    }

    DWORD canteenObject = 0;
    if (BridgeRange(base + 0x4eec58, sizeof(canteenObject), FALSE))
        canteenObject = *(DWORD *)(base + 0x4eec58);
    if (BridgeRange((void *)(uintptr_t)canteenObject, 0x80, FALSE)) {
        DWORD current = *(DWORD *)(uintptr_t)(canteenObject + 0x78);
        DWORD maximum = *(DWORD *)(uintptr_t)(canteenObject + 0x7c);
        if (maximum >= 1 && maximum <= 10 && current <= maximum) {
            snapshot->canteenCurrent = current;
            snapshot->canteenMaximum = maximum;
            snapshot->valid |= BRIDGE_SHAMAN_CANTEEN;
        }
    }

    DWORD idolPointer = 0;
    static const DWORD idolOffsets[] = { 0x5c, 0x00, 0x18 };
    if (BridgeRange(base + 0x5170a0, sizeof(idolPointer), FALSE))
        idolPointer = *(DWORD *)(base + 0x5170a0);
    BOOL idolValid = idolPointer != 0;
    for (unsigned i = 0; idolValid && i < sizeof(idolOffsets) / sizeof(idolOffsets[0]); ++i) {
        DWORD next = 0;
        BYTE *field = (BYTE *)(uintptr_t)idolPointer + idolOffsets[i];
        if (!BridgeRange(field, sizeof(next), FALSE)) { idolValid = FALSE; break; }
        next = *(DWORD *)field;
        idolPointer = next;
        idolValid = idolPointer != 0;
    }
    BYTE *idolCount = (BYTE *)(uintptr_t)idolPointer + 0x39c;
    if (idolValid && BridgeRange(idolCount, sizeof(snapshot->idolCount), FALSE)) {
        snapshot->idolCount = *idolCount;
        snapshot->valid |= BRIDGE_SHAMAN_IDOLS;
    }
    return TRUE;
}

static BOOL BridgeShamanExpectedRewardChanged(int message, const BridgeShamanSnapshot *before,
                                                const BridgeShamanSnapshot *after) {
    if (!before || !after) return FALSE;
    switch (message) {
    case 0x89:
        return (before->valid & after->valid & BRIDGE_SHAMAN_HEALTH) &&
            (before->healthMaximum != after->healthMaximum || before->healthCurrent != after->healthCurrent);
    case 0x8a:
        return (before->valid & after->valid & BRIDGE_SHAMAN_CANTEEN) &&
            (before->canteenMaximum != after->canteenMaximum || before->canteenCurrent != after->canteenCurrent);
    case 0x8b:
        return (before->valid & after->valid & BRIDGE_SHAMAN_MOVES) &&
            before->smashStrike != after->smashStrike;
    case 0x8c:
        return (before->valid & after->valid & BRIDGE_SHAMAN_MOVES) &&
            before->superSling != after->superSling;
    case 0x8d:
        return (before->valid & after->valid & BRIDGE_SHAMAN_MOVES) &&
            before->breakdance != after->breakdance;
    default:
        return FALSE;
    }
}

static const char *BridgeShamanMessageName(int message) {
    switch (message) {
    case 0x89: return "health";
    case 0x8a: return "canteen";
    case 0x8b: return "smash-strike";
    case 0x8c: return "super-sling";
    case 0x8d: return "breakdance";
    default: return "untracked";
    }
}

static void __fastcall BridgeShamanMessage(void *self, void *unused, int message,
                                            void *param1, int param2) {
    (void)unused;
    BOOL tracked = message >= 0x89 && message <= 0x8d;
    BridgeShamanSnapshot before, after;
    if (tracked) {
        BridgeShamanReadSnapshot(&before);
        Log("Shaman message begin: tick=%lu action=%s id=0x%02x self=%p idols=%s:%u health=%s:%lu/%lu canteen=%s:%lu/%lu moves=%s:%lu,%lu,%lu",
            (unsigned long)GetTickCount(), BridgeShamanMessageName(message), message, self,
            before.valid & BRIDGE_SHAMAN_IDOLS ? "valid" : "unknown", (unsigned)before.idolCount,
            before.valid & BRIDGE_SHAMAN_HEALTH ? "valid" : "unknown",
            (unsigned long)before.healthCurrent, (unsigned long)before.healthMaximum,
            before.valid & BRIDGE_SHAMAN_CANTEEN ? "valid" : "unknown",
            (unsigned long)before.canteenCurrent, (unsigned long)before.canteenMaximum,
            before.valid & BRIDGE_SHAMAN_MOVES ? "valid" : "unknown",
            (unsigned long)before.smashStrike, (unsigned long)before.superSling,
            (unsigned long)before.breakdance);
    }

    bridge_shaman_message_original(self, message, param1, param2);

    if (tracked) {
        BridgeShamanReadSnapshot(&after);
        BOOL idolDebit = (before.valid & after.valid & BRIDGE_SHAMAN_IDOLS) &&
            after.idolCount < before.idolCount;
        BOOL rewardChanged = BridgeShamanExpectedRewardChanged(message, &before, &after);
        Log("Shaman message end: tick=%lu action=%s id=0x%02x idols=%s:%u health=%s:%lu/%lu canteen=%s:%lu/%lu moves=%s:%lu,%lu,%lu immediateRewardChange=%d idolDebit=%d",
            (unsigned long)GetTickCount(), BridgeShamanMessageName(message), message,
            after.valid & BRIDGE_SHAMAN_IDOLS ? "valid" : "unknown", (unsigned)after.idolCount,
            after.valid & BRIDGE_SHAMAN_HEALTH ? "valid" : "unknown",
            (unsigned long)after.healthCurrent, (unsigned long)after.healthMaximum,
            after.valid & BRIDGE_SHAMAN_CANTEEN ? "valid" : "unknown",
            (unsigned long)after.canteenCurrent, (unsigned long)after.canteenMaximum,
            after.valid & BRIDGE_SHAMAN_MOVES ? "valid" : "unknown",
            (unsigned long)after.smashStrike, (unsigned long)after.superSling,
            (unsigned long)after.breakdance, rewardChanged ? 1 : 0, idolDebit ? 1 : 0);
    }
}

static BOOL BridgeInstallShamanObservation(void) {
    if (InterlockedCompareExchange(&bridge_shaman_observation_installed, 0, 0)) return TRUE;
    BYTE *base = (BYTE *)GetModuleHandleW(NULL);
    if ((uintptr_t)base != 0x00400000UL || !BridgeFingerprint()) return FALSE;

    /* Archived PC module records the absolute vtable cell at 0x88E484;
     * at the supported 0x400000 image base, its RVA is 0x48E484. */
    void **slot = (void **)(base + 0x48e484);
    void *expected = (void *)(base + 0x12c590);
    if (!BridgeRange(slot, sizeof(*slot), FALSE) || *slot != expected) {
        Log("Shaman observation skipped: retail message vtable target did not match");
        return FALSE;
    }
    DWORD protection, ignored;
    if (!VirtualProtect(slot, sizeof(*slot), PAGE_READWRITE, &protection)) {
        Log("Shaman observation skipped: message vtable cell could not be protected");
        return FALSE;
    }
    bridge_shaman_message_original = (BridgeShamanMessageFn)*slot;
    InterlockedExchangePointer((PVOID volatile *)slot, (PVOID)BridgeShamanMessage);
    BOOL restored = VirtualProtect(slot, sizeof(*slot), protection, &ignored);
    FlushInstructionCache(GetCurrentProcess(), slot, sizeof(*slot));
    InterlockedExchange(&bridge_shaman_observation_installed, 1);
    Log("Shaman message observation installed: original forwarded once; request deltas are diagnostic only; protectionRestored=%d",
        restored ? 1 : 0);
    return TRUE;
}

#endif
