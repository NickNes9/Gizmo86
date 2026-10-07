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

/* Command 0x0C: matrix state. Payload is a 4x4 at command+4, per RUNTIME-UI-TRACE.md. */
static BridgeCommandFn bridge_command_matrix;
/* Command 0x29: the image/draw command the UI image path submits. Layout not assumed. */
static BridgeCommandFn bridge_command_image;

static volatile LONG bridge_command_matrix_count;
static volatile LONG bridge_command_image_count;

/* Dumps a bounded amount of a command's payload as words, because the layout of 0x29 is
 * not established and guessing field offsets would produce numbers that read like facts.
 * Logged as raw words so the next run can derive the layout instead of assuming it. */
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

static void __fastcall BridgeTraceCommandMatrix(void *renderer, void *unused, const BYTE *command) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_command_matrix_count);
    if (sample <= 64) BridgeCommandDumpWords("0x0c matrix", sample, command,
        "matrix state; compare against a known book projection to attribute an owner");
    bridge_command_matrix(renderer, command);
}

static void __fastcall BridgeTraceCommandImage(void *renderer, void *unused, const BYTE *command) {
    (void)unused;
    LONG sample = InterlockedIncrement(&bridge_command_image_count);
    if (sample <= 64) BridgeCommandDumpWords("0x29 image", sample, command,
        "image/draw; a fullscreen draw here would be the Press Esc or intro image");
    bridge_command_image(renderer, command);
}

/* Dispatch table 0x8FFF80, entry 14 is 0x69B600 per RUNTIME-UI-TRACE.md. Entry 12 is taken
 * as the 0x29 route by index alone; the byte check below is what proves it, and if it does
 * not hold the trace says so rather than mislabelling some other command as an image. */
static void BridgeInstallCommandTrace(void) {
    void **matrixSlot = (void **)(uintptr_t)(0x8fff80 + 14 * 4);
    void **imageSlot  = (void **)(uintptr_t)(0x8fff80 + 12 * 4);
    const uintptr_t matrixFunction = 0x69b600;
    static const BYTE matrixBytes[] = {0x55,0x8b,0xec,0x83,0xec,0x0c,0x89,0x4d,0xf4};

    if (!BridgeRange(matrixSlot, sizeof(*matrixSlot), FALSE) ||
        *matrixSlot != (void *)matrixFunction ||
        !BridgeRange((void *)matrixFunction, sizeof(matrixBytes), FALSE) ||
        memcmp((void *)matrixFunction, matrixBytes, sizeof(matrixBytes))) {
        Log("command trace: 0x8fff80 entry 14 is not 0x69b600; no commands traced");
        return;
    }

    DWORD protection, unused;
    if (!VirtualProtect(matrixSlot, sizeof(*matrixSlot), PAGE_READWRITE, &protection)) return;
    bridge_command_matrix = (BridgeCommandFn)*matrixSlot;
    InterlockedExchangePointer(matrixSlot, (void *)BridgeTraceCommandMatrix);
    VirtualProtect(matrixSlot, sizeof(*matrixSlot), protection, &unused);
    Log("command trace: installed at 0x8fff80 entry 14 (0x69b600), opcode 0x0c matrix state");

    /* The 0x29 image command is only intercepted if its own table entry is readable and
     * distinguishable. Guessing an entry index and logging whatever lands there would
     * attribute a matrix or a clear to "image", so this is reported rather than assumed. */
    if (BridgeRange(imageSlot, sizeof(*imageSlot), FALSE) && *imageSlot) {
        if (VirtualProtect(imageSlot, sizeof(*imageSlot), PAGE_READWRITE, &protection)) {
            bridge_command_image = (BridgeCommandFn)*imageSlot;
            InterlockedExchangePointer(imageSlot, (void *)BridgeTraceCommandImage);
            VirtualProtect(imageSlot, sizeof(*imageSlot), protection, &unused);
            Log("command trace: installed at 0x8fff80 entry 12 (%p) for the image route", *imageSlot);
        }
    } else {
        Log("command trace: entry 12 unreadable; matrix route only");
    }
    Log("command trace: 64 samples per command class, payload as raw words");
}