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
#define BRIDGE_CMD_TABLE 0x8fff80u
#define BRIDGE_CMD_FIRST 11
#define BRIDGE_CMD_LAST 16

typedef void (__thiscall *BridgeGenericCommandFn)(void *, const BYTE *);
static BridgeGenericCommandFn bridge_command_slots[BRIDGE_CMD_LAST - BRIDGE_CMD_FIRST + 1];
static volatile LONG bridge_command_slot_samples[BRIDGE_CMD_LAST - BRIDGE_CMD_FIRST + 1];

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
#define BRIDGE_CMD_FORWARDER(n) \
    static void __fastcall BridgeTraceCommand##n(void *renderer, void *unused, const BYTE *command) { \
        (void)unused; \
        LONG sample = InterlockedIncrement(&bridge_command_slot_samples[n - BRIDGE_CMD_FIRST]); \
        if (sample <= 64) { \
            char label[32]; \
            _snprintf_s(label, sizeof(label), _TRUNCATE, "entry %d", n); \
            BridgeCommandDumpWords(label, sample, command, "opcode is byte 0; payload raw words"); \
        } \
        bridge_command_slots[n - BRIDGE_CMD_FIRST](renderer, command); \
    }

BRIDGE_CMD_FORWARDER(11)
BRIDGE_CMD_FORWARDER(12)
BRIDGE_CMD_FORWARDER(13)
BRIDGE_CMD_FORWARDER(14)
BRIDGE_CMD_FORWARDER(15)
BRIDGE_CMD_FORWARDER(16)

static void *const BridgeForwarders[BRIDGE_CMD_LAST - BRIDGE_CMD_FIRST + 1] = {
    (void *)BridgeTraceCommand11, (void *)BridgeTraceCommand12, (void *)BridgeTraceCommand13,
    (void *)BridgeTraceCommand14, (void *)BridgeTraceCommand15, (void *)BridgeTraceCommand16 };

static void BridgeInstallCommandTrace(void) {
    static const uintptr_t expected[BRIDGE_CMD_LAST - BRIDGE_CMD_FIRST + 1] = {
        0x69b250, 0x69b290, 0x69b5b0, 0x69b600, 0x69b650, 0x69b7e0 };

    /* Report every cell's actual contents before touching any of them. A table read is the
     * cheapest possible way to find out that an address is wrong, and this diagnostic has
     * already failed once by skipping that step. */
    for (unsigned n = BRIDGE_CMD_FIRST; n <= BRIDGE_CMD_LAST; ++n) {
        void **cell = (void **)(uintptr_t)(BRIDGE_CMD_TABLE + n * 4);
        if (!BridgeRange(cell, sizeof(*cell), FALSE)) {
            Log("command trace: entry %u cell %p unreadable", n, cell);
            return;
        }
        Log("command trace: entry %u cell %p holds %p (expected %p)%s",
            n, cell, *cell, (void *)expected[n - BRIDGE_CMD_FIRST],
            *cell == (void *)expected[n - BRIDGE_CMD_FIRST] ? "" : "  MISMATCH");
    }

    DWORD protection, unused;
    for (unsigned n = BRIDGE_CMD_FIRST; n <= BRIDGE_CMD_LAST; ++n) {
        void **cell = (void **)(uintptr_t)(BRIDGE_CMD_TABLE + n * 4);
        if (*cell != (void *)expected[n - BRIDGE_CMD_FIRST]) {
            Log("command trace: entry %u is not the measured handler; entries %u-%u not hooked",
                n, BRIDGE_CMD_FIRST, BRIDGE_CMD_LAST);
            return;
        }
    }
    for (unsigned n = BRIDGE_CMD_FIRST; n <= BRIDGE_CMD_LAST; ++n) {
        void **cell = (void **)(uintptr_t)(BRIDGE_CMD_TABLE + n * 4);
        if (!VirtualProtect(cell, sizeof(*cell), PAGE_READWRITE, &protection)) {
            Log("command trace: entry %u could not be made writable; aborting", n);
            return;
        }
        bridge_command_slots[n - BRIDGE_CMD_FIRST] = (BridgeGenericCommandFn)*cell;
        InterlockedExchangePointer(cell, (void *)BridgeForwarders[n - BRIDGE_CMD_FIRST]);
        VirtualProtect(cell, sizeof(*cell), protection, &unused);
    }
    Log("command trace: installed at 0x8fff80 entries %d-%d, 64 samples each, opcode logged per command",
        BRIDGE_CMD_FIRST, BRIDGE_CMD_LAST);
}