import ghidra.app.script.GhidraScript;
import ghidra.program.model.data.DataType;
import ghidra.program.model.data.DataTypeComponent;
import ghidra.program.model.data.DataTypeManager;
import ghidra.program.model.data.Structure;
import ghidra.program.model.symbol.Symbol;
import ghidra.program.model.symbol.SymbolIterator;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.nio.charset.StandardCharsets;
import java.nio.file.Paths;
import java.util.HashSet;
import java.util.Iterator;
import java.util.Set;

public class ExportBeastVtables extends GhidraScript {
    @Override
    protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length < 1) throw new IllegalArgumentException("Usage: ExportBeastVtables.java <output.tsv>");
        File output = Paths.get(args[0]).toFile();
        File parent = output.getParentFile();
        if (parent != null && !parent.isDirectory() && !parent.mkdirs()) throw new java.io.IOException("Could not create output directory.");
        Set<String> candidates = new HashSet<>();
        try (PrintWriter out = new PrintWriter(new OutputStreamWriter(new FileOutputStream(output), StandardCharsets.UTF_8))) {
            out.println("kind\tname\taddress\tbase-or-layout");
            Iterator<DataType> types = currentProgram.getDataTypeManager().getAllDataTypes();
            while (types.hasNext()) {
                DataType type = types.next();
                if (!type.getName().startsWith("vtable_EI") || !(type instanceof Structure structure)) continue;
                StringBuilder bases = new StringBuilder();
                boolean beast = type.getName().equals("vtable_EIBeast");
                for (int i = 0; i < structure.getNumComponents(); i++) {
                    DataTypeComponent component = structure.getComponent(i);
                    String componentType = component.getDataType().getPathName();
                    if (component.getOffset() == 0) {
                        bases.append(componentType);
                        if (componentType.equals("/vtable_EIBeast")) beast = true;
                    }
                }
                if (beast) {
                    candidates.add(type.getName());
                    out.println("LAYOUT\t" + type.getName() + "\t\t" + bases + "; bytes=" + type.getLength());
                }
            }
            SymbolIterator symbols = currentProgram.getSymbolTable().getAllSymbols(true);
            while (symbols.hasNext()) {
                Symbol symbol = symbols.next();
                if (candidates.contains(symbol.getName())) {
                    out.println("SYMBOL\t" + symbol.getName() + "\t" + symbol.getAddress() + "\t" + symbol.getSymbolType());
                }
            }
        }
        println("Exported " + candidates.size() + " beast-related vtable layouts and addresses.");
    }
}