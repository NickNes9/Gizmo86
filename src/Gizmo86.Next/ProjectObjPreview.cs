using System.Globalization;
using System.Numerics;
using Gizmo86.Core.Models;

static class ProjectObjPreview
{
    // Preview only. Never follow mtllib, texture paths, or other external references.
    public static ModelSurface Read(byte[] bytes, string name)
    {
        if (bytes.Length > 32 * 1024 * 1024) throw new InvalidDataException("OBJ preview exceeds 32 MiB.");
        using var reader = new StreamReader(new MemoryStream(bytes));
        var vertices = new List<Vector3>(); var triangles = new List<int>();
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            if (line.Length > 4096) throw new InvalidDataException("OBJ line exceeds preview limit.");
            string[] f = line.Split('#',2)[0].Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if (f.Length == 0) continue;
            if (f[0] == "v")
            {
                if (f.Length < 4 || vertices.Count >= 1000000) throw new InvalidDataException("Invalid OBJ vertices.");
                float Parse(int i) => float.Parse(f[i],NumberStyles.Float,CultureInfo.InvariantCulture);
                var p = new Vector3(Parse(1),Parse(2),Parse(3));
                if (!float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z))
                    throw new InvalidDataException("Non-finite OBJ vertex.");
                vertices.Add(p);
            }
            else if (f[0] == "f")
            {
                if (f.Length is < 4 or > 65 || triangles.Count > 6000000) throw new InvalidDataException("Invalid OBJ faces.");
                int Index(int i)
                {
                    int n = int.Parse(f[i].Split('/')[0], CultureInfo.InvariantCulture);
                    int index = n > 0 ? n-1 : vertices.Count+n;
                    if (index < 0 || index >= vertices.Count) throw new InvalidDataException("OBJ index is out of range.");
                    return index;
                }
                int first = Index(1);
                for (int i = 2; i < f.Length-1; i++) triangles.AddRange([first,Index(i),Index(i+1)]);
            }
        }
        if (vertices.Count == 0 || triangles.Count == 0) throw new InvalidDataException("No OBJ triangles to preview.");
        return new ModelSurface(name, [new SurfacePart(0, vertices.ToArray(), [], triangles.ToArray())],
            new Dictionary<uint, SurfaceTexture>());
    }
}
