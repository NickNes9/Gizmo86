using Gizmo86.Core.Assets;
using Gizmo86.Core.Mods;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
using Gizmo86.Core.Textures;

internal static class ArcEditCommand
{
    public const string Usage = """
          gizmo86 arc pack <mod-folder> <new.croc>
          gizmo86 arc portal <source-crc-hex> <dest-crc-hex> <entrance-hex> <x> <y> <z> <radius> <new.croc>
          gizmo86 arc placements <levels.arc> <entry>
          gizmo86 arc move <levels.arc> <entry> <id-hex> <x> <y> <z> <new.croc>
          gizmo86 arc checkout <archive> <entry> <raw|obj|rgba|png> <new-file>
          gizmo86 arc delta <archive> <entry> <raw|obj|rgba|png> <edited-file> <original-entry-sha256> <new.croc>
          gizmo86 arc overlay <archive> <entry> <new-raw-file> <highest.croc> [lower.croc ...]
          gizmo86 arc compose <archive> <new-archive> <highest.croc> [lower.croc ...]
          gizmo86 arc replace <archive> <entry> <raw|obj|rgba|png> <edited-file> <original-entry-sha256> <new-archive>
        """;

    public static int Run(string[] args)
    {
        try
        {
            if (args[1] == "pack" && args.Length == 4)
            {
                CrocBundle.Pack(args[2], args[3]);
                return 0;
            }
            if (args[1] == "portal" && args.Length == 10)
            {
                uint Key(int i) => uint.Parse(args[i], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                float Number(int i) => float.Parse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture);
                PortalModPackage.Create(args[9], new(Key(2), Key(3), Key(4), Number(5), Number(6), Number(7), Number(8)));
                return 0;
            }
            if (args[1] == "placements" && args.Length == 4)
            {
                foreach (var item in PcLevelPlacementReader.Read(ArcEntryEditor.Read(args[2], args[3])))
                    if (item.PositionOffset >= 0)
                        Console.WriteLine(FormattableString.Invariant($"{item.Id:X8} {item.Kind} {item.Position.X:R} {item.Position.Y:R} {item.Position.Z:R} {item.Name}"));
                return 0;
            }
            if (args[1] == "move" && args.Length == 9)
            {
                if (Path.GetFileName(args[2]) != "levels.arc") throw new InvalidDataException("Expected levels.arc.");
                uint id = uint.Parse(args[4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                float Number(int i) => float.Parse(args[i], NumberStyles.Float, CultureInfo.InvariantCulture);
                byte[] original = ArcEntryEditor.Read(args[2], args[3]);
                byte[] moved = PcLevelPlacementEditor.Move(original, id, new(Number(5), Number(6), Number(7)));
                CrocArcDelta.Create(args[8], args[2], args[3], original, moved, "placement");
                return 0;
            }
            if (args[1] == "overlay" && args.Length >= 6)
            {
                var merged = CrocArcDelta.ReadMergedEntry(args[2], args[3], args[5..], Console.WriteLine);
                using var output = new FileStream(args[4], FileMode.CreateNew, FileAccess.Write, FileShare.None);
                output.Write(merged);
                Console.WriteLine($"Resolved {merged.Length} bytes without writing an ARC.");
                return 0;
            }
            if (args[1] == "compose" && args.Length >= 5)
            {
                CrocArcDelta.Compose(args[2], args[3], args[4..], Console.WriteLine);
                Console.WriteLine("Verified " + args[3]);
                return 0;
            }
            if (args[1] is "compose" or "overlay" or "placements" or "move" or "portal" || args.Length != (args[1] == "checkout" ? 6 : 8) || args[4] is not ("raw" or "obj" or "rgba" or "png"))
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }
            if (args[1] == "checkout")
            {
                byte[] original = ArcEntryEditor.Read(args[2], args[3]);
                byte[] data = original;
                if (args[4] is "rgba" or "png")
                {
                    var (header, _) = TxflHeader.Parse(original);
                    if (header.PixelCount > ArcEntryEditor.MaxBytes / 4) throw new InvalidDataException("Texture exceeds edit budget.");
                    data = TxflCodec.DecodeForView(original);
                    _ = TxflWriteback.ReplaceDxt1(original, data);
                    if (args[4] == "png")
                        data = Gizmo86.Core.Textures.Encoding.PngWriter.Encode(header.Width, header.Height, data);
                    Console.WriteLine($"{header.Width} x {header.Height} RGBA8");
                }
                using var file = new FileStream(args[5], FileMode.CreateNew, FileAccess.Write, FileShare.None);
                if (args[4] == "obj") ModelObjEdit.Export(original, file);
                else file.Write(data);
                Console.WriteLine($"Original entry SHA256 {Convert.ToHexString(SHA256.HashData(original))}");
                return 0;
            }

            byte[] Edit(byte[] original)
            {
                if (!Convert.ToHexString(SHA256.HashData(original)).Equals(args[6], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Original entry SHA256 mismatch. Check the archive and entry.");
                using var input = File.OpenRead(args[5]);
                if (input.Length > ArcEntryEditor.MaxBytes) throw new InvalidDataException("Edit exceeds 128 MiB.");
                if (args[4] == "obj") return ModelObjEdit.Import(original, input);
                if (args[4] == "png") return TexturePngEdit.Import(original, input);
                byte[] edited = new byte[(int)input.Length];
                input.ReadExactly(edited);
                return args[4] == "rgba" ? TxflWriteback.ReplaceDxt1(original, edited) : edited;
            }
            if (args[1] == "delta")
            {
                byte[] original = ArcEntryEditor.Read(args[2], args[3]);
                CrocArcDelta.Create(args[7], args[2], args[3], original, Edit(original), args[4] == "png" ? "rgba" : args[4]);
                Console.WriteLine("Created " + args[7]);
                return 0;
            }
            ArcEntryEditor.Replace(args[2], args[3], args[7], Edit);
            Console.WriteLine($"Verified replacement of {args[3]} in {args[7]}");
            return 0;
        }
        catch (Exception e) when (e is IOException or InvalidDataException or CrocModPackageException or ArcFormatException or
            UnauthorizedAccessException or TxflException or ArgumentException or OverflowException or FormatException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }
    }

}
