namespace Gizmo86.Core.Archives;

// The PC and PlayStation 2 builds write the entry table little-endian; the GameCube and Wii
// builds, both PowerPC, write it big-endian. This is not a hypothetical: the two console trees
// in the source collection do not parse as little-endian and do parse as big-endian.
//
// The qualifier "entry table" is deliberate. The leading tableOffset dword is little-endian on
// all four platforms, so a file can be mixed-endian. See ArcArchiveLayout.
public enum ArcByteOrder
{
    LittleEndian,
    BigEndian,
}

// Whether the entry table follows the payloads (every platform, every archive except one) or
// precedes them. The PlayStation 2 ships movies.arc with the table at offset 4 and every
// payload after it, which is why the reader cannot assume a payload region ending at
// tableOffset without being told where the table actually is.
public enum ArcTablePosition
{
    AfterPayloads,
    BeforePayloads,
}

// What a successful parse concluded about a file, recorded on the result so a caller can report
// which platform's convention it read without repeating the detection. Named for the file, not
// the archive, to stay clear of ArcArchiveLayout, which is the writer's placement calculator and
// has nothing to do with byte order.
public sealed record ArcFileLayout(ArcByteOrder ByteOrder, ArcTablePosition TablePosition);
