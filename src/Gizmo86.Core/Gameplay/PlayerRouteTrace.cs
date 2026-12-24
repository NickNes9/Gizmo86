namespace Gizmo86.Core.Gameplay;

/// <summary>
/// A user-exported, read-only position trace. The current PC telemetry source samples
/// approximately every 100 ms and may attach the latest successful D3D Present counter.
/// This provides a render-frame anchor for later replay analysis and optional raw facing data,
/// but is not a game-simulation frame stream or an in-game ghost by itself.
/// </summary>
public sealed record PlayerRouteTraceDocument(
    int SchemaVersion,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset StoppedAtUtc,
    long StopwatchFrequency,
    string ExecutableFingerprint,
    int SampleCadenceMilliseconds,
    IReadOnlyList<PlayerRouteTraceSample> Samples,
    PlayerRouteTraceMetadata? Metadata = null);

/// <summary>Describes the payload actually present in a portable recording.</summary>
public sealed record PlayerRouteTraceMetadata(
    string CaptureKind = "position-route",
    string PoseKind = "root-transform-only",
    string? CharacterModelId = null,
    string? RigId = null,
    bool IsPracticeCopy = false);

public sealed record PlayerRouteTraceSample(
    int Sequence,
    long ElapsedStopwatchTicks,
    long? PresentedFrameCount,
    DateTimeOffset SampledAtUtc,
    uint LevelCrc,
    string LevelName,
    int VisitNumber,
    string ActiveCharacter,
    float X,
    float Y,
    float Z,
    float? RotationEulerX = null,
    float? RotationEulerY = null,
    float? RotationEulerZ = null,
    string? CharacterModelId = null,
    string? RigId = null);
