// Finds the correct string phase for a DLGTEMPLATEEX by scoring candidate offsets.
//
// A DLGTEMPLATEEX header is 26 bytes and its sz_Or_Ord strings must start DWORD-aligned,
// which makes the first string's offset depend on padding rules that differ between
// toolchains. Guessing produced a title one character early, so instead every plausible
// starting offset is tried and each candidate is scored on whether all cDlgItems items
// parse with a sane class, plausible geometry, and no runs past the blob.
//
// Static analysis only.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class ScanDialog
{
    static byte[] b;
    static int off, end;
    static int s16(int o) => BitConverter.ToInt16(b, o);
    static uint u16(int o) => BitConverter.ToUInt16(b, o);
    static uint u32(int o) => BitConverter.ToUInt32(b, o);

    static readonly HashSet<string> Known = new(StringComparer.OrdinalIgnoreCase)
    {
        "Button","Static","SysTabControl32","Edit","ComboBox","ListBox","MS Shell Dlg",
        "msctls_trackbar32","msctls_progress32","ScrollBar","msctls_statusbar32",
        "msctls_trackbar32","SysListView32","SysTreeView32","msctls_updown32"
    };

    static string SzOrd(int p, out int len)
    {
        len = 0;
        if (p < off || p + 2 > end) return null;
        uint c = u16(p);
        if (c == 0xFFFF) { len = 4; return p + 4 <= end ? "#" + u16(p + 2) : "#?"; }
        if (c > 4096) return null;
        var sb = new StringBuilder();
        for (uint i = 0; i < c; i++)
        {
            int at = p + 2 + (int)i * 2;
            if (at + 2 > end) return null;
            ushort ch = (ushort)u16(at);
            if (ch == 0) return null;
            sb.Append((char)ch);
        }
        len = 2 + (int)c * 2;
        return sb.ToString();
    }

    static int Al(int p) => off + ((p - off + 3) & ~3);

    static bool TryParse(int menuStart, out int score, out string title, out int itemsParsed)
    {
        score = 0; title = null; itemsParsed = 0;
        int p = SzOrd(menuStart, out int l) == null ? -1 : menuStart + l;
        if (p < 0) return false;
        p = Al(p);
        string cls = SzOrd(p, out l); if (cls == null) return false; p = Al(p + l);
        title = SzOrd(p, out l); if (title == null) return false; p = Al(p + l);
        uint style = u32(menuStart - 12 + 4);           // style field sits 12 bytes before x
        if ((style & 0x40) != 0)
        {
            if (p + 2 > end) return false;
            p += 2;
            string face = SzOrd(p, out l); if (face == null) return false; p = Al(p + l);
        }
        if (title.Contains("Lost Expedition")) score += 40;
        if (title.Length > 10 && title.Length < 80) score += 5;

        uint want = u16(menuStart - 12 + 2);
        for (int i = 0; i < want; i++)
        {
            if (p + 24 > end) break;
            uint ist = u32(p + 8);
            int ix = s16(p + 12), iy = s16(p + 14), iw = s16(p + 16), ih = s16(p + 18);
            uint id = u32(p + 20);
            p += 24;
            string icls = SzOrd(p, out l); if (icls == null) return false;
            if (!icls.StartsWith("#")) { if (!Known.Contains(icls)) return false; score += 3; }
            p = Al(p + l);
            string itxt = SzOrd(p, out l); if (itxt == null) return false;
            foreach (char ch in itxt) if (ch < 0x20 && ch != '\t') return false;
            p = Al(p + l);
            if (p + 2 > end) return false;
            uint extra = u16(p); p = Al(p + 2 + (int)extra);
            if (ix < -2 || iy < -2 || iw < 0 || ih < 0 || iw > 4000 || ih > 4000) return false;
            if (id > 0x10000 && !icls.StartsWith("#")) { }
            score += 2; itemsParsed++;
        }
        if (itemsParsed == want) score += 60;
        return true;
    }

    static int Main(string[] argv)
    {
        b = File.ReadAllBytes(argv[0]);
        int peOff = (int)u32(0x3C);
        int opt = peOff + 24;
        uint magic = u16(opt);
        int dirOff = magic == 0x10B ? opt + 96 : opt + 112;
        // SizeOfOptionalHeader lives at peOff+20, not peOff+16 (that is NumberOfSymbols).
        int nsec = (int)u16(peOff + 6), optSize = (int)u16(peOff + 20);
        var secs = new List<(uint va, uint vs, uint rawPtr, uint rawSz)>();
        int so = opt + optSize;
        for (int i = 0; i < nsec; i++)
        { int o = so + i * 40; secs.Add((u32(o + 12), u32(o + 8), u32(o + 20), u32(o + 16))); }
        int R2O(uint rva) { foreach (var s in secs) if (rva >= s.va && rva < s.va + Math.Max(s.vs, s.rawSz)) return (int)(s.rawPtr + (rva - s.va)); return -1; }

        uint rsrcRva = u32(dirOff + 16);
        int rd = R2O(rsrcRva);

        // The dialog blob's file offset comes from dump-resources, which already walks the
        // resource tree correctly; passing it in keeps this tool to one job.
        if (argv.Length < 2) { Console.WriteLine("usage: scan-dialog <pe> <dialogBlobFileOffset>"); return 2; }
        off = int.Parse(argv[1], System.Globalization.NumberStyles.HexNumber);
        end = off + 5816;
        Console.WriteLine($"scanning DIALOGEX #102 at 0x{off:X}, {end - off} bytes");
        uint want = u16(off + 16);
        Console.WriteLine($"header: ver={u16(off)} sig=0x{u16(off + 2):X} items={want} " +
                          $"style=0x{u32(off + 12):X8} ex=0x{u32(off + 8):X8}");

        int bestScore = -1, bestStart = -1, bestItems = 0; string bestTitle = null;
        for (int s = off + 18; s < off + 48; s++)
        {
            if (TryParse(s, out int sc, out string t, out int ip) && sc > bestScore)
            { bestScore = sc; bestStart = s; bestTitle = t; bestItems = ip; }
        }
        if (bestStart < 0) { Console.WriteLine("no candidate parsed cleanly"); return 1; }
        Console.WriteLine($"best phase: menu at +{bestStart - off} (abs 0x{bestStart:X}) score={bestScore} items={bestItems}/{want}");
        Console.WriteLine($"title: \"{bestTitle}\"");
        return 0;
    }
}