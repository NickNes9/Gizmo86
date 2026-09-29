namespace Gizmo86.Core.Images;

public sealed class GreyscaleFormatException : Exception
{
    public GreyscaleFormatException(int offset, string message)
        : base(message)
    {
        Offset = offset;
    }

    public int Offset { get; }
}
