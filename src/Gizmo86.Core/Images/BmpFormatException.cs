namespace Gizmo86.Core.Images;

public sealed class BmpFormatException : Exception
{
    public BmpFormatException(int offset, string message)
        : base(message)
    {
        Offset = offset;
    }

    public int Offset { get; }
}
