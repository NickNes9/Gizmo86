using System.Globalization;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Assets;

/// <summary>
/// Writes the measured JBSP spatial-partition polygon preview as a plain Wavefront OBJ.
/// This preserves the decoded partition triangles in native game coordinates; it does not
/// attach guessed materials, level placements, terrain or collision shapes.
/// </summary>
public static class PcJbspObjWriter
{
    public static byte[] Write(ModelSurface surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (surface.Parts.Length == 0)
            throw new InvalidDataException("The JBSP preview contains no partition meshes.");

        var output = new StringBuilder();
        output.AppendLine("# Gizmo86 measured PC JBSP spatial-partition preview");
        output.AppendLine("# Native game coordinates; triangles are fan-triangulated for interchange.");
        output.AppendLine("o jbsp_spatial_partitions");

        int vertexBase = 1;
        int normalBase = 1;
        bool hasFaces = false;
        foreach (SurfacePart part in surface.Parts)
        {
            if (part.Triangles.Length == 0 || part.Triangles.Length % 3 != 0)
                throw new InvalidDataException("A JBSP partition has an empty or incomplete triangle list.");
            if (part.Normals is not null && part.Normals.Length != part.Positions.Length)
                throw new InvalidDataException("A JBSP partition normal count does not match its vertices.");

            output.Append("g jbsp_partition_").Append(part.MaterialId.ToString(CultureInfo.InvariantCulture)).AppendLine();
            foreach (Vector3 position in part.Positions)
            {
                if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
                    throw new InvalidDataException("A JBSP partition contains a non-finite position.");
                output.Append("v ").Append(F(position.X)).Append(' ')
                    .Append(F(position.Y)).Append(' ').Append(F(position.Z)).AppendLine();
            }

            if (part.Normals is not null)
            {
                foreach (Vector3 normal in part.Normals)
                {
                    if (!float.IsFinite(normal.X) || !float.IsFinite(normal.Y) || !float.IsFinite(normal.Z))
                        throw new InvalidDataException("A JBSP partition contains a non-finite normal.");
                    output.Append("vn ").Append(F(normal.X)).Append(' ')
                        .Append(F(normal.Y)).Append(' ').Append(F(normal.Z)).AppendLine();
                }
            }

            for (int index = 0; index < part.Triangles.Length; index += 3)
            {
                output.Append("f");
                for (int corner = 0; corner < 3; corner++)
                {
                    int localIndex = part.Triangles[index + corner];
                    if ((uint)localIndex >= (uint)part.Positions.Length)
                        throw new InvalidDataException("A JBSP triangle references a vertex outside its partition.");
                    int vertex = checked(vertexBase + localIndex);
                    output.Append(' ').Append(vertex.ToString(CultureInfo.InvariantCulture));
                    if (part.Normals is not null)
                        output.Append("//").Append(checked(normalBase + localIndex).ToString(CultureInfo.InvariantCulture));
                }
                output.AppendLine();
                hasFaces = true;
            }

            vertexBase = checked(vertexBase + part.Positions.Length);
            if (part.Normals is not null) normalBase = checked(normalBase + part.Normals.Length);
        }

        if (!hasFaces) throw new InvalidDataException("The JBSP preview contains no triangles to export.");
        return Encoding.UTF8.GetBytes(output.ToString());
    }

    private static string F(float value) => value.ToString("G9", CultureInfo.InvariantCulture);
}
