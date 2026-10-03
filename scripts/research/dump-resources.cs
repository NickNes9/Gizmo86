// Reads a Win32 PE and prints its resource tree, dialog templates with every control id,
// and the UTF-16/UTF-8 strings in .rsrc. Static analysis only - no loading, no execution.
//
// The launcher (Start.exe) is unpacked, so this is the authoritative source for the game's
// own settings vocabulary: dialog templates pair each label with the control id the
// configuration utility uses, which is the label-to-slot mapping the registry names k0_*/gp0_*
// only hint at.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

static class DumpResources
{
    static byte[] b;
    static List<(string name, uint va, uint vs, uint rawPtr, uint rawSz)> secs = new();

    static uint U16(int o) => BitConverter.ToUInt16(b, o);
    static uint U32(int o) => BitConverter.ToUInt32(b, o);
    static ushort S16(int o) => BitConverter.ToUInt16(b, o);

    static int R2O(uint rva)
    {
        foreach (var s in secs)
            if (rva >= s.va && rva < s.va + Math.Max(s.vs, s.rawSz))
                return (int)(s.rawPtr + (rva - s.va));
        return -1;
    }

    static int resStart, resEnd;   // bounds of the resource blob being walked

    // sz_Or_Ord strings inside a dialog template are DWORD-aligned, so each one starts on
    // a 4-byte boundary relative to the start of the template. Skipping this reads the title
    // one character early ("ITFALL:" instead of "PITFALL:") and desynchronises every
    // control after it.
    static int Align4(int p, int origin) => origin + ((p - origin + 3) & ~3);

    // sz_Or_Ord: a WORD count then that many UTF-16 chars, or 0xFFFF followed by an ordinal.
    static string SzOrd(int p, out int len)
    {
        len = 0;
        if (p < resStart || p + 2 > resEnd) return "";
        uint c = U16(p);
        if (c == 0xFFFF) { len = 4; return p + 4 <= resEnd ? "#" + S16(p + 2) : "#?"; }
        var sb = new StringBuilder();
        for (uint i = 0; i < c; i++)
        {
            int at = p + 2 + (int)i * 2;
            if (at + 2 > resEnd) break;
            ushort ch = S16(at);
            if (ch == 0) break;
            sb.Append((char)ch);
        }
        len = 2 + (int)c * 2;
        return sb.ToString();
    }

    static void Walk(int off, string path, int depth, int rsrcDir)
    {
        int n = (int)(U16(off + 12) + U16(off + 14));
        for (int i = 0; i < n; i++)
        {
            int e = off + 16 + i * 8;
            uint nm = U32(e), dt = U32(e + 4);
            bool isName = (nm & 0x80000000u) != 0;
            bool isDir = (dt & 0x80000000u) != 0;
            string key;
            if (isName)
            {
                int no = rsrcDir + (int)(nm & 0x7FFFFFFFu);
                uint L = S16(no);
                var sb = new StringBuilder();
                for (uint k = 0; k < L; k++) sb.Append((char)S16(no + 2 + (int)k * 2));
                key = sb.ToString();
            }
            else key = depth switch { 0 => RT((int)nm), 1 => "#" + nm, 2 => "lang" + nm, _ => nm.ToString() };

            int child = rsrcDir + (int)(dt & 0x7FFFFFFFu);
            if (isDir) Walk(child, path + "/" + key, depth + 1, rsrcDir);
            else
            {
                uint rva = U32(child), sz = U32(child + 4);
                int fo = R2O(rva);
                if (fo >= 0) Dump(path + "/" + key, fo, (int)sz);
            }
        }
    }

    static string RT(int id) => id switch
    {
        1 => "CURSOR", 2 => "BITMAP", 3 => "ICON", 4 => "MENU", 5 => "DIALOG",
        6 => "STRING", 9 => "ACCELERATOR", 10 => "RCDATA", 12 => "GROUP_CURSOR",
        14 => "GROUP_ICON", 16 => "VERSION", 24 => "MANIFEST", _ => "RT" + id
    };

    static void Dump(string path, int off, int sz)
    {
        var parts = path.Split('/');
        string kind = parts.Length > 1 ? parts[1] : "";
        if (kind == "DIALOG") Dialog(path, off, sz);
        else Console.WriteLine($"  {path,-34} off 0x{off:X} size {sz}");
    }

    static void Dialog(string path, int off, int sz)
    {
        resStart = off; resEnd = Math.Min(off + sz, b.Length);
        uint ver = U16(off);
        if (ver == 1 && U16(off + 2) == 0xFFFF)
        {
            // DLGTEMPLATEEX. From off+4: helpID(4) exStyle(4) style(4) cDlgItems(2) then
            // x,y,cx,cy(8) - 22 bytes total - and only then the menu/class/title strings.
            int p = off + 4;
            uint exStyle = U32(p + 4), style = U32(p + 8);
            uint items = U16(p + 12);
            Console.WriteLine($"\n=== {path}  DIALOGEX  style=0x{style:X8} ex=0x{exStyle:X8} items={items} bytes={sz}");
            if (p + 14 > resEnd) return; 
            p += 14;
            var x = S16(p); var y = S16(p + 2); var cx = S16(p + 4); var cy = S16(p + 6); p += 8;
            string menu = SzOrd(p, out int l); p = Align4(p + l, off);
            string cls = SzOrd(p, out l); p = Align4(p + l, off);
            string title = SzOrd(p, out l); p = Align4(p + l, off);
            Console.WriteLine($"    rect {x},{y} {cx}x{cy}   class={cls}   menu={menu}");
            Console.WriteLine($"    title: {title}");
            if ((style & 0x40) != 0)
            {
                uint pts = U16(p); p += 2;
                string face = SzOrd(p, out l); p = Align4(p + l, off);
                Console.WriteLine($"    font {face} {pts}pt");
            }

            for (uint i = 0; i < items; i++)
            {
                if (p + 24 > resEnd) { Console.WriteLine("    (truncated)"); return; }
                uint ist = U32(p + 8);
                var ix = S16(p + 12); var iy = S16(p + 14); var iw = S16(p + 16); var ih = S16(p + 18);
                uint id = U32(p + 20);
                p += 24;
                string icls = SzOrd(p, out l); p = Align4(p + l, off);
                string itxt = SzOrd(p, out l); p = Align4(p + l, off);
                if (p + 2 > resEnd) { Console.WriteLine("    (truncated)"); return; }
                uint extra = U16(p); p = Align4(p + 2 + (int)extra, off);
                if (p > resEnd) { Console.WriteLine("    (truncated)"); return; }
                Console.WriteLine($"    id={id,-6} {icls,-18} style=0x{ist:X8} ({ix},{iy}) {iw}x{ih}  \"{itxt}\"");
            }
        }
        else Console.WriteLine($"\n=== {path}  DIALOG (classic) ver={ver} bytes={sz}");
    }

    static int Main(string[] argv)
    {
        if (argv.Length < 1) { Console.Error.WriteLine("usage: dump-resources <pe>"); return 2; }
        b = File.ReadAllBytes(argv[0]);
        int peOff = (int)U32(0x3C);
        if (U16(peOff) != 0x4550) { Console.Error.WriteLine("not a PE"); return 1; }
        int coff = peOff + 4;
        int opt = peOff + 24;
        uint magic = U16(opt);
        int dirOff = magic == 0x10B ? opt + 96 : opt + 112;
        int nsec = (int)U16(coff + 2);
        int optSize = (int)U16(coff + 16);
        Console.WriteLine($"{argv[0]}  magic=0x{magic:X4}  machine=0x{U16(coff):X4}  sections={nsec}");

        int so = opt + optSize;
        for (int i = 0; i < nsec; i++)
        {
            int o = so + i * 40;
            secs.Add((Encoding.ASCII.GetString(b, o, 8).TrimEnd('\0'),
                      U32(o + 12), U32(o + 8), U32(o + 20), U32(o + 16)));
        }

        uint rsrcRva = U32(dirOff + 16);
        if (rsrcRva == 0) { Console.Error.WriteLine("no .rsrc"); return 1; }
        int rsrcDir = R2O(rsrcRva);
        Console.WriteLine($"resource dir rva 0x{rsrcRva:X} -> file 0x{rsrcDir:X}\n");
        Walk(rsrcDir, "", 0, rsrcDir);
        return 0;
    }
}