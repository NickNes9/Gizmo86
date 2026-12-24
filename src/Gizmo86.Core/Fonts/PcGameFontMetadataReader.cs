using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Gizmo86.Core.Fonts;

public sealed record PcGameFontGlyph(int CharacterCode, uint SerializedReferenceId,
    int AtlasXStart, int AtlasXEnd, ushort AtlasRow, ushort AtlasPage,
    int LeadingRaw, int BodyRaw, int TrailingRaw)
{
    /// <summary>A visual atlas-order candidate, not a decoded runtime text encoding.</summary>
    public int? PrintableAsciiScalarCandidate { get; init; }
    public string? PrintableAsciiLabelCandidate { get; init; }
    /// <summary>A visual Latin-1 codepoint candidate for the atlas's accented-glyph range.</summary>
    public int? Latin1ScalarCandidate { get; init; }
    public string? Latin1LabelCandidate { get; init; }
}
public sealed record PcGameFontPair(uint PackedKey, ushort KeyLow16, ushort KeyHigh16, int Adjustment)
{
    /// <summary>The current text character; the runtime packs it in the high 16 bits.</summary>
    public ushort CurrentCharacterCode => KeyHigh16;

    /// <summary>The following text character; the runtime packs it in the low 16 bits.</summary>
    public ushort NextCharacterCode => KeyLow16;

    /// <summary>A label candidate when the current code is printable ASCII.</summary>
    public string? CurrentPrintableAsciiCandidate => PrintableAsciiCandidate(CurrentCharacterCode);

    /// <summary>A label candidate when the next code is printable ASCII.</summary>
    public string? NextPrintableAsciiCandidate => PrintableAsciiCandidate(NextCharacterCode);

    /// <summary>A printable-ASCII label candidate for the raw low half.</summary>
    public string? KeyLow16PrintableAsciiCandidate => PrintableAsciiCandidate(KeyLow16);

    /// <summary>A printable-ASCII label candidate for the raw high half.</summary>
    public string? KeyHigh16PrintableAsciiCandidate => PrintableAsciiCandidate(KeyHigh16);

    /// <summary>A visual Latin-1 candidate for the current character code.</summary>
    public string? CurrentLatin1Candidate => Latin1Candidate(CurrentCharacterCode);

    /// <summary>A visual Latin-1 candidate for the following character code.</summary>
    public string? NextLatin1Candidate => Latin1Candidate(NextCharacterCode);

    private static string? PrintableAsciiCandidate(ushort value) => value switch
    {
        32 => "SPACE",
        >= 33 and <= 126 => ((char)value).ToString(),
        _ => null,
    };

    private static string? Latin1Candidate(ushort value) => value switch
    {
        160 => "U+00A0 NO-BREAK SPACE",
        >= 161 and <= 255 => $"U+{value:X4} {(char)value}",
        _ => null,
    };
}
public sealed record PcGameFontMetadata(int SchemaVersion, string Name, string SourceSha256,
    int NominalSizeRaw, int CellHeightRaw, int SizeFlagRaw, string AtlasTextureKey,
    int AtlasWidth, int AtlasHeight, IReadOnlyList<PcGameFontGlyph> Glyphs,
    IReadOnlyList<int> CommonRaw, uint PairMapCapacityRaw, IReadOnlyList<PcGameFontPair> PairAdjustments,
    string Interpretation);

/// <summary>Metadata from two fingerprinted PC resources; candidate labels come from atlas order and do not verify input encoding.</summary>
public static class PcGameFontMetadataReader
{
    public static bool TryRead(ReadOnlyMemory<byte> source, out PcGameFontMetadata? metadata, out string error)
    {
        metadata = null;
        error = "Only the measured PC pitfall_harry and systemfont resource profiles are supported.";
        ReadOnlySpan<byte> data = source.Span;
        if (data.Length is not (8563 or 10000)) return false;
        string hash = Convert.ToHexString(SHA256.HashData(data));
        string name;
        int declaration, mapStart, glyphStart;
        if (hash == "6FBFE9EB226A7B8145082BE83194788132EDD2A801093BA21C75433EE12089C1")
            (name, declaration, mapStart, glyphStart) = ("pitfall_harry", 62, 86, 2148);
        else if (hash == "490D165E4D1778B3CE7155D2B939ED71647EF2AE8CDC912CE7AF9C3D9C317176")
            (name, declaration, mapStart, glyphStart) = ("systemfont", 59, 83, 2145);
        else return false;
        if (I(data, declaration) != 255) return false;
        int size = I(data, declaration + 4), cellHeight = I(data, declaration + 8);
        int sizeFlag = I(data, declaration + 12);
        uint texture = U(data, glyphStart - 13);
        int width = I(data, glyphStart - 9), height = I(data, glyphStart - 5);
        if (size <= 0 || cellHeight <= 0 || width <= 0 || height <= 0) return false;
        var glyphs = new PcGameFontGlyph[255];
        for (int index = 0; index < glyphs.Length; index++)
        {
            int map = mapStart + index * 8, offset = glyphStart + index * 25;
            uint character = U(data, map), reference = U(data, map + 4);
            if (character != (uint)(index + 1) || reference != (uint)(index + 3) || data[offset + 24] != 0xB7)
                return false;
            int x0 = I(data, offset), x1 = I(data, offset + 4);
            ushort row = BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 8)..]);
            ushort page = BinaryPrimitives.ReadUInt16LittleEndian(data[(offset + 10)..]);
            if (x0 < 0 || x1 <= x0 || x1 > width || page != 0 || (long)(row + 1) * cellHeight > height)
                return false;
            int characterCode = (int)character;
            int? asciiScalar = characterCode is >= 32 and <= 126
                ? characterCode
                : null;
            string? asciiLabel = asciiScalar switch
            {
                32 => "SPACE",
                { } scalar => char.ConvertFromUtf32(scalar),
                _ => null,
            };
            int? latin1Scalar = characterCode is >= 160 and <= 255
                ? characterCode
                : null;
            string? latin1Label = latin1Scalar switch
            {
                160 => "U+00A0 NO-BREAK SPACE",
                { } scalar => $"U+{scalar:X4} {char.ConvertFromUtf32(scalar)}",
                _ => null,
            };
            glyphs[index] = new(characterCode, reference, x0, x1, row, page,
                I(data, offset + 12), I(data, offset + 16), I(data, offset + 20))
            {
                PrintableAsciiScalarCandidate = asciiScalar,
                PrintableAsciiLabelCandidate = asciiLabel,
                Latin1ScalarCandidate = latin1Scalar,
                Latin1LabelCandidate = latin1Label,
            };
        }
        int tail = glyphStart + glyphs.Length * 25;
        int[] common = new int[8];
        for (int index = 0; index < common.Length; index++) common[index] = I(data, tail + index * 4);
        uint capacity = U(data, tail + 32), count = U(data, tail + 36);
        if (count > 4096 || tail + 40L + count * 8L != data.Length) return false;
        var pairs = new PcGameFontPair[(int)count];
        for (int index = 0; index < pairs.Length; index++)
        {
            int offset = tail + 40 + index * 8;
            uint key = U(data, offset);
            pairs[index] = new(key, (ushort)(key & 0xffff), (ushort)(key >> 16), I(data, offset + 4));
        }
        string interpretation = name == "pitfall_harry"
            ? "255 declared character records; native field widths and raw character/reference map matched. The renderer uses each input byte or 16-bit code unit directly as the character-map key; values 32–126 align with printable ASCII in the measured atlas. Visual comparison also supports Latin-1 codepoint label candidates for 160–255; 128–159 remain unlabeled because the atlas does not establish their text meanings. This does not prove the game's input encoding. The Harry font has no pair-adjustment records. Common metric meanings and raster orientation remain unresolved."
            : "255 declared character records; native field widths and raw character/reference map matched. The renderer uses each input byte or 16-bit code unit directly as the character-map key; values 32–126 align with printable ASCII in the measured atlas. Visual comparison also supports Latin-1 codepoint label candidates for 160–255; 128–159 remain unlabeled because the atlas does not establish their text meanings. This does not prove the game's input encoding. System-font pair keys encode current character in the high 16 bits and next character in the low 16 bits; the signed adjustment is looked up, scaled, and added to horizontal pen advance. Common metric meanings and raster orientation remain unresolved.";
        metadata = new(2, name, hash, size, cellHeight, sizeFlag, $"0x{texture:X8}", width, height,
            glyphs, common, capacity, pairs, interpretation);
        error = "";
        return true;
    }
    private static int I(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadInt32LittleEndian(data[offset..]);
    private static uint U(ReadOnlySpan<byte> data, int offset) => BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
}
