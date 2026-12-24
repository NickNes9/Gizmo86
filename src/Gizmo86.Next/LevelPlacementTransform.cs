using System.Numerics;

enum LevelTransformField { Position, Rotation, Scale }

readonly record struct LevelPlacementTransform(Vector3 Position, Quaternion? Rotation, Vector3? Scale, bool UniformScaleOnly = false)
{
    public Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale ?? Vector3.One)
        * Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(Rotation ?? Quaternion.Identity))
        * Matrix4x4.CreateTranslation(Position);

    public bool Supports(LevelTransformField field) => field switch
    {
        LevelTransformField.Rotation => Rotation.HasValue,
        LevelTransformField.Scale => Scale.HasValue,
        _ => true
    };

    public Vector3 Value(LevelTransformField field) => field switch
    {
        LevelTransformField.Rotation when Rotation is Quaternion q => EulerDegrees(q),
        LevelTransformField.Scale when Scale is Vector3 s => s,
        LevelTransformField.Position => Position,
        _ => throw new InvalidOperationException("This placement does not support that transform.")
    };

    public LevelPlacementTransform WithValue(LevelTransformField field, Vector3 value)
    {
        if (!Supports(field) || !float.IsFinite(value.X) || !float.IsFinite(value.Y) || !float.IsFinite(value.Z))
            throw new InvalidDataException("Enter three finite values for a supported transform.");
        if (field == LevelTransformField.Position)
        {
            if (Math.Abs(value.X)>100000 || Math.Abs(value.Y)>100000 || Math.Abs(value.Z)>100000)
                throw new InvalidDataException("Position must be within ±100000 world units.");
            return this with { Position = value };
        }
        if (field == LevelTransformField.Scale)
        {
            if (UniformScaleOnly && (value.X != value.Y || value.X != value.Z))
                throw new InvalidDataException("This model supports uniform scale only.");
            if (value.X is < .0001f or > 100000f || value.Y is < .0001f or > 100000f || value.Z is < .0001f or > 100000f)
                throw new InvalidDataException("Scale must be within 0.0001–100000 on each local axis.");
            return this with { Scale = value };
        }
        if (Math.Abs(value.X)>360000 || Math.Abs(value.Y)>360000 || Math.Abs(value.Z)>360000)
            throw new InvalidDataException("Rotation must be within ±360000 degrees.");
        var q = FromEulerDegrees(value);
        if (Rotation is Quaternion old && Quaternion.Dot(q,old)<0)
            q = new(-q.X,-q.Y,-q.Z,-q.W);
        return this with { Rotation = q };
    }

    public LevelPlacementTransform ResetField(LevelTransformField field, LevelPlacementTransform original) =>
        field switch
        {
            LevelTransformField.Position => this with { Position = original.Position },
            LevelTransformField.Rotation when Supports(field) && original.Supports(field) => this with { Rotation = original.Rotation },
            LevelTransformField.Scale when Supports(field) && original.Supports(field) => this with { Scale = original.Scale },
            _ => throw new InvalidOperationException("This placement does not support that transform.")
        };

    // Absolute native XYZ Euler angles in degrees. System.Numerics uses row vectors,
    // so the composed basis is Rx * Ry * Rz (apply X, then Y, then Z).
    public static Quaternion FromEulerDegrees(Vector3 degrees)
    {
        const float radians = MathF.PI / 180f;
        float x = MathF.IEEERemainder(degrees.X,360f)*radians;
        float y = MathF.IEEERemainder(degrees.Y,360f)*radians;
        float z = MathF.IEEERemainder(degrees.Z,360f)*radians;
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(
            Matrix4x4.CreateRotationX(x)*Matrix4x4.CreateRotationY(y)*Matrix4x4.CreateRotationZ(z)));
    }

    public static Vector3 EulerDegrees(Quaternion orientation)
    {
        Matrix4x4 m = Matrix4x4.CreateFromQuaternion(Quaternion.Normalize(orientation));
        // At the singularity X and Z are coupled; choose Z=0. The returned
        // orientation remains equivalent to the stored quaternion.
        float sy = Math.Clamp(-m.M13,-1f,1f);
        float cy = MathF.Sqrt(m.M11*m.M11+m.M12*m.M12);
        float x, z;
        float y = MathF.Atan2(sy,cy);
        if (cy > 1e-5f)
        {
            x = MathF.Atan2(m.M23,m.M33);
            z = MathF.Atan2(m.M12,m.M11);
        }
        else
        {
            x = MathF.Atan2(sy*m.M21,m.M22);
            z = 0;
        }
        const float degrees = 180f / MathF.PI;
        return new Vector3(x,y,z)*degrees;
    }
}
