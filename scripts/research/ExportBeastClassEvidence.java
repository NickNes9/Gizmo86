import ghidra.app.decompiler.DecompInterface;
import ghidra.app.decompiler.DecompileResults;
import ghidra.app.script.GhidraScript;
import ghidra.program.model.data.DataType;
import ghidra.program.model.data.DataTypeComponent;
import ghidra.program.model.data.DataTypeManager;
import ghidra.program.model.data.Structure;
import ghidra.program.model.listing.Function;
import ghidra.program.model.listing.FunctionIterator;
import ghidra.program.model.symbol.Symbol;
import ghidra.program.model.symbol.SymbolIterator;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Paths;
import java.util.List;

public class ExportBeastClassEvidence extends GhidraScript {
    @Override
    protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length < 1) throw new IllegalArgumentException("Usage: ExportBeastClassEvidence.java <output.txt>");
        File output = Paths.get(args[0]).toFile();
        File parent = output.getParentFile();
        if (parent != null && !parent.isDirectory() && !parent.mkdirs()) throw new java.io.IOException("Could not create output directory.");
        try (PrintWriter out = new PrintWriter(new OutputStreamWriter(new FileOutputStream(output), StandardCharsets.UTF_8))) {
            out.println("program=" + currentProgram.getName());
            out.println("executableSHA256=" + currentProgram.getExecutableSHA256());
            out.println();
            out.println("=== Matching structures ===");
            DataTypeManager manager = currentProgram.getDataTypeManager();
            java.util.Iterator<DataType> types = manager.getAllDataTypes();
            while (types.hasNext()) {
                DataType type = types.next();
                String name = type.getName();
                if (!(name.equals("EIBeast") || name.equals("EICharacter") || name.equals("EIGameInstance") ||
                      name.equals("EBeastStateMachine") || name.equals("EBeastState") ||
                      name.equals("EBeastTransition") || name.equals("EBeastCondition") || name.equals("EIBeast_Data") || name.equals("EICharacter_Data") || name.equals("EIGameInstance_Data") || name.equals("EInstance_Data") || name.equals("vtable_EIBeast"))) continue;
                out.println("TYPE " + type.getPathName() + " length=" + type.getLength() + " class=" + type.getClass().getSimpleName());
                if (type instanceof Structure structure) {
                    for (int i = 0; i < structure.getNumComponents(); i++) {
                        DataTypeComponent component = structure.getComponent(i);
                        out.printf("  +0x%X size=0x%X name=%s type=%s%n",
                            component.getOffset(), component.getLength(),
                            component.getFieldName(), component.getDataType().getPathName());
                    }
                }
                out.println();
            }
            out.println("=== Beast-related symbols ===");
            SymbolIterator symbols = currentProgram.getSymbolTable().getAllSymbols(true);
            while (symbols.hasNext()) {
                Symbol symbol = symbols.next();
                String lower = symbol.getName().toLowerCase();
                if (lower.startsWith("vtable_ei") || lower.startsWith("g_typeinfo_ei") || symbol.getName().startsWith("??_7EI")) {
                    out.println(symbol.getAddress() + "\t" + symbol.getName() + "\t" + symbol.getSymbolType());
                }
            }
            out.println();
            out.println("=== Target function decompilation ===");
            DecompInterface decompiler = new DecompInterface();
            decompiler.openProgram(currentProgram);
            try {
                FunctionIterator functions = currentProgram.getFunctionManager().getFunctions(true);
                while (functions.hasNext()) {
                    Function function = functions.next();
                    String name = function.getName();
                    if (!(name.equals("EIBeast_Tick") || name.equals("EIBeast_StepStateMachine") ||
                          name.equals("EIBeast_ProcessStateTransitions") || name.equals("EIBeast_PerformStateSwitch") ||
                          name.equals("EIBeast_SetDead") || name.equals("EIBeast_SetDying") ||
                          name.equals("Script_SetBeastDead"))) continue;
                    out.println("--- " + function.getEntryPoint() + " " + name + " ---");
                    DecompileResults result = decompiler.decompileFunction(function, 45, monitor);
                    if (result.decompileCompleted() && result.getDecompiledFunction() != null)
                        out.println(result.getDecompiledFunction().getC());
                    else out.println("DECOMPILER: " + result.getErrorMessage());
                    out.println();
                }
            } finally {
                decompiler.dispose();
            }
        }
        println("Exported beast structures, symbols, and lifecycle decompilation.");
    }
}