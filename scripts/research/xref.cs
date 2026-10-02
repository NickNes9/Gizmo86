// Finds cross-references to a string inside a blob of concatenated process regions.
//
// Every copy of the text is located first, then every 4-byte pointer to any of those copies
// is located. Doing it in that order matters: the same string exists in more than one region,
// and a pointer to one copy says nothing about the other.
//
//   csc /nologo /out:xref.exe xref.cs
//   xref <blob> <map> <text>

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("usage: xref <blob> <map> <text>");
            return 2;
        }

        byte[] blob = File.ReadAllBytes(args[0]);
        var map = ReadMap(args[1]);

        Console.WriteLine("blob: " + blob.Length.ToString("N0", CultureInfo.InvariantCulture) +
                          " bytes, " + map.Count + " regions");
        Console.WriteLine("looking for: " + args[2]);
        Console.WriteLine();

        var needle = Encoding.ASCII.GetBytes(args[2]);
        var copies = new List<int>();
        for (int i = 0; i <= blob.Length - needle.Length; i++)
        {
            if (blob[i] != needle[0]) continue;
            bool ok = true;
            for (int j = 1; j < needle.Length; j++) if (blob[i + j] != needle[j]) { ok = false; break; }
            if (ok) copies.Add(i);
        }

        Console.WriteLine("copies of the text: " + copies.Count);
        foreach (int copy in copies)
        {
            Region region = Find(map, copy);
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  blob 0x{0:X8}  {1}  absolute 0x{2:X10}",
                copy, region.Describe(), region.Start + (copy - region.BlobStart)));
        }
        if (copies.Count == 0) return 1;

        Console.WriteLine();
        Console.WriteLine("=== pointers to each copy ===");
        var targets = new HashSet<int>();
        foreach (int copy in copies)
        {
            Region region = Find(map, copy);
            targets.Add((int)(region.Start + (copy - region.BlobStart)));
        }

        foreach (int target in targets)
        {
            var pattern = BitConverter.GetBytes((uint)target);
            var hits = new List<int>();
            for (int i = 0; i <= blob.Length - 4; i++)
            {
                if (blob[i] != pattern[0]) continue;
                if (blob[i + 1] != pattern[1] || blob[i + 2] != pattern[2] || blob[i + 3] != pattern[3]) continue;
                hits.Add(i);
            }
            Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                "  target 0x{0:X10}: {1} reference(s)", target, hits.Count));
            foreach (int hit in hits)
            {
                Region region = Find(map, hit);
                Console.WriteLine(string.Format(CultureInfo.InvariantCulture,
                    "     blob 0x{0:X8}  absolute 0x{1:X10}  {2}", hit, region.Start + (hit - region.BlobStart), region.Describe()));
            }
        }
        return 0;
    }

    private sealed class Region
    {
        public long Start;
        public long BlobStart;
        public long BlobEnd;
        public uint Protect;
        public string Kind;

        public bool Contains(int blobOffset) { return blobOffset >= BlobStart && blobOffset < BlobEnd; }

        public string Describe()
        {
            string kind = Kind == "image" ? "module" : "private";
            string x = ((Protect & 0x04) != 0 || (Protect & 0x20) != 0 || (Protect & 0x40) != 0) ? ", exec" : string.Empty;
            return kind + x;
        }
    }

    private static List<Region> ReadMap(string path)
    {
        var regions = new List<Region>();
        if (!File.Exists(path)) return regions;
        foreach (string line in File.ReadAllLines(path))
        {
            if (line.StartsWith("#") || line.Trim().Length == 0) continue;
            var parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 6) continue;
            if (parts.Length < 6) continue;
            long start = long.Parse(parts[0].Replace("0x", ""), NumberStyles.HexNumber);
            long end = long.Parse(parts[1].Replace("0x", ""), NumberStyles.HexNumber);
            // "blob" and the offset are separate tokens, so find the offset by name rather
            // than by position.
            int blobIndex = Array.FindIndex(parts, delegate(string s) { return s == "blob"; });
            if (blobIndex < 0 || blobIndex + 1 >= parts.Length) continue;
            int blobStart = (int)long.Parse(parts[blobIndex + 1].Replace("0x", ""), NumberStyles.HexNumber);
            regions.Add(new Region
            {
                Start = start,
                BlobStart = blobStart,
                BlobEnd = blobStart + (end - start),
                Protect = uint.Parse(parts[2].Replace("0x", ""), NumberStyles.HexNumber),
                Kind = parts[3],
            });
        }
        return regions;
    }

    private static Region Find(List<Region> map, int blobOffset)
    {
        foreach (Region region in map) if (region.Contains(blobOffset)) return region;
        return new Region { Start = 0, BlobStart = 0, BlobEnd = int.MaxValue, Protect = 0, Kind = "?" };
    }
}