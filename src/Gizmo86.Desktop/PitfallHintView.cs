using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Fonts;
using Gizmo86.Core.Textures;

namespace Gizmo86.Desktop;

/// <summary>Game hint art loaded from the selected PC installation. Does not alter game data.</summary>
internal sealed class PitfallHintArt : IDisposable
{
    private const uint FontId = 0x87764092;
    private const uint PlaqueId = 0x8A8AE230;

    private PitfallHintArt(PcGameFontMetadata font, WriteableBitmap atlas, WriteableBitmap plaque)
        => (Font, Atlas, Plaque) = (font, atlas, plaque);

    public PcGameFontMetadata Font { get; }
    public WriteableBitmap Atlas { get; }
    public WriteableBitmap Plaque { get; }

    public static bool Supports(string text) => text.All(c => c is >= ' ' and <= '~' or '\n' or '\t');

    public static PitfallHintArt Load(string executablePath)
    {
        string data = Path.Combine(Path.GetDirectoryName(executablePath)!, "data");
        byte[] payload = ReadEntry(data, "fonts.arc", FontId, 8563);
        if (!PcGameFontMetadataReader.TryRead(payload, out PcGameFontMetadata? font, out string error) ||
            font is null || font.Name != "pitfall_harry")
            throw new InvalidDataException($"The installed Pitfall Harry font could not be read. {error}");

        TxflTexture atlas = PcGameFontAtlasReader.Read(data, font).Texture;
        byte[] plaqueBytes = ReadEntry(data, "textures.arc", PlaqueId, 17442);
        var (plaqueHeader, _) = TxflHeader.Parse(plaqueBytes);
        if (plaqueHeader.Width != 128 || plaqueHeader.Height != 128)
            throw new InvalidDataException("The installed hint plaque has unexpected dimensions.");
        TxflTexture plaque = TxflCodec.Decode(plaqueBytes);

        int stride = atlas.Header.Width * 4;
        byte[] ink = new byte[atlas.Rgba32.Length];
        foreach (PcGameFontGlyph glyph in font.Glyphs)
        {
            int y0 = glyph.AtlasRow * font.CellHeightRaw;
            for (int y = 0; y < font.CellHeightRaw; y++)
            for (int x = glyph.AtlasXStart; x < glyph.AtlasXEnd; x++)
            {
                int dest = (y0 + y) * stride + x * 4;
                int src = (y0 + font.CellHeightRaw - 1 - y) * stride + x * 4;
                ink[dest] = 39;
                ink[dest + 1] = 32;
                ink[dest + 2] = 25;
                ink[dest + 3] = atlas.Rgba32[src + 3];
            }
        }

        WriteableBitmap atlasBitmap = ToBitmap(atlas.Header.Width, atlas.Header.Height, ink);
        try
        {
            return new(font, atlasBitmap, ToBitmap(plaque.Header.Width, plaque.Header.Height, plaque.Rgba32));
        }
        catch
        {
            atlasBitmap.Dispose();
            throw;
        }
    }

    private static byte[] ReadEntry(string data, string archiveName, uint key, int length)
    {
        using var file = File.OpenRead(Path.Combine(data, archiveName));
        var reader = new ArcArchiveReader(file);
        var matches = reader.Read(archiveName).Entries.Where(x => x.StoredCrc == key).Take(2).ToArray();
        if (matches.Length != 1 || matches[0].Size != length)
            throw new InvalidDataException($"{archiveName} does not contain the expected resource {key:X8}.");
        using Stream stream = reader.OpenEntry(matches[0]);
        var bytes = new byte[length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static WriteableBitmap ToBitmap(int width, int height, byte[] rgba)
    {
        var bitmap = new WriteableBitmap(new PixelSize(width, height), new Vector(96, 96),
            PixelFormat.Rgba8888, AlphaFormat.Unpremul);
        try
        {
            using ILockedFramebuffer buffer = bitmap.Lock();
            for (int y = 0; y < height; y++)
                Marshal.Copy(rgba, y * width * 4, buffer.Address + y * buffer.RowBytes, width * 4);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        Atlas.Dispose();
        Plaque.Dispose();
    }
}

internal sealed class PitfallHintView : Control
{
    private PitfallHintArt? _art;
    private string _text = "";

    public void SetMessage(PitfallHintArt? art, string text)
    {
        (_art, _text) = (art, text.Replace("\t", "    ", StringComparison.Ordinal));
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (_art is not { } art || Bounds.Width < 64 || Bounds.Height < 64)
            return;

        double scale = Bounds.Height / 480;
        const double horizontalPad = 14;
        const double lineHeight = 30;
        const double verticalPad = 9;
        double maxText = Math.Max(36, Bounds.Width * .84 / scale - horizontalPad * 2);
        var lines = Wrap(_text, maxText, art.Font);
        double width = lines.Max(line => line.Width) + horizontalPad * 2;
        double height = lines.Count * lineHeight + verticalPad * 2;
        scale = Math.Min(scale, Math.Min(Bounds.Width * .84 / width, Bounds.Height * .68 / height));
        double left = (Bounds.Width - width * scale) / 2;
        double top = Bounds.Height * .925 - height * scale;
        using (context.PushOpacity(.65))
            context.DrawImage(art.Plaque, new Rect(left, top, width * scale, height * scale));
        for (int row = 0; row < lines.Count; row++)
        {
            var line = lines[row];
            double x = (Bounds.Width - line.Width * scale) / 2;
            double y = top + (verticalPad + row * lineHeight + (lineHeight - art.Font.CellHeightRaw) / 2) * scale;
            foreach (char c in line.Text)
            {
                PcGameFontGlyph g = art.Font.Glyphs[c - 1];
                int span = g.AtlasXEnd - g.AtlasXStart;
                if (c != ' ')
                    context.DrawImage(art.Atlas,
                        new Rect(g.AtlasXStart, g.AtlasRow * art.Font.CellHeightRaw, span, art.Font.CellHeightRaw),
                        new Rect(x + (g.LeadingRaw - 1) * scale, y, span * scale, art.Font.CellHeightRaw * scale));
                x += Advance(g) * scale;
            }
        }
    }

    private static int Advance(PcGameFontGlyph g) => Math.Max(1, g.LeadingRaw + g.BodyRaw + g.TrailingRaw);

    private static List<(string Text, double Width)> Wrap(string text, double limit, PcGameFontMetadata font)
    {
        var lines = new List<(string Text, double Width)>();
        foreach (string paragraph in text.Split('\n'))
        {
            string remaining = paragraph.Trim();
            if (remaining.Length == 0)
            {
                lines.Add(("", 0));
                continue;
            }
            while (remaining.Length > 0)
            {
                int take = 0, lastSpace = -1;
                double width = 0, beforeSpace = 0;
                while (take < remaining.Length)
                {
                    char c = remaining[take];
                    double next = width + Advance(font.Glyphs[c - 1]);
                    if (take > 0 && next > limit) break;
                    if (c == ' ') { lastSpace = take; beforeSpace = width; }
                    width = next;
                    take++;
                }
                if (take < remaining.Length && lastSpace > 0)
                    (take, width) = (lastSpace, beforeSpace);
                lines.Add((remaining[..take], width));
                remaining = remaining[take..].TrimStart();
            }
        }
        return lines;
    }
}
