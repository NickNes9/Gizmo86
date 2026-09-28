namespace Gizmo86.Core.Textures;

public sealed class TxflException : Exception
{
    public TxflException(int offset, string message)
        : base(message)
    {
        Offset = offset;
    }

    public TxflException(int offset, string message, Exception innerException)
        : base(message, innerException)
    {
        Offset = offset;
    }

    public int Offset { get; }
}
