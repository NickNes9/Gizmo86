using System.Buffers.Binary;
using System.Globalization;
using System.Text;

internal static class PeImageCommand
{
    private const int MaximumSectionCount = 96;
    private const int MaximumOptionalHeaderSize = 4096;
    private const int SectionHeaderSize = 40;

    private sealed record Section(string Name, uint VirtualAddress, uint VirtualSize,
        uint RawSize, uint RawPointer)
    {
        public ulong DeclaredMemorySize => VirtualSize == 0 ? RawSize : VirtualSize;
    }

    private sealed record Image(string Path, long FileSize, ushort Machine, ulong ImageBase,
        uint EntryPointRva, uint ImageSize, uint HeaderSize, uint SectionAlignment,
        uint FileAlignment, IReadOnlyList<Section> Sections);

    public static int Run(string[] args)
    {
        if (args.Length is < 1 or > 3) return Usage();

        string path = args[0];
        string? addressMode = null;
        string? addressText = null;
        if (args.Length > 1)
        {
            if (args.Length != 3 || args[1] is not ("--va" or "--rva" or "--file-offset")) return Usage();
            addressMode = args[1];
            addressText = args[2];
        }

        try
        {
            Image image = Read(path);
            PrintImage(image);
            if (addressText is null) return 0;
            if (!TryParseHex(addressText, out ulong requested))
            {
                Console.Error.WriteLine("Address must be hexadecimal, with or without a 0x prefix.");
                return 2;
            }
            if (addressMode == "--file-offset")
                PrintFileOffsetMapping(image, requested);
            else
                PrintAddressMapping(image, requested, addressMode == "--va");
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
                                   InvalidDataException or ArgumentException or OverflowException)
        {
            Console.Error.WriteLine($"PE inspection failed: {ex.Message}");
            return 1;
        }
    }

    private static Image Read(string path)
    {
        string fullPath = Path.GetFullPath(path);
        using var stream = new FileStream(fullPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        long fileSize = stream.Length;
        if (fileSize < 64) throw new InvalidDataException("File is too small to contain a DOS header.");

        byte[] dos = ReadAt(stream, 0, 64);
        if (BinaryPrimitives.ReadUInt16LittleEndian(dos) != 0x5A4D)
            throw new InvalidDataException("Missing MZ signature.");
        uint peOffsetValue = BinaryPrimitives.ReadUInt32LittleEndian(dos.AsSpan(0x3C));
        long peOffset = peOffsetValue;
        byte[] coff = ReadAt(stream, peOffset, 24);
        if (BinaryPrimitives.ReadUInt32LittleEndian(coff) != 0x00004550)
            throw new InvalidDataException("Missing PE signature.");

        ushort machine = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(4));
        ushort sectionCount = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(6));
        ushort optionalSize = BinaryPrimitives.ReadUInt16LittleEndian(coff.AsSpan(20));
        if (sectionCount is 0 or > MaximumSectionCount)
            throw new InvalidDataException($"Unsupported section count: {sectionCount}.");
        if (optionalSize is < 64 or > MaximumOptionalHeaderSize)
            throw new InvalidDataException($"Unsupported optional-header size: {optionalSize}.");

        long optionalOffset = checked(peOffset + 24);
        byte[] optional = ReadAt(stream, optionalOffset, optionalSize);
        ushort magic = BinaryPrimitives.ReadUInt16LittleEndian(optional);
        ulong imageBase = magic switch
        {
            0x10B when optional.Length >= 64 => BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(28)),
            0x20B when optional.Length >= 64 => BinaryPrimitives.ReadUInt64LittleEndian(optional.AsSpan(24)),
            0x10B => throw new InvalidDataException("Truncated PE32 optional header."),
            0x20B => throw new InvalidDataException("Truncated PE32+ optional header."),
            _ => throw new InvalidDataException($"Unsupported optional-header magic: 0x{magic:X4}.")
        };
        uint entryPoint = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(16));
        uint sectionAlignment = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(32));
        uint fileAlignment = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(36));
        uint imageSize = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(56));
        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(optional.AsSpan(60));
        if (imageSize == 0) throw new InvalidDataException("The PE image has a zero SizeOfImage.");
        if (imageBase > ulong.MaxValue - imageSize)
            throw new InvalidDataException("The preferred image range overflows the address space.");

        long sectionTableOffset = checked(optionalOffset + optionalSize);
        int sectionTableBytes = checked(sectionCount * SectionHeaderSize);
        byte[] sectionTable = ReadAt(stream, sectionTableOffset, sectionTableBytes);
        var sections = new Section[sectionCount];
        for (int i = 0; i < sections.Length; i++)
        {
            ReadOnlySpan<byte> record = sectionTable.AsSpan(i * SectionHeaderSize, SectionHeaderSize);
            int nameLength = record[..8].IndexOf((byte)0);
            if (nameLength < 0) nameLength = 8;
            string name = Encoding.ASCII.GetString(record[..nameLength]);
            sections[i] = new(name,
                BinaryPrimitives.ReadUInt32LittleEndian(record[12..]),
                BinaryPrimitives.ReadUInt32LittleEndian(record[8..]),
                BinaryPrimitives.ReadUInt32LittleEndian(record[16..]),
                BinaryPrimitives.ReadUInt32LittleEndian(record[20..]));
        }

        return new(fullPath, fileSize, machine, imageBase, entryPoint, imageSize,
            headerSize, sectionAlignment, fileAlignment, Array.AsReadOnly(sections));
    }

    private static void PrintImage(Image image)
    {
        Console.WriteLine($"File: {image.Path}");
        Console.WriteLine($"Length: {image.FileSize:N0} bytes");
        Console.WriteLine($"Machine: {MachineName(image.Machine)} (0x{image.Machine:X4})");
        Console.WriteLine($"Image base: 0x{image.ImageBase:X}");
        Console.WriteLine($"Entry point RVA: 0x{image.EntryPointRva:X8}");
        Console.WriteLine($"SizeOfImage: 0x{image.ImageSize:X8}; SizeOfHeaders: 0x{image.HeaderSize:X8}");
        Console.WriteLine($"Section alignment: 0x{image.SectionAlignment:X}; file alignment: 0x{image.FileAlignment:X}");
        Console.WriteLine("Sections:");
        foreach (Section section in image.Sections)
            Console.WriteLine($"  {section.Name,-8} RVA=0x{section.VirtualAddress:X8} virtual=0x{section.VirtualSize:X8} raw=0x{section.RawSize:X8} at file+0x{section.RawPointer:X8}");
    }

    private static void PrintAddressMapping(Image image, ulong requested, bool isVa)
    {
        Console.WriteLine(isVa ? $"\nVA: 0x{requested:X}" : $"\nRVA: 0x{requested:X}");
        Console.WriteLine("Address mapping uses the PE preferred image base; runtime rebasing is not inferred.");
        if (isVa && requested < image.ImageBase)
        {
            Console.WriteLine("The address is below the preferred image base; it is not an image VA.");
            return;
        }
        ulong rva64 = isVa ? requested - image.ImageBase : requested;
        if (rva64 > uint.MaxValue || rva64 >= image.ImageSize)
        {
            Console.WriteLine("The address is outside SizeOfImage.");
            return;
        }
        uint rva = (uint)rva64;
        Console.WriteLine($"RVA: 0x{rva:X8}");
        Console.WriteLine($"Preferred VA: 0x{image.ImageBase + rva:X}");

        if (rva < image.HeaderSize)
        {
            if (rva < (ulong)image.FileSize)
                Console.WriteLine($"Region: PE headers; file offset 0x{rva:X8}");
            else
                Console.WriteLine("Region: headers claim this RVA, but it is beyond the file length.");
            return;
        }

        Section[] matches = image.Sections.Where(section =>
        {
            ulong start = section.VirtualAddress;
            return rva >= start && (ulong)rva - start < section.DeclaredMemorySize;
        }).ToArray();
        if (matches.Length == 0)
        {
            Console.WriteLine("Region: unmapped gap inside SizeOfImage; no section or file offset.");
            return;
        }
        if (matches.Length > 1)
        {
            Console.WriteLine($"Region: ambiguous overlap between {string.Join(", ", matches.Select(section => section.Name))} sections.");
            return;
        }

        Section match = matches[0];
        uint delta = rva - match.VirtualAddress;
        Console.WriteLine($"Section: {match.Name} + 0x{delta:X}");
        if (delta < match.RawSize)
        {
            ulong fileOffset = (ulong)match.RawPointer + delta;
            Console.WriteLine(fileOffset < (ulong)image.FileSize
                ? $"Region: file-backed bytes; file offset 0x{fileOffset:X8}"
                : $"Region: section declares raw bytes at file offset 0x{fileOffset:X8}, beyond file length.");
        }
        else
            Console.WriteLine("Region: virtual-only tail; the PE loader zero-fills it and there is no corresponding file offset.");
    }

    private static void PrintFileOffsetMapping(Image image, ulong offset)
    {
        Console.WriteLine($"\nFile offset: 0x{offset:X}");
        if (offset >= (ulong)image.FileSize)
        {
            Console.WriteLine("The offset is outside the file.");
            return;
        }

        Section[] matches = image.Sections.Where(section =>
        {
            ulong start = section.RawPointer;
            return offset >= start && offset - start < section.RawSize;
        }).ToArray();

        bool inHeaders = offset < image.HeaderSize;
        if (matches.Length > 1 || (inHeaders && matches.Length == 1))
        {
            string names = string.Join(", ", matches.Select(section => section.Name));
            Console.WriteLine(inHeaders
                ? $"Region: ambiguous overlap between PE headers and section {names}."
                : $"Region: ambiguous overlap between sections {names}.");
            return;
        }

        if (matches.Length == 0)
        {
            if (inHeaders)
            {
                if (offset >= image.ImageSize)
                    Console.WriteLine("Region: PE header bytes outside SizeOfImage; no loaded image address.");
                else
                {
                    Console.WriteLine("Region: PE headers.");
                    Console.WriteLine($"RVA: 0x{offset:X8}");
                    Console.WriteLine($"Preferred VA: 0x{image.ImageBase + offset:X}");
                }
            }
            else
                Console.WriteLine("Region: unclaimed file data (such as an overlay); no section RVA or loaded VA.");
            return;
        }

        Section match = matches[0];
        uint delta = checked((uint)(offset - match.RawPointer));
        Console.WriteLine($"Section: {match.Name} + 0x{delta:X}");
        if ((ulong)delta >= match.DeclaredMemorySize)
        {
            Console.WriteLine("The raw bytes extend beyond the section's declared virtual range; no loaded image address.");
            return;
        }

        ulong rva = (ulong)match.VirtualAddress + delta;
        if (rva >= image.ImageSize)
        {
            Console.WriteLine("The section's virtual address is outside SizeOfImage; no loaded image address.");
            return;
        }

        Console.WriteLine($"RVA: 0x{rva:X8}");
        Console.WriteLine($"Preferred VA: 0x{image.ImageBase + rva:X}");
    }

    private static byte[] ReadAt(Stream stream, long offset, int count)
    {
        if (offset < 0 || count < 0 || offset > stream.Length - count)
            throw new InvalidDataException("A PE header or section table points beyond the file.");
        var buffer = new byte[count];
        stream.Position = offset;
        stream.ReadExactly(buffer);
        return buffer;
    }

    private static bool TryParseHex(string text, out ulong value)
    {
        string digits = text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text[2..] : text;
        return ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out value);
    }

    private static string MachineName(ushort machine) => machine switch
    {
        0x014C => "x86",
        0x8664 => "x64",
        0x01C0 or 0x01C2 or 0x01C4 => "ARM",
        0xAA64 => "ARM64",
        _ => "unknown"
    };

    private static int Usage()
    {
        Console.Error.WriteLine("Usage: gizmo86 pe inspect <image.exe> [--va <hex-address> | --rva <hex-address> | --file-offset <hex-offset>]");
        return 2;
    }
}
