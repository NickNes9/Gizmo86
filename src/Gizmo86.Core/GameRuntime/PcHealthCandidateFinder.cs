using System.Buffers.Binary;
using System.Reflection.PortableExecutable;

namespace Gizmo86.Core.GameRuntime;

public sealed record PcHealthCandidate(uint VtableRva, uint GetterRva, uint SetterRva,
    uint MaxGetterRva, uint CurrentOffset, uint MaximumOffset);

/// <summary>Read-only hints for reviewing a new x86 build. Candidates never authorize live writes.</summary>
public static class PcHealthCandidateFinder
{
    internal sealed record Section(uint Rva, byte[] Bytes, bool Executable);
    private static readonly byte[] GetterPrefix = Convert.FromHexString("558BEC51894DFC8B45FC8B80");
    private static readonly byte[] GetterEnd = Convert.FromHexString("8BE55DC3");
    private static readonly byte[] SetterPrefix = Convert.FromHexString("558BEC83EC0C894DFC");

    public static IReadOnlyList<PcHealthCandidate> Inspect(Stream input)
    {
        if (!input.CanRead || !input.CanSeek || input.Length > 64 * 1024 * 1024)
            throw new InvalidDataException("A readable, seekable PE of at most 64 MB is required.");
        using var pe = new PEReader(input, PEStreamOptions.LeaveOpen);
        var headers = pe.PEHeaders;
        var image = headers.PEHeader;
        if (headers.CoffHeader.Machine != Machine.I386 || image?.Magic != PEMagic.PE32 ||
            image.ImageBase > uint.MaxValue || headers.SectionHeaders.Length > 96)
            throw new InvalidDataException("This inspection supports 32-bit x86 PE files only.");
        var sections = new List<Section>();
        long totalBytes = 0;
        foreach (var section in headers.SectionHeaders)
        {
            if (section.SizeOfRawData == 0) continue;
            if (section.VirtualAddress < 0 || section.SizeOfRawData < 0 || section.PointerToRawData < 0 ||
                (long)section.PointerToRawData + section.SizeOfRawData > input.Length ||
                (totalBytes += section.SizeOfRawData) > 64 * 1024 * 1024)
                throw new InvalidDataException("Invalid PE section bounds.");
            input.Position = section.PointerToRawData;
            byte[] bytes = new byte[section.SizeOfRawData];
            input.ReadExactly(bytes);
            sections.Add(new((uint)section.VirtualAddress, bytes,
                (section.SectionCharacteristics & SectionCharacteristics.MemExecute) != 0));
        }
        return Find(sections, (uint)image.ImageBase);
    }

    internal static IReadOnlyList<PcHealthCandidate> Find(IReadOnlyList<Section> sections, uint imageBase)
    {
        var getters = new Dictionary<uint, uint>();
        foreach (var section in sections.Where(s => s.Executable))
        {
            ReadOnlySpan<byte> data = section.Bytes;
            for (int i = 0; i <= data.Length - 20; i++)
            {
                if (!data.Slice(i, 12).SequenceEqual(GetterPrefix) ||
                    !data.Slice(i + 16, 4).SequenceEqual(GetterEnd)) continue;
                uint offset = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i + 12, 4));
                if (offset is >= 4 and <= 0x10000 && (offset & 3) == 0 &&
                    (ulong)section.Rva + (uint)i <= uint.MaxValue)
                {
                    getters.TryAdd(section.Rva + (uint)i, offset);
                    if (getters.Count > 32768) throw new InvalidDataException("Too many accessor candidates.");
                }
            }
        }

        ReadOnlySpan<byte> CodeAt(uint rva, int length)
        {
            foreach (var s in sections.Where(s => s.Executable))
                if (rva >= s.Rva && (ulong)(rva - s.Rva) + (uint)length <= (ulong)s.Bytes.Length)
                    return s.Bytes.AsSpan((int)(rva - s.Rva), length);
            return ReadOnlySpan<byte>.Empty;
        }
        static bool ContainsInstruction(ReadOnlySpan<byte> code, byte first, byte second, uint offset)
        {
            for (int i = 0; i <= code.Length - 6; i++)
                if (code[i] == first && code[i + 1] == second &&
                    BinaryPrimitives.ReadUInt32LittleEndian(code.Slice(i + 2, 4)) == offset) return true;
            return false;
        }

        var results = new List<PcHealthCandidate>();
        foreach (var section in sections.Where(s => !s.Executable))
        {
            ReadOnlySpan<byte> data = section.Bytes;
            for (int i = 0; i <= data.Length - 12; i += 4)
            {
                uint currentVa = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i, 4));
                uint setterVa = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i + 4, 4));
                uint maximumVa = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(i + 8, 4));
                if (currentVa < imageBase || setterVa < imageBase || maximumVa < imageBase) continue;
                uint current = currentVa - imageBase, setter = setterVa - imageBase, maximum = maximumVa - imageBase;
                if (!getters.TryGetValue(current, out uint currentOffset) ||
                    !getters.TryGetValue(maximum, out uint maxOffset) || maxOffset + 4 != currentOffset) continue;
                var code = CodeAt(setter, 104);
                if (code.IsEmpty || !code[..9].SequenceEqual(SetterPrefix) ||
                    !ContainsInstruction(code, 0x3B, 0x82, maxOffset) ||
                    !ContainsInstruction(code, 0x89, 0x88, currentOffset) ||
                    (ulong)section.Rva + (uint)i < 0x1D8 || (ulong)section.Rva + (uint)i > uint.MaxValue) continue;
                results.Add(new(section.Rva + (uint)i - 0x1D8, current, setter, maximum, currentOffset, maxOffset));
                if (results.Count == 32) return results;
            }
        }
        return results;
    }
}
