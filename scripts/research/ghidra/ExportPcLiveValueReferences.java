import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.listing.Function;
import ghidra.program.model.symbol.Reference;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.charset.StandardCharsets;
import java.io.PrintWriter;

/** Lists existing references to the current Gizmo PC data addresses in a copied Ghidra project. */
public class ExportPcLiveValueReferences extends GhidraScript {
    private static final long[] TARGETS = {0x917034L, 0x9170a0L, 0x8eec58L, 0x8eec68L,
        0x8eeba4L, 0x8eec84L, 0x91062cL, 0x910630L, 0x90da18L, 0x87d300L, 0x881168L};
    @Override protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length != 1) throw new IllegalArgumentException("Expected output path");
        try (PrintWriter out = new PrintWriter(Files.newBufferedWriter(Path.of(args[0]), StandardCharsets.UTF_8))) {
            for (long target : TARGETS) {
                Address addr = currentProgram.getAddressFactory().getDefaultAddressSpace().getAddress(target);
                out.println("## " + addr);
                int count = 0;
                for (Reference r : currentProgram.getReferenceManager().getReferencesTo(addr)) {
                    Function f = currentProgram.getFunctionManager().getFunctionContaining(r.getFromAddress());
                    out.println(r.getFromAddress() + " " + r.getReferenceType() + " " + (f == null ? "data" : f.getName()) +
                        " " + currentProgram.getListing().getInstructionAt(r.getFromAddress()));
                    if (++count >= 100) break;
                }
            }
        }
    }
}
