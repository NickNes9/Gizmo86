namespace Gizmo86.Core.Archives;

public class ArcFormatException : Exception
{
    public ArcFormatException(long offset, string message)
        : base(message)
    {
        Offset = offset;
    }

    public ArcFormatException(long offset, string message, Exception innerException)
        : base(message, innerException)
    {
        Offset = offset;
    }

    public long Offset { get; }
}

public sealed class ArcDuplicateEntryException : ArcFormatException
{
    public ArcDuplicateEntryException(long offset, string duplicateName, string message)
        : base(offset, message)
    {
        DuplicateName = duplicateName;
    }

    public string DuplicateName { get; }
}
