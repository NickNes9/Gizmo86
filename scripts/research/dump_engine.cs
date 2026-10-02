// Dumps the game's unpacked engine out of a live process.
//
// Static analysis of the installed executable is pointless: .text entropy is 7.943 of 8.0
// and the import table holds only kernel32.dll, because the real engine is a compressed
// payload the packer expands into memory at load. The running process therefore contains the
// code we actually want, in a PE-shaped region, and that is what gets saved for analysis.
//
//   csc /nologo /out:dump-engine.exe dump-engine.cs
//   dump-engine.exe <pid> <output-path>
//
// Also lists the modules and the committed regions, because a packer that expands code into
// fresh memory rather than into its own image would be visible there and not in the dump.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    private const uint ProcessQueryInformation = 0x0400;
    private const uint ProcessVmRead = 0x0010;
    private const uint MemCommit = 0x1000;
    private const uint MemImage = 0x1000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public IntPtr BaseAddress;
        public IntPtr AllocationBase;
        public uint AllocationProtect;
        public IntPtr RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualQuery(IntPtr address, out MemoryBasicInformation info, IntPtr length);

    private static int Main(string[] args)
    {
        if (args.Length < 2)
        {
            Console.Error.WriteLine("usage: dump-engine <pid> <output-path>");
            return 2;
        }

        int pid;
        if (!int.TryParse(args[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out pid))
        {
            Console.Error.WriteLine("bad pid: " + args[0]);
            return 2;
        }

        string path = args[1];
        IntPtr handle = OpenProcess(ProcessQueryInformation | ProcessVmRead, false, pid);
        if (handle == IntPtr.Zero)
        {
            Console.Error.WriteLine("OpenProcess failed: " + Marshal.GetLastWin32Error());
            return 1;
        }

        try
        {
            Process process = Process.GetProcessById(pid);

            Console.WriteLine("=== modules ===");
            foreach (ProcessModule module in process.Modules)
            {
                string location;
                try { location = module.FileName; } catch (Exception) { location = "?"; }
                Console.WriteLine("  " + module.ModuleName.PadRight(26) +
                                  module.ModuleMemorySize.ToString("N0", CultureInfo.InvariantCulture).PadLeft(12) +
                                  "  " + location);
            }

            IntPtr imageBase = process.MainModule.BaseAddress;
            int sizeOfImage = process.MainModule.ModuleMemorySize;
            Console.WriteLine();
            Console.WriteLine("image base 0x" + imageBase.ToInt64().ToString("X") +
                              "  SizeOfImage " + sizeOfImage.ToString("N0", CultureInfo.InvariantCulture));

            ReportRegions(handle, imageBase, sizeOfImage);

            var buffer = new byte[sizeOfImage];
            IntPtr read;
            bool ok = ReadProcessMemory(handle, imageBase, buffer, (IntPtr)sizeOfImage, out read);
            int got = (int)read;

            long nonZero = 0;
            for (int i = 0; i < got; i++) if (buffer[i] != 0) nonZero++;

            File.WriteAllBytes(path, buffer);
            Console.WriteLine();
            Console.WriteLine("ReadProcessMemory " + (ok ? "ok" : "partial (" + Marshal.GetLastWin32Error() + ")") +
                              ", " + got.ToString("N0", CultureInfo.InvariantCulture) + " bytes");
            Console.WriteLine("wrote " + path + "  " + new FileInfo(path).Length.ToString("N0", CultureInfo.InvariantCulture) +
                              " bytes; non-zero " + nonZero.ToString("N0", CultureInfo.InvariantCulture) +
                              " (" + (nonZero * 100.0 / sizeOfImage).ToString("F1", CultureInfo.InvariantCulture) + "%)");

            Describe(buffer);
            return 0;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    private static void ReportRegions(IntPtr handle, IntPtr imageBase, int sizeOfImage)
    {
        Console.WriteLine();
        Console.WriteLine("=== committed regions in the image ===");
        IntPtr limit = new IntPtr(imageBase.ToInt64() + sizeOfImage);
        IntPtr cursor = imageBase;
        int committed = 0;
        long total = 0;
        while (cursor.ToInt64() < limit.ToInt64())
        {
            MemoryBasicInformation info;
            if (VirtualQuery(cursor, out info, (IntPtr)Marshal.SizeOf(typeof(MemoryBasicInformation))) == IntPtr.Zero) break;
            long size = info.RegionSize.ToInt64();
            if (size <= 0) break;
            if (info.State == MemCommit)
            {
                committed++;
                total += size;
                bool executable = (info.Protect & 0x04) != 0 || (info.Protect & 0x20) != 0 || (info.Protect & 0x40) != 0;
                bool image = info.Type == MemImage;
                string flag = executable && !image ? "  EXEC, not image" : (executable ? "  exec" : string.Empty);
                Console.WriteLine("  0x" + info.BaseAddress.ToInt64().ToString("X") +
                                  "  size 0x" + size.ToString("X") +
                                  "  protect 0x" + info.Protect.ToString("X") + flag);
            }
            cursor = new IntPtr(info.BaseAddress.ToInt64() + size);
        }
        Console.WriteLine("  committed: " + committed + ", total " +
                          total.ToString("N0", CultureInfo.InvariantCulture) + " bytes");
    }

    private static void Describe(byte[] b)
    {
        int pe = BitConverter.ToInt32(b, 0x3C);
        Console.WriteLine();
        Console.WriteLine("=== header as it is in memory ===");
        Console.WriteLine("  MZ=" + (char)b[0] + (char)b[1] +
                          "  e_lfanew=0x" + pe.ToString("X") +
                          "  PE=" + (char)b[pe] + (char)b[pe + 1] +
                          "  Machine=0x" + BitConverter.ToUInt16(b, pe + 4).ToString("X4") +
                          "  sections=" + BitConverter.ToUInt16(b, pe + 6));

        int optionalSize = BitConverter.ToUInt16(b, pe + 20);
        int sectionTable = pe + 24 + optionalSize;
        int count = BitConverter.ToUInt16(b, pe + 6);
        Console.WriteLine("  section table:");
        for (int i = 0; i < count; i++)
        {
            int offset = sectionTable + i * 40;
            string name = Encoding.ASCII.GetString(b, offset, 8).Trim('\0');
            Console.WriteLine("    " + name.PadRight(9) +
                              " VA=0x" + BitConverter.ToUInt32(b, offset + 12).ToString("X8") +
                              " VSize=0x" + BitConverter.ToUInt32(b, offset + 8).ToString("X8") +
                              "  rawPtr=0x" + BitConverter.ToUInt32(b, offset + 20).ToString("X8") +
                              " rawSize=0x" + BitConverter.ToUInt32(b, offset + 16).ToString("X8"));
        }

        // How much of the image is code rather than data? The packed file had no readable
        // strings at all, so finding them here is the proof that this is the engine.
        Console.WriteLine();
        Console.WriteLine("=== strings that only exist if the payload is expanded ===");
        foreach (string needle in new[] { "play intro", "PITFALL", "Pitfall", "QuickClaw", "binkw32", "d3d9", "Reset", "legalscreen" })
        {
            Console.WriteLine("  " + needle.PadRight(14) + FindAscii(b, needle) + " hit(s)  " +
                              FindWide(b, needle) + " wide");
        }
    }

    private static int FindAscii(byte[] b, string needle)
    {
        int hits = 0;
        int limit = b.Length - needle.Length;
        for (int i = 0; i < limit; i++)
        {
            if (b[i] != (byte)needle[0]) continue;
            bool ok = true;
            for (int j = 1; j < needle.Length; j++) if (b[i + j] != (byte)needle[j]) { ok = false; break; }
            if (ok) hits++;
        }
        return hits;
    }

    private static int FindWide(byte[] b, string needle)
    {
        int hits = 0;
        int limit = b.Length - needle.Length * 2;
        for (int i = 0; i < limit; i++)
        {
            if (b[i] != (byte)needle[0] || b[i + 1] != 0) continue;
            bool ok = true;
            for (int j = 1; j < needle.Length; j++)
                if (b[i + j * 2] != (byte)needle[j] || b[i + j * 2 + 1] != 0) { ok = false; break; }
            if (ok) hits++;
        }
        return hits;
    }
}