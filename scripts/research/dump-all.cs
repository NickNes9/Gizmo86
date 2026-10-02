// Dumps every committed region of a running process, not just the module image.
//
// The module dump was not enough. Strings that are certainly referenced by code - the
// FRONTEND_DATASET log message among them - had zero references inside it, and the process
// has six executable regions outside the module image. So the code lives in private
// allocations the module dump never saw, and any cross-reference search has to span all of
// them.
//
//   csc /nologo /out:dump-all.exe dump-all.exe.cs
//   dump-all <pid> <output-blob> <output-map.txt>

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

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryBasicInformation
    {
        public IntPtr BaseAddress, AllocationBase;
        public uint AllocationProtect;
        public IntPtr RegionSize;
        public uint State, Protect, Type;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, IntPtr size, out IntPtr read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll")]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr VirtualQuery(IntPtr address, out MemoryBasicInformation info, IntPtr length);

    private static int Main(string[] args)
    {
        if (args.Length < 3)
        {
            Console.Error.WriteLine("usage: dump-all <pid> <blob> <map>");
            return 2;
        }

        int pid = int.Parse(args[0], CultureInfo.InvariantCulture);
        IntPtr handle = OpenProcess(ProcessQueryInformation | ProcessVmRead, false, pid);
        if (handle == IntPtr.Zero)
        {
            Console.Error.WriteLine("OpenProcess failed: " + Marshal.GetLastWin32Error());
            return 1;
        }

        try
        {
            Process process = Process.GetProcessById(pid);

            // One contiguous blob holding every committed region, plus a map saying which
            // slice of the blob is which address range. Copying into one blob is what lets a
            // cross-reference search be a single pass over a flat array.
            var blob = new MemoryStream();
            var map = new StringBuilder();
            map.AppendLine("# start        end          size    prot  type      note");

            System.UIntPtr scan = new System.UIntPtr(0x10000);
            long cursor = 0x10000;
            long limit = 0x7FFEFFFF;
            int regions = 0;
            long total = 0;

            while (cursor < limit)
            {
                MemoryBasicInformation info;
                if (VirtualQuery(new IntPtr(cursor), out info, (IntPtr)Marshal.SizeOf(typeof(MemoryBasicInformation))) == IntPtr.Zero) break;
                long size = info.RegionSize.ToInt64();
                if (size <= 0) break;
                long start = info.BaseAddress.ToInt64();

                bool executable = (info.Protect & 0x04) != 0 || (info.Protect & 0x20) != 0 || (info.Protect & 0x40) != 0;
                bool image = info.Type == 0x1000000;
                bool readable = (info.Protect & 0x01) != 0 || (info.Protect & 0x02) != 0 || executable;

                if (info.State == MemCommit && readable && size <= 32 * 1024 * 1024)
                {
                    var buffer = new byte[size];
                    IntPtr read;
                    ReadProcessMemory(handle, new IntPtr(start), buffer, (IntPtr)size, out read);
                    int got = (int)read;
                    if (got > 0)
                    {
                        blob.Write(buffer, 0, got);
                        regions++;
                        total += got;
                        map.AppendLine(string.Format(CultureInfo.InvariantCulture,
                            "0x{0:X10} 0x{1:X10} {2,9}  0x{3:X4} {4}     blob 0x{5:X8}{6}",
                            start, start + got, got, info.Protect,
                            image ? "image" : "priv", blob.Length - got,
                            executable ? "  EXEC" : string.Empty));
                    }
                }

                cursor = start + size;
                scan = new System.UIntPtr(0);
            }

            File.WriteAllBytes(args[1], blob.ToArray());
            File.WriteAllText(args[2], map.ToString());

            Console.WriteLine("dumped " + regions + " readable committed regions, " +
                              total.ToString("N0", CultureInfo.InvariantCulture) + " bytes total");
            Console.WriteLine("blob  " + args[1] + "  " + new FileInfo(args[1]).Length.ToString("N0", CultureInfo.InvariantCulture) + " bytes");
            Console.WriteLine("map   " + args[2]);
            Console.WriteLine();
            Console.WriteLine("=== executable regions that are not part of a module image ===");
            foreach (string line in map.ToString().Split('\n'))
                if (line.Contains("EXEC")) Console.WriteLine("  " + line);
            return 0;
        }
        finally
        {
            CloseHandle(handle);
        }
    }
}