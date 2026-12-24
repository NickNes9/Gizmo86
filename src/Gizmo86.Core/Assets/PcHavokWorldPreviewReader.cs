using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Models;

namespace Gizmo86.Core.Assets;

/// <summary>
/// Decodes inline triangle geometry referenced by PC level Havok rigid-body primitives.
/// This is a static Files preview; it is not a live query of Pitfall's active physics world.
/// </summary>
public static class PcHavokWorldPreviewReader
{
    private const uint WorldMagic = 0x1765ABC2;
    private const uint EscapedToken = 0x12ABCDEF;
    private const int MaximumWorlds = 32;
    private const int MaximumEmbeddedFiles = 65_536;
    private const int MaximumStringBytes = 4096;
    private const int MaximumVerticesPerGeometry = 1_000_000;
    private const int MaximumTrianglesPerGeometry = 2_000_000;
    private const long MaximumPreviewVertices = 2_000_000;
    private const int MaximumPreviewParts = 20_000;

    private static readonly IReadOnlyDictionary<string, uint> TokenHashes = BuildTokenHashes();

    public sealed record Result(ModelSurface? Surface, string WorldName, uint Version,
        int InlineGeometryCount, int ReferencedShapeCount, int MissingGeometryCount,
        int DisabledShapeCount, bool Complete, string? IncompleteReason, int WorldByteOffset);

    /// <summary>
    /// Reads a bounded binary Havok world embedded in a PC level payload. Unknown world
    /// features stop the scan and are reported; already decoded rigid-body surfaces remain
    /// available as a clearly partial static preview.
    /// </summary>
    public static Result? Read(byte[] levelPayload, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(levelPayload);
        if (levelPayload.Length > PcJbspLevelReader.MaximumPayloadBytes)
            throw new InvalidDataException("PC level payload exceeds the measured 64 MiB read limit.");
        if (levelPayload.Length < sizeof(uint)) return null;

        var payload = levelPayload.AsSpan();
        int candidateCount = 0;
        for (int offset = 0; offset <= payload.Length - sizeof(uint); offset++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (BinaryPrimitives.ReadUInt32LittleEndian(payload[offset..]) != WorldMagic) continue;
            if (++candidateCount > MaximumWorlds) break;
            try
            {
                Result candidate = ReadCandidate(levelPayload, offset, cancellationToken);
                if (candidate.Complete || candidate.Surface is not null) return candidate;
            }
            catch (Exception error) when (error is InvalidDataException or IOException or
                OverflowException or ArgumentException)
            {
                // A level may contain this integer in an unrelated resource. Continue until
                // the full envelope, binary marker and BEGIN_WORLD stream all validate.
            }
        }
        return null;
    }

    private static Result ReadCandidate(byte[] payload, int offset, CancellationToken token)
    {
        using var stream = new MemoryStream(payload, writable: false) { Position = offset };
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        if (reader.ReadUInt32() != WorldMagic) throw new InvalidDataException("Invalid Havok world marker.");

        uint embeddedCount = reader.ReadUInt32();
        if (embeddedCount > MaximumEmbeddedFiles)
            throw new InvalidDataException("Havok embedded-file count exceeds the safety limit.");
        for (uint index = 0; index < embeddedCount; index++)
        {
            token.ThrowIfCancellationRequested();
            int length = reader.ReadInt32();
            if (length < 0 || length > stream.Length - stream.Position)
                throw new InvalidDataException("Havok embedded-file length is out of range.");
            stream.Position += length;
        }

        byte format = reader.ReadByte();
        if (format != (byte)'B')
            throw new InvalidDataException(format == (byte)'A'
                ? "ASCII Havok worlds are not supported by this preview."
                : "Invalid Havok format marker.");

        var parser = new BinaryWorldParser(reader, stream, token);
        return parser.Read(offset);
    }

    private sealed class BinaryWorldParser(BinaryReader reader, Stream stream, CancellationToken cancellationToken)
    {
        private readonly Dictionary<string, InlineGeometry> geometries = new(StringComparer.Ordinal);
        private readonly List<SurfacePart> parts = [];
        private readonly HashSet<uint> plainMaterials = [];
        private string worldName = "Havok world";
        private uint version;
        private float worldScale = 1f;
        private int referencedShapeCount;
        private int missingGeometryCount;
        private int disabledShapeCount;
        private long totalVertices;
        private uint nextMaterial = 1;
        private string? incompleteReason;

        public Result Read(int worldOffset)
        {
            Expect("BEGIN_WORLD");
            worldName = ReadString();
            Expect("VERSION");
            version = ReadUInt();
            Expect("WORLD_SCALE");
            worldScale = ReadFiniteFloat("world scale");
            if (worldScale is <= 0 or > 10_000)
                throw new InvalidDataException("Havok world scale is outside the preview range.");

            bool complete = false;
            while (stream.Position < stream.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                uint token = ReadToken();
                if (Is(token, "FAST_SUBSPACE"))
                {
                    _ = ReadBoolean();
                }
                else if (Is(token, "BEGIN_GEOMETRY"))
                {
                    try { ReadGeometry(); }
                    catch (UnsupportedHavokFeatureException error)
                    {
                        incompleteReason = error.Message;
                        break;
                    }
                }
                else if (Is(token, "BEGIN_SUBSPACE"))
                {
                    try { ReadSubspace(); }
                    catch (UnsupportedHavokFeatureException error)
                    {
                        incompleteReason = error.Message;
                        break;
                    }
                    if (incompleteReason is not null) break;
                }
                else if (Is(token, "BEGIN_MARKER_LIST"))
                {
                    SkipMarkerList();
                }
                else if (Is(token, "END_WORLD"))
                {
                    complete = true;
                    break;
                }
                else
                {
                    incompleteReason = $"Stopped at unsupported world token 0x{token:X8}.";
                    break;
                }
            }
            if (!complete && incompleteReason is null)
                incompleteReason = "The embedded world ended before END_WORLD.";

            ModelSurface? surface = parts.Count == 0 ? null : new ModelSurface(
                $"{worldName} · Havok collision shapes", parts.ToArray(),
                new Dictionary<uint, SurfaceTexture>())
            {
                UntexturedMaterialIds = plainMaterials,
                TrustSourceNormalsForPreview = true,
                PreferredPreviewYaw = -0.24f,
                PreferredPreviewPitch = 0.16f,
            };
            return new Result(surface, worldName, version, geometries.Count, referencedShapeCount,
                missingGeometryCount, disabledShapeCount, complete, incompleteReason, worldOffset);
        }

        private void ReadGeometry()
        {
            uint kind = ReadToken();
            if (!Is(kind, "Inline"))
                throw new UnsupportedHavokFeatureException(
                    $"Unsupported Havok geometry type 0x{kind:X8}; external/TKFile geometry is not decoded.");

            string name = ReadString();
            uint vertexCount = ReadBoundedCount(MaximumVerticesPerGeometry, "Havok geometry vertex count");
            var vertices = new Vector3[(int)vertexCount];
            for (int index = 0; index < vertices.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                vertices[index] = ReadVector3();
                if (!IsFinite(vertices[index]))
                    throw new InvalidDataException($"Havok geometry {name} contains a non-finite vertex.");
            }

            uint triangleCount = ReadBoundedCount(MaximumTrianglesPerGeometry, "Havok geometry triangle count");
            int indexCount = checked((int)triangleCount * 3);
            var triangles = new int[indexCount];
            for (int index = 0; index < triangles.Length; index++)
            {
                uint rawIndex = ReadUInt();
                // Helco's independently implemented reader casts serialized indices to ushort.
                int decoded = unchecked((ushort)rawIndex);
                if (decoded >= vertices.Length)
                    throw new InvalidDataException($"Havok geometry {name} has an out-of-range triangle index.");
                triangles[index] = decoded;
            }
            Expect("END_GEOMETRY");
            geometries.TryAdd(name, new InlineGeometry(vertices, triangles));
        }

        private void ReadSubspace()
        {
            _ = ReadString(); // name
            Expect("GRAVITY");
            _ = ReadVector3();
            Expect("TOLERANCE");
            _ = ReadFiniteFloat("subspace tolerance");
            if (version >= 1340)
            {
                Expect("HAS_DEACTIVATOR");
                if (ReadBoolean())
                {
                    Expect("DEACTIVATOR_SHORT_FREQUENCY");
                    _ = ReadFiniteFloat("short deactivator frequency");
                    Expect("DEACTIVATOR_LONG_FREQUENCY");
                    _ = ReadFiniteFloat("long deactivator frequency");
                }
            }
            Expect("RESOLVER");
            uint resolver = ReadToken();
            if (!Is(resolver, "ComplexFriction"))
                throw new UnsupportedHavokFeatureException($"Unsupported Havok resolver 0x{resolver:X8}.");

            while (stream.Position < stream.Length)
            {
                cancellationToken.ThrowIfCancellationRequested();
                uint token = ReadToken();
                if (Is(token, "BEGIN_COLLECTION"))
                {
                    uint collectionType = ReadToken();
                    if (!Is(collectionType, "RBCollection"))
                    {
                        incompleteReason = $"Stopped at unsupported Havok collection 0x{collectionType:X8}.";
                        return;
                    }
                    ReadRigidBodyCollection();
                }
                else if (Is(token, "NO_COLLISION"))
                {
                    _ = ReadString();
                    _ = ReadString();
                }
                else if (Is(token, "BEGIN_DISABLED_COLLISIONS_LIST"))
                {
                    SkipDisabledCollisionList();
                }
                else if (Is(token, "BEGIN_ENABLED_COLLISION_GROUPS"))
                {
                    SkipEnabledCollisionGroups();
                }
                else if (Is(token, "BEGIN_ACTION"))
                {
                    uint action = ReadToken();
                    if (Is(action, "Drag")) SkipDragAction();
                    else
                    {
                        incompleteReason = $"Rigid-body shapes were decoded before unsupported Havok action 0x{action:X8}.";
                        return;
                    }
                }
                else if (Is(token, "BEGIN_DEFLECTOR"))
                {
                    uint deflector = ReadToken();
                    incompleteReason = $"Rigid-body shapes were decoded before unsupported Havok deflector 0x{deflector:X8}.";
                    return;
                }
                else if (Is(token, "END_SUBSPACE"))
                {
                    return;
                }
                else
                {
                    incompleteReason = $"Rigid-body shapes were decoded before unsupported subspace token 0x{token:X8}.";
                    return;
                }
            }
        }

        private void ReadRigidBodyCollection()
        {
            _ = ReadString(); // collection name
            Expect("ODE_SOLVER");
            uint solver = ReadToken();
            if (!Is(solver, "Euler") && !Is(solver, "RK45"))
                throw new UnsupportedHavokFeatureException($"Unsupported Havok solver 0x{solver:X8}.");
            Expect("REFRESH_RATE");
            _ = ReadFiniteFloat("rigid-body refresh rate");

            uint token;
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                token = ReadToken();
                if (Is(token, "BEGIN_RIGID_BODY"))
                {
                    ReadRigidBody();
                }
                else if (Is(token, "NO_COLLISION"))
                {
                    _ = ReadString();
                    _ = ReadString();
                }
                else if (Is(token, "END_COLLECTION"))
                {
                    return;
                }
                else
                {
                    throw new InvalidDataException($"Unexpected token 0x{token:X8} in Havok rigid-body collection.");
                }
            }
        }

        private void ReadRigidBody()
        {
            string bodyName = ReadString();
            Expect("ELLASTICITY"); _ = ReadFiniteFloat("body elasticity");
            Expect("STATIC_FRICTION"); _ = ReadFiniteFloat("body static friction");
            Expect("DYNAMIC_FRICTION"); _ = ReadFiniteFloat("body dynamic friction");
            Expect("ROTATION"); Quaternion bodyRotation = ReadAngleAxis();
            Expect("TRANSLATION"); Vector3 bodyTranslation = ReadVector3();
            Expect("LINEAR_VELOCITY"); _ = ReadVector3();
            Expect("ANGULAR_VELOCITY"); _ = ReadVector3();
            Expect("COLLISIONS_DISABLED"); bool bodyDisabled = ReadBoolean();
            Expect("ACTIVE"); _ = ReadBoolean();
            Expect("DISPLACEMENT"); _ = ReadVector3();

            uint token = ReadToken();
            if (Is(token, "DISPLAY_BODY"))
            {
                _ = ReadString();
                if (version >= 160)
                {
                    Expect("CASTS_SHADOWS");
                    _ = ReadBoolean();
                }
                token = ReadToken();
            }

            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (Is(token, "END_RIGID_BODY")) return;
                if (!Is(token, "BEGIN_PRIMITIVE"))
                    throw new InvalidDataException($"Unexpected token 0x{token:X8} in Havok rigid body.");

                ReadPrimitive(bodyName, bodyRotation, bodyTranslation, bodyDisabled);
                token = ReadToken();
            }
        }

        private void ReadPrimitive(string bodyName, Quaternion bodyRotation,
            Vector3 bodyTranslation, bool bodyDisabled)
        {
            uint type = ReadToken();
            bool geometric = Is(type, "GeometricPrimitive");
            bool planar = Is(type, "PlanarPrimitive");
            bool spherical = Is(type, "SphericalPrimitive");
            if (!geometric && !planar && !spherical)
                throw new UnsupportedHavokFeatureException($"Unsupported Havok primitive 0x{type:X8}.");

            string primitiveName = ReadString();
            Expect("MASS"); _ = ReadFiniteFloat("primitive mass");
            Expect("ROTATION"); Quaternion primitiveRotation = ReadAngleAxis();
            Expect("TRANSLATION"); Vector3 primitiveTranslation = ReadVector3();
            if (version >= 1350)
            {
                Expect("COLLISION_MASK");
                _ = ReadUInt();
            }

            string? geometryName = null;
            if (geometric)
            {
                Expect("GEOMETRY");
                geometryName = ReadString();
                if (version >= 140)
                {
                    Expect("CONVEX");
                    _ = ReadBoolean();
                }
            }
            else if (planar)
            {
                Expect("PLANE");
                _ = ReadVector3();
                _ = ReadFiniteFloat("plane distance");
            }
            else
            {
                Expect("RADIUS");
                _ = ReadFiniteFloat("sphere radius");
            }

            Expect("COLLISIONS_DISABLED");
            bool primitiveDisabled = ReadBoolean();
            Expect("END_PRIMITIVE");
            if (!geometric) return;
            referencedShapeCount++;
            if (bodyDisabled || primitiveDisabled)
            {
                disabledShapeCount++;
                return;
            }
            if (!geometries.TryGetValue(geometryName!, out InlineGeometry? geometry))
            {
                missingGeometryCount++;
                return;
            }
            if (parts.Count >= MaximumPreviewParts)
                throw new InvalidDataException("Havok preview exceeds the safe part limit.");
            totalVertices = checked(totalVertices + geometry.Vertices.Length);
            if (totalVertices > MaximumPreviewVertices)
                throw new InvalidDataException("Havok preview exceeds the safe vertex limit.");

            var positions = new Vector3[geometry.Vertices.Length];
            for (int index = 0; index < positions.Length; index++)
            {
                Vector3 point = Vector3.Transform(geometry.Vertices[index], primitiveRotation);
                point = Vector3.Transform(point + primitiveTranslation, bodyRotation);
                positions[index] = (point + bodyTranslation) * worldScale;
            }
            uint material = nextMaterial++;
            parts.Add(new SurfacePart(material, positions, new Vector2[positions.Length], geometry.Triangles));
            plainMaterials.Add(material);
        }

        private void SkipDisabledCollisionList()
        {
            _ = ReadString();
            while (true)
            {
                uint token = ReadToken();
                if (Is(token, "END_DISABLED_COLLISIONS_LIST")) return;
                if (!Is(token, "NO_COLLISION"))
                    throw new InvalidDataException("Unexpected token in Havok disabled-collision list.");
                _ = ReadString();
                uint fromType = ReadToken();
                if (!Is(fromType, "RIGID_BODY") && !Is(fromType, "PRIMITIVE"))
                    throw new InvalidDataException("Unknown Havok disabled-collision specifier.");
                _ = ReadString();
                uint toType = ReadToken();
                if (!Is(toType, "RIGID_BODY") && !Is(toType, "PRIMITIVE"))
                    throw new InvalidDataException("Unknown Havok disabled-collision specifier.");
            }
        }

        private void SkipEnabledCollisionGroups()
        {
            _ = ReadString();
            while (true)
            {
                uint token = ReadToken();
                if (Is(token, "END_ENABLED_COLLISION_GROUPS")) return;
                if (!Is(token, "COLLISIONS_ENABLED"))
                    throw new InvalidDataException("Unexpected token in Havok enabled-collision groups.");
                Expect("GROUP"); _ = reader.ReadInt32();
                Expect("GROUP"); _ = reader.ReadInt32();
            }
        }

        private void SkipDragAction()
        {
            _ = ReadString();
            Expect("LINEAR_DRAG"); _ = ReadFiniteFloat("linear drag");
            Expect("ANGULAR_DRAG"); _ = ReadFiniteFloat("angular drag");
            Expect("END_ACTION");
        }

        private void SkipMarkerList()
        {
            _ = ReadString();
            while (true)
            {
                uint token = ReadToken();
                if (Is(token, "END_MARKER_LIST")) return;
                if (!Is(token, "BEGIN_MARKER"))
                    throw new InvalidDataException("Unexpected token in Havok marker list.");
                _ = ReadString();
                _ = ReadVector3();
                _ = ReadAngleAxis();
            }
        }

        private void Expect(string name)
        {
            uint actual = ReadToken();
            if (!Is(actual, name))
                throw new InvalidDataException($"Expected Havok token {name}, got 0x{actual:X8}.");
        }

        private uint ReadToken()
        {
            uint token = ReadUInt();
            return token == EscapedToken ? ReadUInt() : token;
        }

        private string ReadString()
        {
            var bytes = new List<byte>(32);
            while (bytes.Count < MaximumStringBytes)
            {
                byte value = reader.ReadByte();
                if (value == 0) return Encoding.UTF8.GetString(bytes.ToArray());
                bytes.Add(value);
            }
            throw new InvalidDataException("Havok string exceeds the safety limit.");
        }

        private uint ReadUInt() => reader.ReadUInt32();
        private uint ReadBoundedCount(int limit, string label)
        {
            uint value = ReadUInt();
            if (value > limit) throw new InvalidDataException($"{label} exceeds the safety limit.");
            return value;
        }

        private float ReadFiniteFloat(string label)
        {
            float value = reader.ReadSingle();
            if (!float.IsFinite(value)) throw new InvalidDataException($"Havok {label} is not finite.");
            return value;
        }

        private Vector3 ReadVector3() => new(ReadFiniteFloat("vector X"), ReadFiniteFloat("vector Y"), ReadFiniteFloat("vector Z"));
        private Quaternion ReadAngleAxis()
        {
            float angle = ReadFiniteFloat("rotation angle");
            Vector3 axis = ReadVector3();
            float lengthSquared = axis.LengthSquared();
            if (!float.IsFinite(lengthSquared) || lengthSquared < 1e-12f)
                return Quaternion.Identity;
            return Quaternion.CreateFromAxisAngle(axis, angle);
        }

        private bool ReadBoolean()
        {
            byte value = reader.ReadByte();
            while (value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
                value = reader.ReadByte();
            return value != 0;
        }

        private static bool Is(uint token, string name) => token == TokenHashes[name];
    }

    private sealed record InlineGeometry(Vector3[] Vertices, int[] Triangles);

    private sealed class UnsupportedHavokFeatureException(string message) : Exception(message);

    private static IReadOnlyDictionary<string, uint> BuildTokenHashes()
    {
        string[] names =
        [
            "BEGIN_WORLD", "VERSION", "WORLD_SCALE", "FAST_SUBSPACE", "BEGIN_GEOMETRY", "Inline",
            "END_GEOMETRY", "TKFile", "BEGIN_SUBSPACE", "BEGIN_MARKER_LIST", "END_MARKER_LIST",
            "BEGIN_MARKER", "END_WORLD", "GRAVITY", "TOLERANCE", "HAS_DEACTIVATOR",
            "DEACTIVATOR_SHORT_FREQUENCY", "DEACTIVATOR_LONG_FREQUENCY", "RESOLVER", "ComplexFriction",
            "BEGIN_COLLECTION", "RBCollection", "NO_COLLISION", "BEGIN_DISABLED_COLLISIONS_LIST",
            "END_DISABLED_COLLISIONS_LIST", "BEGIN_ENABLED_COLLISION_GROUPS", "END_ENABLED_COLLISION_GROUPS",
            "COLLISIONS_ENABLED", "GROUP", "BEGIN_ACTION", "Drag", "END_ACTION", "BEGIN_DEFLECTOR",
            "END_SUBSPACE", "ODE_SOLVER", "Euler", "RK45", "REFRESH_RATE", "BEGIN_RIGID_BODY",
            "END_COLLECTION", "END_RIGID_BODY", "ELLASTICITY", "STATIC_FRICTION", "DYNAMIC_FRICTION",
            "ROTATION", "TRANSLATION", "LINEAR_VELOCITY", "ANGULAR_VELOCITY", "COLLISIONS_DISABLED",
            "ACTIVE", "DISPLACEMENT", "DISPLAY_BODY", "CASTS_SHADOWS", "BEGIN_PRIMITIVE",
            "END_PRIMITIVE", "GeometricPrimitive", "PlanarPrimitive", "SphericalPrimitive", "MASS",
            "COLLISION_MASK", "GEOMETRY", "CONVEX", "PLANE", "RADIUS", "RIGID_BODY", "PRIMITIVE",
            "LINEAR_DRAG", "ANGULAR_DRAG"
        ];
        return names.Distinct(StringComparer.Ordinal).ToDictionary(name => name, HashToken, StringComparer.Ordinal);
    }

    private static uint HashToken(string name)
    {
        uint hash = 0;
        foreach (byte value in Encoding.UTF8.GetBytes(name))
        {
            hash = unchecked((hash << 4) + value);
            uint high = hash & 0xF0000000;
            if (high != 0) hash ^= high >> 24;
            hash &= ~high;
        }
        return hash % 0x7FFFFFFF;
    }

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
