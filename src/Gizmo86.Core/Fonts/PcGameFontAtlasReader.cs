using System.Globalization;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Fonts;

public sealed record PcGameFontAtlas(string TextureEntryName, uint StoredCrc,
    byte[] RawTextureBytes, TxflTexture Texture);

/// <summary>Resolves a fingerprinted PC font's atlas key to one matching texture archive entry.</summary>
public static class PcGameFontAtlasReader
{
    private const long MaximumTextureBytes = 64 * 1024 * 1024;

    public static PcGameFontAtlas Read(string dataDirectory, PcGameFontMetadata font,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);
        ArgumentNullException.ThrowIfNull(font);
        cancellationToken.ThrowIfCancellationRequested();
        if (!font.AtlasTextureKey.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
            !uint.TryParse(font.AtlasTextureKey.AsSpan(2), NumberStyles.HexNumber,
                CultureInfo.InvariantCulture, out uint textureId))
            throw new InvalidDataException($"Font '{font.Name}' has an invalid measured atlas texture key.");

        string archivePath = Path.Combine(dataDirectory, "textures.arc");
        using var file = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("textures.arc");
        ArcEntry[] matches = archive.Entries.Where(entry => entry.StoredCrc == textureId).Take(2).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException($"Font '{font.Name}' atlas key {textureId:X8} resolves to {matches.Length} texture entries; exactly one is required.");

        ArcEntry textureEntry = matches[0];
        if (textureEntry.Size <= 0 || textureEntry.Size > MaximumTextureBytes || textureEntry.Size > int.MaxValue)
            throw new InvalidDataException($"Font '{font.Name}' atlas texture '{textureEntry.Name}' has an unsupported payload size.");

        cancellationToken.ThrowIfCancellationRequested();
        byte[] payload = new byte[(int)textureEntry.Size];
        using (Stream source = reader.OpenEntry(textureEntry)) source.ReadExactly(payload);
        TxflTexture texture = TxflCodec.Decode(payload);
        if (texture.Header.Width != font.AtlasWidth || texture.Header.Height != font.AtlasHeight)
            throw new InvalidDataException($"Font '{font.Name}' declares a {font.AtlasWidth}x{font.AtlasHeight} atlas, but texture '{textureEntry.Name}' is {texture.Header.Width}x{texture.Header.Height}.");

        return new PcGameFontAtlas(textureEntry.Name, textureId, payload, texture);
    }
}
