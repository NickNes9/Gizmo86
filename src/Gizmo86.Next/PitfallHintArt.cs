using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Fonts;
using Gizmo86.Core.Textures;

internal sealed class PitfallHintArt : IDisposable
{
    private const uint FontId = 0x87764092;
    private const uint PlaqueId = 0x8A8AE230;

    private PitfallHintArt(PcGameFontMetadata font, Bitmap atlas, Bitmap plaque)
        => (Font, Atlas, Plaque) = (font, atlas, plaque);

    public PcGameFontMetadata Font { get; }
    public Bitmap Atlas { get; }
    public Bitmap Plaque { get; }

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

        Bitmap atlasBitmap = ToBitmap(atlas.Header.Width, atlas.Header.Height, ink);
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

    private static Bitmap ToBitmap(int width, int height, byte[] rgba)
    {
        var bitmap = new Bitmap(width, height, PixelFormat.Format32bppArgb);
        var locked = bitmap.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, bitmap.PixelFormat);
        try
        {
            byte[] bgra = new byte[width * 4];
            for (int y = 0; y < height; y++)
            {
                Buffer.BlockCopy(rgba, y * width * 4, bgra, 0, bgra.Length);
                for (int x = 0; x < bgra.Length; x += 4)
                    (bgra[x], bgra[x + 2]) = (bgra[x + 2], bgra[x]);
                Marshal.Copy(bgra, 0, locked.Scan0 + y * locked.Stride, bgra.Length);
            }
        }
        finally { bitmap.UnlockBits(locked); }
        return bitmap;
    }

    public void Dispose()
    {
        Atlas.Dispose();
        Plaque.Dispose();
    }
    public Bitmap Draw(string text, Size client)
    {
        float scale = client.Height / 480f;
        const int padX = 14, padY = 9, rowHeight = 30;
        var lines = Wrap(text.Replace("\t", "    "), Math.Max(36, client.Width * .84 / scale - padX * 2), Font);
        float width = (float)lines.Max(line => line.Width) + padX * 2;
        float height = lines.Count * rowHeight + padY * 2;
        scale = Math.Min(scale, Math.Min(client.Width * .84f / width, client.Height * .68f / height));
        var bitmap = new Bitmap(Math.Max(1,(int)Math.Ceiling(width * scale)),
            Math.Max(1,(int)Math.Ceiling(height * scale)), PixelFormat.Format32bppPArgb);
        using var g = Graphics.FromImage(bitmap);
        using var fade = new ImageAttributes();
        fade.SetColorMatrix(new ColorMatrix { Matrix33 = .65f });
        g.DrawImage(Plaque, new Rectangle(Point.Empty, bitmap.Size), 0, 0, Plaque.Width, Plaque.Height,
            GraphicsUnit.Pixel, fade);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBilinear;
        for (int row = 0; row < lines.Count; row++)
        {
            var line = lines[row];
            float x = (width - (float)line.Width) * scale / 2;
            float y = (padY + row * rowHeight + (rowHeight - Font.CellHeightRaw) / 2f) * scale;
            foreach (char c in line.Text)
            {
                var glyph = Font.Glyphs[c - 1];
                int span = glyph.AtlasXEnd - glyph.AtlasXStart;
                if (c != ' ' && span > 0)
                    g.DrawImage(Atlas, new RectangleF(x + (glyph.LeadingRaw - 1) * scale, y,
                        span * scale, Font.CellHeightRaw * scale), new RectangleF(glyph.AtlasXStart,
                        glyph.AtlasRow * Font.CellHeightRaw, span, Font.CellHeightRaw), GraphicsUnit.Pixel);
                x += Advance(glyph) * scale;
            }
        }
        return bitmap;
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
