import ghidra.app.script.GhidraScript;
import ghidra.program.model.address.Address;
import ghidra.program.model.symbol.Symbol;
import ghidra.program.model.symbol.SymbolIterator;
import java.io.File;
import java.io.FileOutputStream;
import java.io.OutputStreamWriter;
import java.io.PrintWriter;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.charset.StandardCharsets;
import java.nio.file.Paths;

public class ExportBeastTypeGraph extends GhidraScript {
    private int readInt(Address address) throws Exception {
        byte[] bytes = new byte[4];
        currentProgram.getMemory().getBytes(address, bytes);
        return ByteBuffer.wrap(bytes).order(ByteOrder.LITTLE_ENDIAN).getInt();
    }
    private String readCString(long rawAddress) throws Exception {
        Address address = toAddr(Integer.toUnsignedLong((int)rawAddress));
        StringBuilder text = new StringBuilder();
        for (int i = 0; i < 128; i++) {
            byte b = currentProgram.getMemory().getByte(address.add(i));
            if (b == 0) break;
            if (b < 32 || b > 126) return "";
            text.append((char)b);
        }
        return text.toString();
    }
    private String hex(byte[] bytes) {
        StringBuilder text = new StringBuilder();
        for (byte b : bytes) text.append(String.format("%02X", b));
        return text.toString();
    }
    @Override
    protected void run() throws Exception {
        String[] args = getScriptArgs();
        if (args.length < 1) throw new IllegalArgumentException("Usage: ExportBeastTypeGraph.java <output.tsv>");
        File output = Paths.get(args[0]).toFile();
        File parent = output.getParentFile();
        if (parent != null && !parent.isDirectory() && !parent.mkdirs()) throw new java.io.IOException("Could not create output directory.");
        try (PrintWriter out = new PrintWriter(new OutputStreamWriter(new FileOutputStream(output), StandardCharsets.UTF_8))) {
            out.println("kind\tsymbol\taddress\ttype-name\tparent-address\tbytes-or-slot\tfirst-vtable-word");
            SymbolIterator symbols = currentProgram.getSymbolTable().getAllSymbols(true);
            while (symbols.hasNext()) {
                Symbol symbol = symbols.next();
                String name = symbol.getName();
                if (name.startsWith("g_typeInfo_EI")) {
                    byte[] record = new byte[0x24];
                    try {
                        currentProgram.getMemory().getBytes(symbol.getAddress(), record);
                        int typeNamePointer = readInt(symbol.getAddress().add(0x0c));
                        int parentPointer = readInt(symbol.getAddress().add(0x18));
                        out.println("TYPEINFO\t" + name + "\t" + symbol.getAddress() + "\t" +
                            readCString(Integer.toUnsignedLong(typeNamePointer)) + "\t" +
                            String.format("%08X", parentPointer) + "\t" + hex(record));
                    } catch (Exception e) {
                        out.println("TYPEINFO-ERROR\t" + name + "\t" + symbol.getAddress() + "\t\t\t" + e.getMessage());
                    }
                } else if (name.startsWith("vtable_EI")) {
                    try {
                        byte[] firstWord = new byte[4];
                        currentProgram.getMemory().getBytes(symbol.getAddress(), firstWord);
                        int slot = readInt(symbol.getAddress().add(0x150));
                        out.println("VTABLE\t" + name + "\t" + symbol.getAddress() + "\t\t\t" +
                            String.format("%08X", slot) + "\t" + hex(firstWord));
                    } catch (Exception e) {
                        out.println("VTABLE-ERROR\t" + name + "\t" + symbol.getAddress() + "\t\t\t" + e.getMessage());
                    }
                }
            }
        }
        println("Exported ETypeInfo records and EI vtable state-machine slots.");
    }
}
