using System.Text.Json;

namespace Gizmo86.Core.Gameplay;

/// <summary>Reads and writes bounded saved-run route documents for later replay.</summary>
public static class PlayerRouteTraceJsonCodec
{
    public const int MaximumDocumentBytes = 64 * 1024 * 1024;
    public const int MaximumSamples = 250_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        MaxDepth = 32
    };

    public static byte[] Serialize(PlayerRouteTraceDocument document)
    {
        Validate(document);
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
        if (json.Length > MaximumDocumentBytes)
            throw new InvalidDataException($"Route JSON exceeds the {MaximumDocumentBytes / 1024 / 1024} MB limit.");
        return json;
    }

    public static PlayerRouteTraceDocument Deserialize(ReadOnlySpan<byte> json)
    {
        if (json.Length == 0)
            throw new InvalidDataException("Route JSON is empty.");
        if (json.Length > MaximumDocumentBytes)
            throw new InvalidDataException($"Route JSON exceeds the {MaximumDocumentBytes / 1024 / 1024} MB limit.");

        PlayerRouteTraceDocument document = JsonSerializer.Deserialize<PlayerRouteTraceDocument>(json, JsonOptions)
            ?? throw new InvalidDataException("Route JSON does not contain a route document.");
        Validate(document);
        return document;
    }

    private static void Validate(PlayerRouteTraceDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (document.SchemaVersion is < 1 or > 4)
            throw new InvalidDataException($"Route schema {document.SchemaVersion} is not supported.");
        if (document.StartedAtUtc == default || document.StoppedAtUtc == default ||
            document.StoppedAtUtc < document.StartedAtUtc)
            throw new InvalidDataException("Route start and stop times are invalid.");
        if (document.StopwatchFrequency <= 0)
            throw new InvalidDataException("Route StopwatchFrequency must be positive.");
        if (document.SampleCadenceMilliseconds is < 1 or > 60_000)
            throw new InvalidDataException("Route sample cadence must be between 1 and 60,000 milliseconds.");
        if (document.Samples is null || document.Samples.Count == 0)
            throw new InvalidDataException("Route document has no samples.");
        if (document.Samples.Count > MaximumSamples)
            throw new InvalidDataException($"Route exceeds the {MaximumSamples:N0}-sample limit.");

        if (document.Metadata is { } metadata &&
            (metadata.CaptureKind != "position-route" ||
             metadata.PoseKind is not ("none" or "root-transform-only") ||
             metadata.CharacterModelId is { Length: > 256 } || metadata.RigId is { Length: > 256 }))
            throw new InvalidDataException("This build accepts position-route data only; skeletal-pose files need a compatible rig-aware playback reader.");

        foreach (PlayerRouteTraceSample? sample in document.Samples)
        {
            if (sample is null || sample.Sequence <= 0 || sample.SampledAtUtc == default ||
                sample.LevelName is null || sample.ActiveCharacter is null ||
                sample.CharacterModelId is { Length: > 256 } || sample.RigId is { Length: > 256 } ||
                sample.PresentedFrameCount is < 0 ||
                !IsFiniteOrNull(sample.RotationEulerX) || !IsFiniteOrNull(sample.RotationEulerY) ||
                !IsFiniteOrNull(sample.RotationEulerZ))
                throw new InvalidDataException("Route contains invalid sample metadata.");
        }

        // Reuse the playback parser's visit, timestamp, and finite-position checks at the file boundary.
        _ = new PlayerRouteTracePlayback(document);
    }

    private static bool IsFiniteOrNull(float? value) =>
        value is null || float.IsFinite(value.Value);
}
