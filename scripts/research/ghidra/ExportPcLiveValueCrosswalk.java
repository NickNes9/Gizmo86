import ghidra.app.script.GhidraScript;
import ghidra.app.decompiler.DecompInterface;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.Instruction;
import ghidra.program.model.listing.InstructionIterator;
import ghidra.program.model.symbol.Reference;
import ghidra.program.model.address.Address;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.charset.StandardCharsets;
import java.io.PrintWriter;
import java.util.LinkedHashSet;

/** Bounded static research export from a copied Ghidra project. */
public class ExportPcLiveValueCrosswalk extends GhidraScript {
    private static final long[] TARGETS = {0x004aeff0L, 0x004b9e80L, 0x004c1a80L, 0x004c1aa0L,
        0x004e9d30L, 0x004e9e00L, 0x004eabb0L, 0x004ead20L, 0x00505d40L,
        0x00506170L, 0x00506d60L, 0x00506ed0L, 0x005076f0L, 0x0053e7e0L, 0x0053e800L};
    @Override protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length != 1) throw new IllegalArgumentException("Expected output path");
        DecompInterface decompiler = new DecompInterface();
        decompiler.openProgram(currentProgram);
        try (PrintWriter out = new PrintWriter(Files.newBufferedWriter(Path.of(args[0]), StandardCharsets.UTF_8))) {
            out.println("# Static PC live-value crosswalk\n");
            for (long target : TARGETS) {
                monitor.checkCancelled();
                Address addr = currentProgram.getAddressFactory().getDefaultAddressSpace().getAddress(target);
                Function f = currentProgram.getFunctionManager().getFunctionAt(addr);
                if (f == null) { out.println("Missing function " + addr); continue; }
                out.println("## " + f.getName() + " @ " + addr + "\n");
                LinkedHashSet<String> refs = new LinkedHashSet<>();
                for (Reference r : currentProgram.getReferenceManager().getReferencesTo(addr)) {
                    Function caller = currentProgram.getFunctionManager().getFunctionContaining(r.getFromAddress());
                    refs.add(r.getFromAddress() + " " + (caller == null ? "data" : caller.getName()));
                    if (refs.size() >= 80) break;
                }
                out.println("References: " + String.join(", ", refs) + "\n");
                out.println("```asm");
                InstructionIterator it = currentProgram.getListing().getInstructions(f.getBody(), true);
                int count = 0;
                while (it.hasNext() && count++ < 300) {
                    Instruction ins = it.next(); out.println(ins.getAddress() + "  " + ins);
                }
                out.println("```\n");
                var result = decompiler.decompileFunction(f, 30, monitor);
                if (result != null && result.getDecompiledFunction() != null)
                    out.println("```c\n" + result.getDecompiledFunction().getC() + "\n```\n");
            }
        } finally { decompiler.dispose(); }
    }
}
