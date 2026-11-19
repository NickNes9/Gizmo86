namespace Gizmo86.Core.Fonts;

/// <summary>
/// Provides Unicode suggestions for the exact named glyphs found in the measured
/// Pitfall-Regular VFC sample. These are Adobe Glyph List For New Fonts (AGLFN)
/// name mappings; they are not read from the VFC's own character map.
/// </summary>
public static class PitfallVfcGlyphUnicodeMapper
{
    private static readonly IReadOnlyDictionary<string, int> NamedGlyphs = new Dictionary<string, int>(StringComparer.Ordinal)
    {
        ["zero"] = 0x0030, ["one"] = 0x0031, ["two"] = 0x0032, ["three"] = 0x0033,
        ["four"] = 0x0034, ["five"] = 0x0035, ["six"] = 0x0036, ["seven"] = 0x0037,
        ["eight"] = 0x0038, ["nine"] = 0x0039,
        ["parenleft"] = 0x0028, ["parenright"] = 0x0029, ["slash"] = 0x002F,
        ["bracketleft"] = 0x005B, ["bracketright"] = 0x005D, ["backslash"] = 0x005C,
        ["braceleft"] = 0x007B, ["braceright"] = 0x007D, ["bar"] = 0x007C,
        ["tilde"] = 0x02DC, ["asciicircum"] = 0x005E, ["grave"] = 0x0060,
        ["at"] = 0x0040, ["sterling"] = 0x00A3, ["Euro"] = 0x20AC, ["yen"] = 0x00A5,
        ["cent"] = 0x00A2, ["copyright"] = 0x00A9, ["registered"] = 0x00AE,
        ["degree"] = 0x00B0, ["acute"] = 0x00B4, ["comma"] = 0x002C,
        ["less"] = 0x003C, ["greater"] = 0x003E, ["equal"] = 0x003D,
        ["plus"] = 0x002B, ["asterisk"] = 0x002A, ["hyphen"] = 0x002D,
        ["quotesinglbase"] = 0x201A, ["period"] = 0x002E, ["numbersign"] = 0x0023,
        ["dollar"] = 0x0024, ["percent"] = 0x0025, ["ampersand"] = 0x0026,
        ["quoteleft"] = 0x2018, ["multiply"] = 0x00D7, ["divide"] = 0x00F7,
        ["ccedilla"] = 0x00E7, ["Ccedilla"] = 0x00C7, ["eth"] = 0x00F0, ["Eth"] = 0x00D0,
        ["oslash"] = 0x00F8, ["Oslash"] = 0x00D8, ["acircumflex"] = 0x00E2,
        ["Acircumflex"] = 0x00C2, ["atilde"] = 0x00E3, ["Atilde"] = 0x00C3,
        ["aring"] = 0x00E5, ["Aring"] = 0x00C5, ["ae"] = 0x00E6, ["AE"] = 0x00C6,
        ["egrave"] = 0x00E8, ["Egrave"] = 0x00C8, ["eacute"] = 0x00E9, ["Eacute"] = 0x00C9,
        ["ecircumflex"] = 0x00EA, ["Ecircumflex"] = 0x00CA, ["igrave"] = 0x00EC,
        ["Igrave"] = 0x00CC, ["iacute"] = 0x00ED, ["Iacute"] = 0x00CD,
        ["icircumflex"] = 0x00EE, ["Icircumflex"] = 0x00CE, ["ntilde"] = 0x00F1,
        ["Ntilde"] = 0x00D1, ["ograve"] = 0x00F2, ["Ograve"] = 0x00D2,
        ["oacute"] = 0x00F3, ["Oacute"] = 0x00D3, ["ocircumflex"] = 0x00F4,
        ["Ocircumflex"] = 0x00D4, ["otilde"] = 0x00F5, ["Otilde"] = 0x00D5,
        ["ugrave"] = 0x00F9, ["Ugrave"] = 0x00D9, ["uacute"] = 0x00FA,
        ["Uacute"] = 0x00DA, ["ucircumflex"] = 0x00FB, ["Ucircumflex"] = 0x00DB,
        ["yacute"] = 0x00FD, ["Yacute"] = 0x00DD, ["germandbls"] = 0x00DF,
        ["thorn"] = 0x00FE, ["Thorn"] = 0x00DE, ["ydieresis"] = 0x00FF,
        ["adieresis"] = 0x00E4, ["Adieresis"] = 0x00C4, ["edieresis"] = 0x00EB,
        ["Edieresis"] = 0x00CB, ["idieresis"] = 0x00EF, ["Idieresis"] = 0x00CF,
        ["odieresis"] = 0x00F6, ["Odieresis"] = 0x00D6, ["udieresis"] = 0x00FC,
        ["Udieresis"] = 0x00DC, ["questiondown"] = 0x00BF, ["exclamdown"] = 0x00A1,
        ["colon"] = 0x003A, ["semicolon"] = 0x003B, ["question"] = 0x003F,
        ["quotedblbase"] = 0x201E, ["Agrave"] = 0x00C0, ["dcroat"] = 0x0111,
        ["Dcroat"] = 0x0110
    };

    public static bool TryMap(string glyphName, out int unicodeScalar)
    {
        ArgumentNullException.ThrowIfNull(glyphName);

        if (glyphName.Length == 1 && IsAsciiLetter(glyphName[0]))
        {
            unicodeScalar = glyphName[0];
            return true;
        }

        return NamedGlyphs.TryGetValue(glyphName, out unicodeScalar);
    }

    private static bool IsAsciiLetter(char value) =>
        value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';
}
