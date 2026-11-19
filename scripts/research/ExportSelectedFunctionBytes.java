import ghidra.app.script.GhidraScript;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.FunctionIterator;
import ghidra.program.model.listing.InstructionIterator;
import ghidra.program.model.listing.Instruction;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Paths;
import java.util.regex.Pattern;

public class ExportSelectedFunctionBytes extends GhidraScript {
    @Override
    protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length < 1) {
            throw new IllegalArgumentException("Usage: ExportSelectedFunctionBytes.java <output.tsv> [function-regex]");
        }
        Pattern filter = Pattern.compile(args.length > 1 ? args[1] : ".*");
        File output = Paths.get(args[0]).toFile();
        File parent = output.getParentFile();
        if (parent != null && !parent.isDirectory() && !parent.mkdirs()) {
            throw new java.io.IOException("Could not create output directory: " + parent);
        }
        int functionCount = 0;
        int instructionCount = 0;
        try (PrintWriter out = new PrintWriter(new OutputStreamWriter(
                new FileOutputStream(output), StandardCharsets.UTF_8))) {
            out.println("record\taddress\tname\tbytes\ttext");
            FunctionIterator functions = currentProgram.getFunctionManager().getFunctions(true);
            while (functions.hasNext()) {
                Function function = functions.next();
                String name = function.getName();
                if (!filter.matcher(name).matches()) continue;
                functionCount++;
                out.printf("FUNCTION\t%s\t%s\t\t%s%n",
                    function.getEntryPoint(), name,
                    function.getSignature().toString().replace('\t', ' ').replace('\n', ' '));
                InstructionIterator instructions =
                    currentProgram.getListing().getInstructions(function.getBody(), true);
                while (instructions.hasNext()) {
                    Instruction instruction = instructions.next();
                    out.printf("INSTRUCTION\t%s\t%s\t%s\t%s%n",
                        instruction.getAddress(), name,
                        instruction.getBytes().length == 0 ? "" : bytesToHex(instruction.getBytes()),
                        instruction.toString().replace('\t', ' '));
                    instructionCount++;
                }
            }
        }
        println("Exported " + functionCount + " functions and " + instructionCount +
            " instructions from " + currentProgram.getName() + ".");
    }

    private static String bytesToHex(byte[] bytes) {
        StringBuilder result = new StringBuilder(bytes.length * 2);
        for (byte value : bytes) result.append(String.format("%02X", value));
        return result.toString();
    }
}