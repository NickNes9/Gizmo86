/* Bounded, read-only trace of the engine's own draw-command queue.
 *
 * Compile with GIZMO_RENDER_TRACE. Changes no command and replaces no native D3D entry;
 * it forwards each command and records what it was.
 *
 * Why this exists, and why the flat-quad trace could not answer the question.
 *
 * Every flat-UI scope so far reports zero entries while the main menu is navigated:
 * EUIDDMenuIconItem, EUIDDShaderIcon, EUIInventoryMenu, EUIMenu and the synchronous
 * matrix enqueue all logged nothing. The scopes that do fire see only book text. So the
 * menu selection squiggle - and the Press Esc page, and the stretched intro image, none of
 * which appear as a quad anywhere - are drawn by a path this instrumentation never reached.
 *
 * The command queue is that path. It is the single boundary every draw must cross
 * regardless of which class issued it, so anything drawn at all shows up here even when
 * its owner class cannot be named. Command 0x29 carries the image/draw state the UI image
 * path submits (docs/RUNTIME-UI-TRACE.md: handler 0x69C760 reaches DrawIndexedPrimitiveUP
 * at 0x69CC35), and 0x0C carries the matrix state the shader/model path submits.
 *
 * The cap is deliberately larger than the flat trace's 8. That cap has been quietly
 * truncating analysis: a run reported "8 scaled, 8 skipped" out of 78 distinct quads, and
 * the 8 was the log limit, not the behaviour. Anything read from a capped log is a
 * statement about the cap.
 */

typedef void (__thiscall *BridgeCommandFn)(void *, const BYTE *);

/* Command 0x0C: matrix state. Payload is a 4x4 at command+4, per RUNTIME-UI-TRACE.md.
 * Command 0x29: the image/draw command the UI image path submits. Layout not assumed.
 *
 * Neither route is named by entry any more. The table is read and every cell logged, then
 * entries 11-16 are hooked unlabelled, because each command carries its own opcode in byte 0
 * and the log should say which entry handles what rather than this file asserting it. */
/* Dispatch table 0x8FFF80, read out of module.bin on 2026-10-07:
 *
 *   entry  9  cell 0x8FFFA4  0x69B150  viewport          (render_trace.h hooks this one)
 *   entry 10  cell 0x8FFFA8  0x000000  empty
 *   entry 11  cell 0x8FFFAC  0x69B250
 *   entry 12  cell 0x8FFFB0  0x69B290
 *   entry 13  cell 0x8FFFB4  0x69B5B0  matrix "kind 13"
 *   entry 14  cell 0x8FFFB8  0x69B600  matrix "kind 14"
 *   entry 15  cell 0x8FFFBC  0x69B650  matrix "kind 15"
 *   entry 16  cell 0x8FFFC0  0x69B7E0
 *
 * Entries 11, 12 and 16 are hooked rather than named. An earlier version hooked entry 14
 * expecting 0x69B600, computed the cell as 0x8FFF80 + 14*4 = 0x8FFFB8, and reported a
 * mismatch - because render_trace.h hooks 0x8FFFB4, which is entry 13. The entry numbering
 * in the research notes is one higher than the arithmetic. Rather than re-guess which entry
 * is the 0x29 image route, all of them are hooked and each logs the opcode byte the command
 * actually carries, so the table identifies itself: byte 0 of every command is its opcode.
 */
/* Entries 11-16 in the table, but only 11, 12 and 16 are hooked here.
 *
 * Entries 13, 14 and 15 belong to render_trace.h, which is installed first and replaces
 * those three cells with its own forwarders. A run showed the collision plainly:
 *
 *   render trace: engine matrix commands 13/14/15 installed
 *   command trace: entry 13 cell 0x8FFFB4 holds 61DA64E0 (expected 0069B5B0)  MISMATCH
 *
 * so the command trace read its own siblings, refused to hook, and traced nothing. Two
 * traces must not fight over the same cell; the three unclaimed entries are taken instead
 * and the matrix three are reported as owned rather than as a mismatch, so the log says
 * which is which.
 *
 * Entries 11, 12 and 16 are the useful ones for this problem anyway: the menu selection
 * squiggle, the Press Esc page and the intro image are draws, not matrix state, and these
 * are the only non-matrix handlers in the block that nothing else claims. */
#define BRIDGE_CMD_TABLE 0x8fff80u
#define BRIDGE_CMD_FIRST 11
#define BRIDGE_CMD_LAST 16
#define BRIDGE_CMD_SLOTS 3

/* Index into the hooked-entry arrays, by table entry. Non-contiguous, and the point of
 * the whole exercise: entries 13-15 are skipped without shifting the others. */
static const unsigned char BridgeCmdEntries[BRIDGE_CMD_SLOTS] = { 11, 12, 16 };
static const uintptr_t BridgeCmdExpected[BRIDGE_CMD_SLOTS] = { 0x69b250, 0x69b290, 0x69b7e0 };

typedef void (__thiscall *BridgeGenericCommandFn)(void *, const BYTE *);
static BridgeGenericCommandFn bridge_command_slots[BRIDGE_CMD_SLOTS];
static volatile LONG bridge_command_slot_samples[BRIDGE_CMD_SLOTS];

static void BridgeCommandDumpWords(const char *label, LONG sample, const BYTE *command,
                                   const char *note) {
    Log("engine command %ld (%s): command=%p op=0x%02x note=%s",
        sample, label, command, command ? command[0] : 0, note);
    if (!BridgeRange(command, 96, FALSE)) return;
    unsigned word;
    for (word = 0; word < 24; ++word) {
        DWORD value = *(const DWORD *)(command + 4 + word * 4);
        Log("engine command %ld word%02u (cmd+%u): 0x%08lx (%lu)",
            sample, word, 4 + word * 4, (unsigned long)value, (unsigned long)value);
    }
}

/* One forwarder per entry, so each keeps its own sample counter and is identified by the
 * index it was hooked at rather than by a name this file would have to invent. */
#define BRIDGE_CMD_FORWARDER(slot, entry) \
    static void __fastcall BridgeTraceCommand##entry(void *renderer, void *unused, const BYTE *command) { \
        (void)unused; \
        LONG sample = InterlockedIncrement(&bridge_command_slot_samples[slot]); \
        if (sample <= 64) { \
            char label[32]; \
            _snprintf_s(label, sizeof(label), _TRUNCATE, "entry %d", entry); \
            BridgeCommandDumpWords(label, sample, command, "opcode is byte 0; payload raw words"); \
        } \
        bridge_command_slots[slot](renderer, command); \
    }

BRIDGE_CMD_FORWARDER(0, 11)
BRIDGE_CMD_FORWARDER(1, 12)
BRIDGE_CMD_FORWARDER(2, 16)

static void *const BridgeForwarders[BRIDGE_CMD_SLOTS] = {
    (void *)BridgeTraceCommand11, (void *)BridgeTraceCommand12, (void *)BridgeTraceCommand16 };

static void BridgeInstallCommandTrace(void) {
    /* Report every cell before touching any, so a collision is visible in the log rather
     * than silently producing a trace of the wrong handler. Entries 13-15 are expected to
     * hold render_trace's forwarders by now: it is installed first and owns them. */
    for (unsigned n = BRIDGE_CMD_FIRST; n <= BRIDGE_CMD_LAST; ++n) {
        void **cell = (void **)(uintptr_t)(BRIDGE_CMD_TABLE + n * 4);
        if (!BridgeRange(cell, sizeof(*cell), FALSE)) {
            Log("command trace: entry %u cell %p unreadable", n, cell);
            return;
        }
        unsigned slot = BRIDGE_CMD_SLOTS;
        for (unsigned s = 0; s < BRIDGE_CMD_SLOTS; ++s)
            if (BridgeCmdEntries[s] == n) { slot = s; break; }
        if (slot < BRIDGE_CMD_SLOTS)
            Log("command trace: entry %u cell %p holds %p (claimed here, expected %p)%s",
                n, cell, *cell, (void *)BridgeCmdExpected[slot],
                *cell == (void *)BridgeCmdExpected[slot] ? "" : "  MISMATCH");
        else
            Log("command trace: entry %u cell %p holds %p (render_trace owns this entry)",
                n, cell, *cell);
    }

    for (unsigned s = 0; s < BRIDGE_CMD_SLOTS; ++s) {
        unsigned n = BridgeCmdEntries[s];
        void **cell = (void **)(uintptr_t)(BRIDGE_CMD_TABLE + n * 4);
        if (*cell != (void *)BridgeCmdExpected[s]) {
            Log("command trace: entry %u is not the measured handler; nothing hooked", n);
            return;
        }
    }

    DWORD protection, unused;
    for (unsigned s = 0; s < BRIDGE_CMD_SLOTS; ++s) {
        unsigned n = BridgeCmdEntries[s];
        void **cell = (void **)(uintptr_t)(BRIDGE_CMD_TABLE + n * 4);
        if (!VirtualProtect(cell, sizeof(*cell), PAGE_READWRITE, &protection)) {
            Log("command trace: entry %u could not be made writable; aborting", n);
            return;
        }
        bridge_command_slots[s] = (BridgeGenericCommandFn)*cell;
        InterlockedExchangePointer(cell, (void *)BridgeForwarders[s]);
        VirtualProtect(cell, sizeof(*cell), protection, &unused);
    }
    Log("command trace: installed at 0x8fff80 entries 11, 12 and 16; entries 13-15 left to "
        "render_trace. 64 samples each, opcode logged per command");
}