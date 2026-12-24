using System.Numerics;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Textures;

namespace Gizmo86.Core.Models;

public sealed record SurfaceSkinBinding(int[] BonePalette, byte[]? VertexWeights);
public sealed record SurfacePart(uint MaterialId, Vector3[] Positions, Vector2[] Uvs, int[] Triangles)
{
    /// <summary>Native level entity ID for placed geometry, or null for static scene geometry.</summary>
    public uint? PlacementId { get; init; }
    /// <summary>Joint slots and optional four byte weights for this geometry block.</summary>
    public SurfaceSkinBinding? Skinning { get; init; }
    /// <summary>Optional per-vertex normals, in the same source coordinate space as Positions.</summary>
    public Vector3[]? Normals { get; init; }
    /// <summary>Optional per-vertex RGBA tint values normalized to 0..1.</summary>
    public Vector4[]? VertexColors { get; init; }
}
public sealed record SurfaceTexture(string Name, int Width, int Height, byte[] Rgba);
public sealed record ModelSurface(string Name, SurfacePart[] Parts, IReadOnlyDictionary<uint, SurfaceTexture> Textures)
{
/// <summary>Byte offset immediately after the parsed geometry stream; later model bytes remain opaque.</summary>
    public long ParsedByteCount { get; init; }
    /// <summary>Optional initial yaw for a file-specific, useful preview angle.</summary>
    public float? PreferredPreviewYaw { get; init; }
    /// <summary>Optional initial pitch for a file-specific, useful preview angle.</summary>
    public float? PreferredPreviewPitch { get; init; }
    /// <summary>Use decoded source normals to determine preview face orientation, even when triangle winding differs.</summary>
    public bool TrustSourceNormalsForPreview { get; init; }
    /// <summary>The rig whose joint indices and weights are stored by this model.</summary>
    public CharacterRig? SourceSkeleton { get; init; }
    public CharacterRig? Skeleton { get; init; }
    /// <summary>Current model-space skin transforms for an animated preview pose.</summary>
    public IReadOnlyList<Matrix4x4>? PoseSkinningMatrices { get; init; }
    public IReadOnlySet<uint> CollisionMaterialIds { get; init; } = new HashSet<uint>();
    public IReadOnlySet<uint> HiddenMaterialIds { get; init; } = new HashSet<uint>();
    /// <summary>Names of resolved shader entries, including shaders without a decodable texture.</summary>
    public IReadOnlyDictionary<uint, string> MaterialNames { get; init; } = new Dictionary<uint, string>();
    /// <summary>Materials whose shader explicitly provides no base texture.</summary>
    public IReadOnlySet<uint> UntexturedMaterialIds { get; init; } = new HashSet<uint>();
    public int VertexCount => Parts.Sum(p => p.Positions.Length);
    public int TriangleCount => Parts.Sum(p => p.Triangles.Length / 3);

    /// <summary>
    /// Reuses the original mesh's skin palettes with an otherwise identical profile-retargeted
    /// surface. The gameplay profile changes only palette joint references, so preview binding
    /// must use the original model rig and bind data rather than the gameplay target's indices.
    /// </summary>
    public ModelSurface WithSkinBindingsFrom(ModelSurface original)
    {
        ArgumentNullException.ThrowIfNull(original);
        if (Parts.Length != original.Parts.Length)
            throw new InvalidDataException("The original and retargeted models have different part counts.");

        var parts = new SurfacePart[Parts.Length];
        for (int index = 0; index < parts.Length; index++)
        {
            SurfacePart currentPart = Parts[index];
            SurfacePart originalPart = original.Parts[index];
            if (currentPart.MaterialId != originalPart.MaterialId ||
                !currentPart.Positions.SequenceEqual(originalPart.Positions) ||
                !currentPart.Uvs.SequenceEqual(originalPart.Uvs) ||
                !currentPart.Triangles.SequenceEqual(originalPart.Triangles))
                throw new InvalidDataException($"The original and retargeted model geometry differs in part {index}.");

            SurfaceSkinBinding? currentSkin = currentPart.Skinning;
            SurfaceSkinBinding? originalSkin = originalPart.Skinning;
            if ((currentSkin is null) != (originalSkin is null) ||
                (currentSkin is not null && originalSkin is not null &&
                 !currentSkin.VertexWeights.AsSpan().SequenceEqual(originalSkin.VertexWeights)))
                throw new InvalidDataException($"The original and retargeted skin weights differ in part {index}.");

            parts[index] = currentPart with { Skinning = originalSkin };
        }

        return this with { Parts = parts };
    }
}

// ERModel's typed command stream, independently implemented from the format described in
// Helco/Pitfall (5f1b941). Unlike the legacy scanner, optional streams are controlled by flags.
public static class ModelSurfaceReader
{
    sealed record ArchiveIndex(string Path, long Length, DateTime LastWriteUtc, ArcFileLayout Layout,
        IReadOnlyDictionary<uint, ArcEntry> Entries);
    sealed record PreviewArchiveCatalog(ArchiveIndex Shaders, ArchiveIndex Textures);

    static readonly object CatalogGate = new();
    static readonly Dictionary<string, PreviewArchiveCatalog> Catalogs = new(StringComparer.OrdinalIgnoreCase);
    static readonly Queue<string> CatalogOrder = new();

    public static ModelSurface Read(byte[] bytes, CancellationToken token = default)
    {
        using var stream = new MemoryStream(bytes, false);
        using var reader = new BinaryReader(stream);
        if (!reader.ReadBytes(6).SequenceEqual(new byte[6])) throw new InvalidDataException("Not a supported Pitfall model header.");
        var nameBytes = new List<byte>();
        for (int i = 0; i < 97; i++)
        {
            byte b = reader.ReadByte();
            if (b == 0) break;
            if (i == 96) throw new InvalidDataException("Model name is too long.");
            nameBytes.Add(b);
        }
        string name = System.Text.Encoding.ASCII.GetString(nameBytes.ToArray());
        if (reader.ReadByte() != 0) throw new InvalidDataException("Missing model header terminator.");
        reader.ReadSingle();
        int groups = Count(reader, 100_000);
        var parts = new List<SurfacePart>();
        long totalVertices = 0;
        for (int g = 0; g < groups; g++)
        {
            reader.ReadInt32();
            int variants = Count(reader, 100_000);
            for (int v = 0; v < variants; v++)
            {
                uint material = reader.ReadUInt32(), flags = reader.ReadUInt32();
                reader.ReadUInt32(); // reported geometry count, not a byte length
                bool extra = false;
                var bonePalette = new SortedDictionary<int, int>();
                while (true)
                {
                    token.ThrowIfCancellationRequested();
                    byte command = reader.ReadByte();
                    if (command == 6) break;
                    if (command == 1)
                    {
                        ushort bone = reader.ReadUInt16();
                        byte slot = reader.ReadByte();
                        bonePalette[slot] = bone;
                        continue;
                    }
                    if (command is 2 or 4) { extra = true; continue; }
                    if (command is 3 or 5) { extra = false; continue; }
                    if (command != 0) throw new InvalidDataException($"Unknown model command {command} at {stream.Position - 1}.");
                    // In PS2 models, flag 0x10 selects signed 16-bit fixed-point components
                    // (12 fractional bits), not IEEE binary16. This was measured against the
                    // same named PC model; see docs/MODEL-SURFACES.md.
                    bool fixedPoint = (flags & 16) != 0;
                    int n = Count(reader, 1_000_000);
                    totalVertices += n;
                    if (totalVertices > 4_000_000) throw new InvalidDataException("Model exceeds the preview vertex budget.");
                    long required = (long)n * ((fixedPoint ? 8 : 16) + ((flags & 2) != 0 ? (fixedPoint ? 4 : 8) : 0) + ((flags & 4) != 0 ? 4 : 0) + ((flags & 8) != 0 ? 4 : 0) + (extra ? 4 : 0));
                    if (required > stream.Length - stream.Position) throw new InvalidDataException("Truncated model vertex streams.");
                    var positions = new Vector3[n];
                    for (int i = 0; i < n; i++)
                    {
                        float x, y, z;
                        if (fixedPoint)
                        {
                            x = ReadFixedPoint12(reader);
                            y = ReadFixedPoint12(reader);
                            z = ReadFixedPoint12(reader);
                            ReadFixedPoint12(reader); // fourth position component, retained in the file
                        }
                        else
                        {
                            x = reader.ReadSingle();
                            y = reader.ReadSingle();
                            z = reader.ReadSingle();
                            reader.ReadSingle(); // fourth position component, retained in the file
                        }
                        positions[i] = new Vector3(x, y, z);
                        if (!float.IsFinite(positions[i].X) || !float.IsFinite(positions[i].Y) || !float.IsFinite(positions[i].Z))
                            throw new InvalidDataException($"Non-finite model position at group {g}, variant {v}, vertex {i} (flags 0x{flags:X8}, fixed-point {fixedPoint}, xyz={x:R},{y:R},{z:R}, byte offset {stream.Position}).");
                    }
                    Vector2[] uv = (flags & 2) != 0 ? new Vector2[n] : [];
                    for (int i = 0; i < uv.Length; i++)
                        uv[i] = fixedPoint
                            ? new Vector2(ReadFixedPoint12(reader), ReadFixedPoint12(reader))
                            : new Vector2(reader.ReadSingle(), reader.ReadSingle());
                    stream.Position += (long)n * (((flags & 4) != 0 ? 4 : 0) + ((flags & 8) != 0 ? 4 : 0));
                    byte[]? weights = null;
                    if (extra)
                    {
                        weights = reader.ReadBytes(checked(n * 4));
                        if (weights.Length != checked(n * 4)) throw new InvalidDataException("Truncated model skin weights.");
                    }
                    int[] strip;
                    if ((flags & 32) != 0 && (flags & 0x10000000) == 0)
                    {
                        int count = Count(reader, 4_000_000);
                        if ((long)count * 2 > stream.Length - stream.Position) throw new InvalidDataException("Truncated model index stream.");
                        strip = new int[count];
                        for (int i = 0; i < count; i++)
                        {
                            strip[i] = reader.ReadUInt16();
                            if (strip[i] >= n && strip[i] != ushort.MaxValue) throw new InvalidDataException("Model index exceeds its vertex buffer.");
                        }
                    }
                    else strip = Enumerable.Range(0, n).ToArray();
                    var triangles = new List<int>();
                    int parity = 0;
                    for (int i = 2; i < strip.Length; i++)
                    {
                        int a = strip[i - 2], b = strip[i - 1], c = strip[i];
                        if (a == 65535 || b == 65535 || c == 65535) { parity = 0; continue; }
                        if ((parity++ & 1) != 0) (a, b) = (b, a);
                        if (a == b || b == c || c == a) continue;
                        if (Vector3.Cross(positions[b] - positions[a], positions[c] - positions[a]).LengthSquared() < 1e-16f) continue;
                        triangles.Add(a); triangles.Add(b); triangles.Add(c);
                    }
                    SurfaceSkinBinding? skinning = null;
                    if (bonePalette.Count > 0)
                    {
                        int paletteLength = bonePalette.Keys.Max() + 1;
                        var palette = new int[paletteLength];
                        Array.Fill(palette, -1);
                        foreach ((int slot, int bone) in bonePalette) palette[slot] = bone;
                        if (weights is not null)
                        {
                            for (int vertex = 0; vertex < n; vertex++)
                            {
                                int weightOffset = vertex * 4;
                                for (int slot = 0; slot < 4; slot++)
                                    if (weights[weightOffset + slot] > 0 && (slot >= palette.Length || palette[slot] < 0))
                                        throw new InvalidDataException($"Model vertex {vertex} has a weight for missing skin palette slot {slot}.");
                            }
                        }
                        skinning = new SurfaceSkinBinding(palette, weights);
                    }
                    parts.Add(new SurfacePart(material, positions, uv, triangles.ToArray()) { Skinning = skinning });
                    bonePalette.Clear();
                }
            }
        }
        return new(name, parts.ToArray(), new Dictionary<uint, SurfaceTexture>())
        {
            ParsedByteCount = stream.Position,
            // The archive's book_book model is extremely foreshortened from the generic
            // viewer angle. This measured default exposes the open pages and cover at once.
            PreferredPreviewYaw = name.Equals("book_book", StringComparison.OrdinalIgnoreCase) ? 0.55f : null,
            PreferredPreviewPitch = name.Equals("book_book", StringComparison.OrdinalIgnoreCase) ? 0.52f : null,
        };
    }

    private static int Count(BinaryReader reader, int maximum)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > maximum) throw new InvalidDataException($"Invalid model count {count}.");
        return count;
    }

    private static float ReadFixedPoint12(BinaryReader reader) => reader.ReadInt16() / 4096f;

    public static ModelSurface Load(byte[] bytes, string directory, CancellationToken token = default)
    {
        ModelSurface model = Read(bytes, token);
        string? data = directory;
        for (int i = 0; i < 5 && data is not null; i++, data = Path.GetDirectoryName(data))
            if (File.Exists(Path.Combine(data, "shaders.arc")) && File.Exists(Path.Combine(data, "textures.arc"))) break;
        if (data is null || !File.Exists(Path.Combine(data, "shaders.arc")) || !File.Exists(Path.Combine(data, "textures.arc"))) return model;
        PreviewArchiveCatalog catalog = GetPreviewCatalog(data);
        using var shaderFile = File.OpenRead(catalog.Shaders.Path);
        using var textureFile = File.OpenRead(catalog.Textures.Path);
        return ResolveMaterials(model, new ArcArchiveReader(shaderFile), catalog.Shaders.Entries,
            new ArcArchiveReader(textureFile), catalog.Textures.Entries, token);
    }

    public static ModelSurface LoadMaterials(ModelSurface model, Stream shaderArchive, Stream textureArchive,
        CancellationToken token = default)
    {
        var shaders = new ArcArchiveReader(shaderArchive, allowUnsortedEntries: true);
        var textures = new ArcArchiveReader(textureArchive, allowUnsortedEntries: true);
        return ResolveMaterials(model, shaders, UniqueIds(shaders.Read().Entries), textures,
            UniqueIds(textures.Read().Entries), token);
    }

    static Dictionary<uint, ArcEntry> UniqueIds(IReadOnlyList<ArcEntry> entries) => entries
        .GroupBy(entry => entry.StoredCrc).Where(group => group.Count() == 1)
        .ToDictionary(group => group.Key, group => group.Single());

    static ModelSurface ResolveMaterials(ModelSurface model, ArcArchiveReader shaders,
        IReadOnlyDictionary<uint, ArcEntry> shaderIds, ArcArchiveReader textures,
        IReadOnlyDictionary<uint, ArcEntry> textureIds, CancellationToken token)
    {
        var resolved = new Dictionary<uint, SurfaceTexture>();
        var collision = new HashSet<uint>();
        var hidden = new HashSet<uint>();
        var untextured = new HashSet<uint>();
        var materialNames = new Dictionary<uint, string>();
        var decodedTextures = new Dictionary<uint, SurfaceTexture>();
        foreach (uint id in model.Parts.Select(p => p.MaterialId).Distinct())
        {
            token.ThrowIfCancellationRequested();
            if (!shaderIds.TryGetValue(id, out ArcEntry? shader)) continue;
            materialNames[id] = shader.Name;
            // An explicit preview filter for collision-named shaders, not a claim about shader flags.
            if (shader.Name.Contains("collision", StringComparison.OrdinalIgnoreCase) ||
                shader.Name is "gp_occluder" or "gp_effector" or "gp_wall_native") 
            {
                collision.Add(id);
                hidden.Add(id);
            }
            else if (shader.Name.Contains("helper", StringComparison.OrdinalIgnoreCase) ||
                     shader.Name.Contains("debug", StringComparison.OrdinalIgnoreCase) ||
                     shader.Name.Equals("occluder", StringComparison.OrdinalIgnoreCase))
            {
                hidden.Add(id);
            }
            using Stream shaderPayload = shaders.OpenEntry(shader);
            using var r = new BinaryReader(shaderPayload);
            bool nameComplete = false;
            for (int i = 0; i <= 1024 && shaderPayload.Position < shaderPayload.Length; i++)
            {
                if (r.ReadByte() != 0) continue;
                nameComplete = true;
                break;
            }
            if (!nameComplete || shaderPayload.Length - shaderPayload.Position < 42) continue;
            byte layers = r.ReadByte();
            if (layers == 0)
            {
                untextured.Add(id);
                continue;
            }
            if (shaderPayload.Length - shaderPayload.Position < 45) continue;
            shaderPayload.Position += 41; // shader fields preceding first texture layer
            uint textureId = r.ReadUInt32();
            if (textureId == 0)
            {
                untextured.Add(id);
                continue;
            }
            if (decodedTextures.TryGetValue(textureId, out SurfaceTexture? sharedTexture))
            {
                resolved[id] = sharedTexture;
                continue;
            }
            if (!textureIds.TryGetValue(textureId, out ArcEntry? texture) || texture.Size > 32 * 1024 * 1024) continue;
            using Stream payload = textures.OpenEntry(texture);
            byte[] textureBytes = new byte[checked((int)texture.Size)];
            payload.ReadExactly(textureBytes);
            try
            {
                TxflTexture decoded = XboxXprTextureReader.HasMagic(textureBytes)
                    ? XboxXprTextureReader.Read(textureBytes).Decode()
                    : TxflCodec.Decode(textureBytes);
                var surfaceTexture = new SurfaceTexture(texture.Name, decoded.Header.Width, decoded.Header.Height, decoded.Rgba32);
                decodedTextures[textureId] = surfaceTexture;
                resolved[id] = surfaceTexture;
            }
            catch (Exception error) when (error is TxflException or InvalidDataException)
            {
                // Unsupported textures leave a visible grey mesh rather than losing its geometry.
            }
        }
        return model with
        {
            Textures = resolved,
            CollisionMaterialIds = collision,
            HiddenMaterialIds = hidden,
            MaterialNames = materialNames,
            UntexturedMaterialIds = untextured
        };
    }

    static PreviewArchiveCatalog GetPreviewCatalog(string dataDirectory)
    {
        string root = Path.GetFullPath(dataDirectory);
        string shaderPath = Path.Combine(root, "shaders.arc");
        string texturePath = Path.Combine(root, "textures.arc");
        lock (CatalogGate)
        {
            if (Catalogs.TryGetValue(root, out var cached) && IsCurrent(cached.Shaders) && IsCurrent(cached.Textures))
                return cached;

            PreviewArchiveCatalog catalog = new(ReadIndex(shaderPath), ReadIndex(texturePath));
            Catalogs[root] = catalog;
            if (!CatalogOrder.Contains(root, StringComparer.OrdinalIgnoreCase)) CatalogOrder.Enqueue(root);
            while (CatalogOrder.Count > 4)
            {
                string expired = CatalogOrder.Dequeue();
                if (!string.Equals(expired, root, StringComparison.OrdinalIgnoreCase)) Catalogs.Remove(expired);
            }
            return catalog;
        }

        static bool IsCurrent(ArchiveIndex index)
        {
            var info = new FileInfo(index.Path);
            return info.Exists && info.Length == index.Length && info.LastWriteTimeUtc == index.LastWriteUtc;
        }

        static ArchiveIndex ReadIndex(string path)
        {
            var info = new FileInfo(path);
            using var file = File.OpenRead(path);
            ArcArchive archive = new ArcArchiveReader(file).Read();
            var uniqueEntries = UniqueIds(archive.Entries);
            info.Refresh();
            return new ArchiveIndex(path, info.Length, info.LastWriteTimeUtc,
                new ArcFileLayout(archive.ByteOrder, archive.TablePosition), uniqueEntries);
        }
    }
}
