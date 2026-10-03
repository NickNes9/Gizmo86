using System;
using System.IO;
using System.Text;
using Gizmo86.Core.Models;

// Runs ModelChunkReader against real files on disk and prints what it found, so a fixture bug and
// a reader bug can be told apart. Static analysis of a real entry only - nothing is modified.
static class Probe
{
    static int Main(string[] argv)
    {
        foreach (string path in argv)
        {
            byte[] bytes = File.ReadAllBytes(path);
            Console.WriteLine($"--- {Path.GetFileName(path)}  {bytes.Length:N0} bytes ---");

            Console.WriteLine($"    HasChunkHeader = {ModelChunkReader.HasChunkHeader(bytes)}");
            Console.WriteLine($"    ReadName       = {ModelChunkReader.ReadName(bytes) ?? "(null)"}");

            ModelChunkHeader? header = ModelChunkReader.Read(bytes);
            if (header is null) { Console.WriteLine("    Read           = (null)"); continue; }

            Console.WriteLine($"    table offset   = {header.TransformTableOffset}");
            Console.WriteLine($"    records        = {header.MatchingTransformCount}");
            for (int i = 0; i < Math.Min(4, header.TransformTable.Count); i++)
            {
                ModelTransformRecord r = header.TransformTable[i];
                Console.WriteLine($"      #{r.Index,-3} zero={r.Zero,6:N3} second={r.Second,12:N4} " +
                                  $"third={r.Third,12:N4} angle={r.Angle,10:N4}");
            }
            Console.WriteLine($"    describe       = {ModelChunkReader.Describe(bytes)}");
        }
        return 0;
    }
}