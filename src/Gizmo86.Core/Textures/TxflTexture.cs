namespace Gizmo86.Core.Textures;

public sealed class TxflTexture
{
    public TxflTexture(TxflHeader header, byte[] rgba32)
    {
        Header = header;
        Rgba32 = rgba32;
    }

    public TxflHeader Header { get; }

    public byte[] Rgba32 { get; }
}
