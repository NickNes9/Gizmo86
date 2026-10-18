using System.Globalization;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Models;

/// <summary>Formats the known character-rig fields for the catalog Text tab.</summary>
public static class CharacterRigTextReader
{
    private const int MaximumPayloadLength = 1024 * 1024;

    public static AssetInspection Inspect(Stream source, string entryName, CancellationToken cancellationToken = default)
    {
        byte[] bytes = AssetTextPayload.Read(source, MaximumPayloadLength, "Character rig", cancellationToken);
        return AssetTextPayload.WithText(bytes, Describe(bytes, entryName), cancellationToken);
    }

    public static string Describe(ReadOnlySpan<byte> bytes, string entryName)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall character rig · structured binary view");
        output.Append("Archive entry: ").AppendLine(entryName);
        output.AppendLine("Positions and normalized rest rotations are decoded. Each bone also carries 127 matrix bytes whose layout is unresolved; the original bytes remain in Hex and raw export.");
        output.AppendLine();

        try
        {
            CharacterRig rig = CharacterRigReader.Read(bytes);
            output.Append("Embedded name: ").AppendLine(rig.Name);
            if (!rig.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase))
                output.Append("Name note: embedded name differs from the archive entry: ").AppendLine(rig.Name);
            output.Append("Bone count: ").AppendLine(rig.Bones.Count.ToString(CultureInfo.InvariantCulture));
            output.Append("Trailing bytes after final bone: ").AppendLine(rig.TrailingByteCount.ToString(CultureInfo.InvariantCulture));
            output.AppendLine();
            output.AppendLine("Bones (indices and parent/child links are stored values):");

            foreach (CharacterBone bone in rig.Bones)
            {
                output.Append("  [").Append(bone.Index.ToString(CultureInfo.InvariantCulture)).Append("] ").Append(bone.Name)
                    .Append("  parent=").Append(bone.ParentIndex.ToString(CultureInfo.InvariantCulture))
                    .Append("  children=[").Append(string.Join(",", bone.Children)).AppendLine("]");
                output.Append("      rest position: ").Append(Format(bone.RestPosition)).AppendLine();
                output.Append("      normalized rest quaternion (x,y,z,w): ").Append(Format(bone.RestRotation)).AppendLine();
                output.Append("      transform flags: 0x").AppendLine(bone.TransformFlags.ToString("X2", CultureInfo.InvariantCulture));
                output.AppendLine("      following matrix block: 127 bytes, unresolved (see Hex/raw export)");
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or OverflowException)
        {
            output.Append("Partial decode unavailable: ").AppendLine(error.Message);
        }

        return output.ToString();
    }

    private static string Format(Vector3 value) =>
        $"({value.X.ToString("G9", CultureInfo.InvariantCulture)}, {value.Y.ToString("G9", CultureInfo.InvariantCulture)}, {value.Z.ToString("G9", CultureInfo.InvariantCulture)})";

    private static string Format(Quaternion value) =>
        $"({value.X.ToString("G9", CultureInfo.InvariantCulture)}, {value.Y.ToString("G9", CultureInfo.InvariantCulture)}, {value.Z.ToString("G9", CultureInfo.InvariantCulture)}, {value.W.ToString("G9", CultureInfo.InvariantCulture)})";
}
