// Turns a memory dump of a loaded PE into a PE file a disassembler will accept.
//
// A loaded image and a file are laid out differently: in memory every section sits at its
// VirtualAddress, while on disk it sits at PointerToRawData. Handing objdump a raw dump
// therefore makes it read the header padding instead of the code. This rewrites each
// section header so PointerToRawData == VirtualAddress and SizeOfRawData == VirtualSize,
// which makes the dump a valid file whose file offsets are RVAs - exactly the layout the
// loader had, so nothing is moved and no byte is invented.
//
//   csc /nologo /out:fix-pe.exe fix-pe.cs
//   fix-pe.exe <dump> <output>

using System;
using System.Globalization;
using System.IO;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: fix-pe <dump> <output>");
            return 2;
        }

        byte[] b = File.ReadAllBytes(args[0]);
        if (b.Length < 0x40 || b[0] != (byte)'M' || b[1] != (byte)'Z')
        {
            Console.Error.WriteLine("not a PE image");
            return 1;
        }

        int pe = BitConverter.ToInt32(b, 0x3C);
        int count = BitConverter.ToUInt16(b, pe + 6);
        int optionalSize = BitConverter.ToUInt16(b, pe + 20);
        int table = pe + 24 + optionalSize;

        // SizeOfHeaders has to cover the section table or a strict loader rejects the file.
        int headersEnd = table + count * 40;
        int aligned = (headersEnd + 0x1FF) / 0x200 * 0x200;
        BitConverter.GetBytes(aligned).CopyTo(b, pe + 24 + 60);
        // No relocations and no line numbers: this image is for reading, not loading.
        BitConverter.GetBytes(0).CopyTo(b, pe + 24 + 32);

        Console.WriteLine("section headers rewritten: PointerToRawData = VirtualAddress");
        for (int i = 0; i < count; i++)
        {
            int offset = table + i * 40;
            uint va = BitConverter.ToUInt32(b, offset + 12);
            uint virtualSize = BitConverter.ToUInt32(b, offset + 8);

            // Clamp to what the dump actually contains: a VirtualSize can exceed the image.
            long end = va + virtualSize;
            uint raw = virtualSize;
            if (end > b.Length)
            {
                end = b.Length;
                raw = end > va ? (uint)(end - va) : 0;
            }

            BitConverter.GetBytes(va).CopyTo(b, offset + 20);      // PointerToRawData
            BitConverter.GetBytes(raw).CopyTo(b, offset + 16);     // SizeOfRawData
            Console.WriteLine("  " + System.Text.Encoding.ASCII.GetString(b, offset, 8).Trim('\0') +
                              "  VA=0x" + va.ToString("X8", CultureInfo.InvariantCulture) +
                              "  rawSize=0x" + raw.ToString("X8", CultureInfo.InvariantCulture));
        }

        File.WriteAllBytes(args[1], b);
        Console.WriteLine("wrote " + args[1] + "  " + b.Length.ToString("N0", CultureInfo.InvariantCulture) + " bytes");
        return 0;
    }
}