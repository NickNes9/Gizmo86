namespace Gizmo86.Core.Indexing;

// Unlike an .arc, an index.ind moves as one piece: on the GameCube and Wii the whole file is
// big-endian, the leading pair-table count included, while the PC and PlayStation 2 files are
// little-endian throughout. This is a separate enum from ArcByteOrder rather than a shared one,
// because the two formats are independent and neither file's byte order can be inferred from the
// other's.
public enum AssetIndexByteOrder
{
    LittleEndian,
    BigEndian,
}

// Two decisions are load-bearing here. The offset is the field, because a caller that has to
// guess which byte of a damaged index.ind to blame cannot act on the message, and a category
// name is reported inside that message because a name is the only thing that identifies the
// record being rejected. The format is a sibling of the .arc reader rather than a member of it -
// index.ind sits in the same data directory but is its own file with its own layout - so it
// gets its own exception instead of borrowing ArcFormatException, whose name would send a
// caller looking for the wrong file.
public class AssetIndexFormatException : Exception
{
    public AssetIndexFormatException(long offset, string message)
        : base(message)
    {
        Offset = offset;
    }

    public AssetIndexFormatException(long offset, string message, Exception innerException)
        : base(message, innerException)
    {
        Offset = offset;
    }

    public long Offset { get; }
}

public sealed class AssetIndexDuplicateCategoryException : AssetIndexFormatException
{
    public AssetIndexDuplicateCategoryException(long offset, string duplicateName, string message)
        : base(offset, message)
    {
        DuplicateName = duplicateName;
    }

    public string DuplicateName { get; }
}
