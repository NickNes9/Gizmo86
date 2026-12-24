import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.listing.InstructionIterator;
import ghidra.program.model.symbol.Reference;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.util.LinkedHashSet;
import java.util.Set;

/** Read-only DirectInput8 research export from the existing DaveUltra Ghidra program. */
public class ExportDaveUltraDirectInput8Research extends GhidraScript {
    private static final long[] TARGETS = {
        0x006e8660L, 0x006e88c0L, 0x006e8a80L,
        0x006e9060L, 0x006e9f10L, 0x00797c50L
    };

    @Override
    protected void run() throws Exception {
        File output = new File(java.util.Objects.requireNonNull(System.getProperty("gizmo.output"), "Set -Dgizmo.output to an output file"));
        File parent = output.getParentFile();
        if (parent != null && !parent.isDirectory() && !parent.mkdirs())
            throw new IllegalStateException("Cannot create report directory: " + parent);
        DecompInterface decompiler = new DecompInterface();
        decompiler.openProgram(currentProgram);
        try (PrintWriter out = new PrintWriter(new OutputStreamWriter(new FileOutputStream(output), StandardCharsets.UTF_8))) {
            out.println("# DirectInput8 functions from the existing DaveUltra Ghidra base");
            out.println();
            out.println("Read-only decompiler and cross-reference export. No program labels, comments, bytes, or Ghidra project files are modified by this script.");
            out.println();
            out.println("**Build warning:** the GZF executable hash is `9488b76db09521080d5c0b7b0dbe681bd070842b9bf671b4c8fd573243c6cbea`, different from the supported European PC executable. Addresses below are Ghidra navigation references for this database, not approved runtime hook addresses.");
            out.println();
            for (long offset : TARGETS) {
                Address address = currentProgram.getAddressFactory().getDefaultAddressSpace().getAddress(offset);
                Function function = currentProgram.getFunctionManager().getFunctionAt(address);
                if (function == null) {
                    out.println("## No function found at " + address);
                    out.println();
                    continue;
                }
                out.println("## " + function.getName() + " @ " + function.getEntryPoint());
                out.println();
                out.println("Signature: `" + function.getSignature().toString().replace("`", "'") + "`");
                Set<String> callers = new LinkedHashSet<>();
                for (Reference ref : currentProgram.getReferenceManager().getReferencesTo(function.getEntryPoint())) {
                    Function caller = currentProgram.getFunctionManager().getFunctionContaining(ref.getFromAddress());
                    callers.add((caller == null ? "?" : caller.getName() + " @ " + caller.getEntryPoint()) +
                        " [" + ref.getReferenceType() + " from " + ref.getFromAddress() + "]");
                    if (callers.size() >= 120) break;
                }
                out.println("Call/reference sites: " + (callers.isEmpty() ? "none recorded" : String.join("; ", callers)));
                Set<String> callees = new LinkedHashSet<>();
                InstructionIterator instructions = currentProgram.getListing().getInstructions(function.getBody(), true);
                while (instructions.hasNext()) {
                    Instruction instruction = instructions.next();
                    if (!instruction.getFlowType().isCall()) continue;
                    for (Address destination : instruction.getFlows()) {
                        Function callee = currentProgram.getFunctionManager().getFunctionAt(destination);
                        if (callee == null) callee = currentProgram.getFunctionManager().getFunctionContaining(destination);
                        callees.add((callee == null ? "?" : callee.getName() + " @ " + callee.getEntryPoint()) +
                            " from " + instruction.getAddress());
                    }
                }
                out.println("Direct callees: " + (callees.isEmpty() ? "none resolved" : String.join("; ", callees)));
                DecompileResults result = decompiler.decompileFunction(function, 90, monitor);
                if (result != null && result.getDecompiledFunction() != null) {
                    out.println();
                    out.println("```c");
                    out.println(result.getDecompiledFunction().getC());
                    out.println("```");
                } else {
                    out.println();
                    out.println("Decompile unavailable: " + (result == null ? "no result" : result.getErrorMessage()));
                }
                out.println();
            }
            println("Exported read-only DirectInput8 decompilation and references to " + output.getAbsolutePath());
        } finally {
            decompiler.dispose();
        }
    }
}
