namespace Gizmo86.Core.Mods;

/// <summary>Offline position detector. A signal is a request candidate, never a game load.</summary>
public sealed class PositionPortalTrigger
{
    public sealed record Definition(uint SourceLevel, uint SourceMapWorld, uint DestinationLevel,
        float X, float Y, float Z, float Radius);

    public readonly record struct Sample(Guid Session, uint Level, uint MapWorld,
        bool? IsLoading, bool InFrontEnd, float X, float Y, float Z);

    readonly Definition definition;
    Guid session;
    bool armed;
    bool fired;

    public PositionPortalTrigger(Definition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.SourceLevel == 0 || definition.SourceMapWorld == 0 ||
            definition.DestinationLevel == 0 || definition.SourceLevel == definition.DestinationLevel ||
            !float.IsFinite(definition.X) || !float.IsFinite(definition.Y) ||
            !float.IsFinite(definition.Z) || !float.IsFinite(definition.Radius) || definition.Radius <= 0)
            throw new ArgumentException("Portal requires distinct levels, a source world and finite positive bounds.", nameof(definition));
        this.definition = definition;
    }

    /// <summary>
    /// Returns true once per session on an observed outside-to-inside crossing.
    /// Unknown/loading/front-end or mismatched world samples disarm the crossing.
    /// The caller must supply a new nonempty session identity on process/session replacement.
    /// </summary>
    public bool Observe(Sample sample)
    {
        if (sample.Session == Guid.Empty)
        {
            armed = false;
            return false;
        }
        if (session != sample.Session)
        {
            session = sample.Session;
            armed = false;
            fired = false;
        }
        if (fired) return false;
        if (sample.IsLoading != false || sample.InFrontEnd ||
            sample.Level != definition.SourceLevel || sample.MapWorld != definition.SourceMapWorld ||
            !float.IsFinite(sample.X) || !float.IsFinite(sample.Y) || !float.IsFinite(sample.Z))
        {
            armed = false;
            return false;
        }

        double dx = (double)sample.X - definition.X;
        double dy = (double)sample.Y - definition.Y;
        double dz = (double)sample.Z - definition.Z;
        bool inside = dx * dx + dy * dy + dz * dz <= (double)definition.Radius * definition.Radius;
        if (!inside)
        {
            armed = true;
            return false;
        }
        if (!armed) return false;
        armed = false;
        fired = true;
        return true;
    }

    public void RetryAfterFailedDispatch()
    {
        fired = false;
        armed = false;
    }

    public bool HasFired => fired;
    public uint DestinationLevel => definition.DestinationLevel;
}
