import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.FunctionIterator;
import java.nio.file.Files;
import java.nio.file.Path;
import java.nio.charset.StandardCharsets;
import java.io.PrintWriter;
import java.util.Locale;

/** Lists relevant named functions in a copied DaveUltra project. Does not change the program. */
public class ListPcLiveValueFunctions extends GhidraScript {
    @Override
    protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length != 1) throw new IllegalArgumentException("Expected output TSV path");
        try (PrintWriter out = new PrintWriter(Files.newBufferedWriter(Path.of(args[0]), StandardCharsets.UTF_8))) {
            out.println("address\tname");
            FunctionIterator functions = currentProgram.getFunctionManager().getFunctions(true);
            while (functions.hasNext()) {
                monitor.checkCancelled();
                Function f = functions.next();
                String n = f.getName().toLowerCase(Locale.ROOT);
                if (n.contains("health") || n.contains("canteen") || n.contains("unlockitem") ||
                    n.contains("getitembyhash") || n.contains("quickitem") || n.contains("harryblockaction") ||
                    n.contains("harryunblockaction") || n.contains("harryaddinventory") || n.contains("hotbar") ||
                    n.contains("setidol") || n.contains("getidol") || n.contains("breath"))
                    out.printf("%s\t%s%n", f.getEntryPoint(), f.getName());
            }
        }
    }
}
