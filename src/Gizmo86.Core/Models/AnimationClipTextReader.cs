using System.Globalization;
using System.Numerics;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Models;

/// <summary>Renders the already-decoded PC animation envelope and channels as readable text.</summary>
public static class AnimationClipTextReader
{
    private const int MaximumPayloadLength = 16 * 1024 * 1024;
    private const int MaximumChannelsShown = 256;
    private const int MaximumEventsShown = 64;
    private const int MaximumKeysShown = 3;

    public static AssetInspection Inspect(Stream source, string entryName, CancellationToken cancellationToken = default)
    {
        byte[] bytes = AssetTextPayload.Read(source, MaximumPayloadLength, "Animation clip", cancellationToken);
        return AssetTextPayload.WithText(bytes, Describe(bytes, entryName), cancellationToken);
    }

    public static string Describe(ReadOnlySpan<byte> bytes, string entryName)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall animation clip · decoded channel data");
        output.Append("Archive entry: ").AppendLine(entryName);
        output.AppendLine("The compressed animation channels are decoded using Gizmo's PC clip reader. Header fields and event resource/type values without verified meanings remain labelled as stored data. Hex/raw export preserve the original payload.");
        output.AppendLine();

        AnimationClip clip;
        try
        {
            clip = AnimationClipReader.Read(bytes);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or OverflowException or ArgumentException)
        {
            output.Append("Partial decode unavailable: ").AppendLine(error.Message);
            return output.ToString();
        }

        output.Append("Embedded name: ").AppendLine(clip.Name);
        if (!clip.Name.Equals(entryName, StringComparison.OrdinalIgnoreCase))
            output.Append("Name note: embedded name differs from the archive entry: ").AppendLine(clip.Name);
        output.Append("header uint32 (meaning unresolved): 0x").AppendLine(clip.UnknownHeaderValue.ToString("X8", CultureInfo.InvariantCulture));
        output.Append("header float32 (meaning unresolved): ").AppendLine(Format(clip.UnknownHeaderFloat));
        output.Append("duration candidate (seconds): ").AppendLine(Format(clip.DurationCandidateSeconds));
        output.Append("bone channel records: ").AppendLine(clip.BoneChannels.Count.ToString(CultureInfo.InvariantCulture));
        output.Append("float table words: ").AppendLine(clip.FloatTableBits.Count.ToString(CultureInfo.InvariantCulture));
        output.Append("compressed stream bits: ").AppendLine(clip.CompressedBitCount.ToString(CultureInfo.InvariantCulture));
        output.Append("animation events: ").AppendLine(clip.Events.Count.ToString(CultureInfo.InvariantCulture));
        output.Append("trailing bytes: ").AppendLine(clip.TrailingByteCount.ToString(CultureInfo.InvariantCulture));
        output.Append("info vector (meaning unresolved): ").AppendLine(Format(clip.InfoVector));
        output.Append("info vector4 (meaning unresolved): ").AppendLine(Format(clip.InfoVector4));
        output.Append("info flags: ").Append(clip.InfoFlag1 ? "1" : "0").Append(", ")
            .Append(clip.InfoFlag2 ? "1" : "0").Append(", ").AppendLine(clip.InfoFlag3 ? "1" : "0");

        AnimationClipChannelData channels;
        try
        {
            channels = AnimationClipChannelDecoder.Decode(clip);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or OverflowException or ArgumentException)
        {
            output.AppendLine();
            output.Append("Channel decode unavailable: ").AppendLine(error.Message);
            AppendEvents(output, clip.Events);
            return output.ToString();
        }

        output.AppendLine();
        output.Append("Decoded channels: ").Append(channels.StaticChannelCount.ToString(CultureInfo.InvariantCulture))
            .Append(" float-table values, ").Append(channels.CompressedChannelCount.ToString(CultureInfo.InvariantCulture))
            .AppendLine(" compressed tracks.");
        output.AppendLine("Channel references (rotation, scale, translation):");
        int shown = Math.Min(clip.BoneChannels.Count, MaximumChannelsShown);
        for (int i = 0; i < shown; i++)
        {
            AnimationBoneChannels refs = clip.BoneChannels[i];
            AnimationBoneChannelValues values = channels.Bones[i];
            output.Append("  bone[").Append(i.ToString(CultureInfo.InvariantCulture)).Append("]");
            output.Append(" rotation ").Append(Describe(values.Rotation));
            output.Append(" | scale ").Append(Describe(values.Scale));
            output.Append(" | translation ").AppendLine(Describe(values.Translation));
            output.Append("      references: ").Append(refs.First.ToString(CultureInfo.InvariantCulture)).Append(", ")
                .Append(refs.Second.ToString(CultureInfo.InvariantCulture)).Append(", ")
                .AppendLine(refs.Third.ToString(CultureInfo.InvariantCulture));
        }
        if (shown < clip.BoneChannels.Count)
            output.Append("  ... ").Append((clip.BoneChannels.Count - shown).ToString(CultureInfo.InvariantCulture)).AppendLine(" more bone channel records omitted from this view.");

        AppendEvents(output, clip.Events);
        return output.ToString();
    }

    private static string Describe(AnimationChannelValue<Vector4> channel)
    {
        if (channel.Storage == AnimationChannelStorage.Absent) return "absent";
        if (channel.Storage == AnimationChannelStorage.FloatTable)
            return "float-table value " + (channel.StaticValue is { } value ? Format(value) : "(missing)");
        if (channel.CompressedTrack is not AnimationQuaternionTrack track)
            return "compressed track (unsupported channel shape)";

        var result = new StringBuilder("compressed track ");
        AppendTrackHeader(result, track);
        result.Append("; keys: ");
        for (int i = 0; i < Math.Min(track.Keys.Count, MaximumKeysShown); i++)
        {
            if (i > 0) result.Append("; ");
            AnimationQuaternionKey key = track.Keys[i];
            result.Append("t=").Append(key.TimeTicks.ToString(CultureInfo.InvariantCulture))
                .Append(" q=").Append(Format(key.Rotation)).Append(" aux=").Append(Format(key.AuxiliaryValue));
        }
        if (track.Keys.Count > MaximumKeysShown) result.Append("; … ").Append(track.Keys.Count - MaximumKeysShown).Append(" more");
        return result.ToString();
    }

    private static string Describe(AnimationChannelValue<Vector3> channel)
    {
        if (channel.Storage == AnimationChannelStorage.Absent) return "absent";
        if (channel.Storage == AnimationChannelStorage.FloatTable)
            return "float-table value " + (channel.StaticValue is { } value ? Format(value) : "(missing)");
        if (channel.CompressedTrack is not AnimationVectorTrack track)
            return "compressed track (unsupported channel shape)";

        var result = new StringBuilder("compressed track ");
        AppendTrackHeader(result, track);
        result.Append(" scale=").Append(Format(track.ComponentScales)).Append(" offset=").Append(Format(track.ComponentOffsets));
        result.Append("; keys: ");
        for (int i = 0; i < Math.Min(track.Keys.Count, MaximumKeysShown); i++)
        {
            if (i > 0) result.Append("; ");
            AnimationVectorKey key = track.Keys[i];
            result.Append("t=").Append(key.TimeTicks.ToString(CultureInfo.InvariantCulture))
                .Append(" v=").Append(Format(key.Value)).Append(" aux=").Append(Format(key.AuxiliaryValue));
        }
        if (track.Keys.Count > MaximumKeysShown) result.Append("; … ").Append(track.Keys.Count - MaximumKeysShown).Append(" more");
        return result.ToString();
    }

    private static void AppendTrackHeader(StringBuilder output, AnimationCompressedTrack track) =>
        output.Append("bit offset=").Append(track.BitOffset.ToString(CultureInfo.InvariantCulture))
            .Append(" keys=").Append(track.KeyCount.ToString(CultureInfo.InvariantCulture))
            .Append(" time-bits=").Append(track.TimeDeltaBitWidth.ToString(CultureInfo.InvariantCulture))
            .Append(" aux-bits=").Append(track.AuxiliaryValueBitWidth.ToString(CultureInfo.InvariantCulture))
            .Append(" component-bits=").Append(track.ComponentBitWidth.ToString(CultureInfo.InvariantCulture))
            .Append(" duration-ticks=").Append(track.TotalTimeTicks.ToString(CultureInfo.InvariantCulture));

    private static void AppendEvents(StringBuilder output, IReadOnlyList<AnimationEvent> events)
    {
        if (events.Count == 0) return;
        output.AppendLine();
        output.AppendLine("Events (resource and type values are stored IDs; meanings unresolved):");
        int shown = Math.Min(events.Count, MaximumEventsShown);
        for (int i = 0; i < shown; i++)
        {
            AnimationEvent item = events[i];
            output.Append("  event[").Append(i.ToString(CultureInfo.InvariantCulture)).Append("] bone=")
                .Append(item.BoneIndex.ToString(CultureInfo.InvariantCulture))
                .Append(" time index=").Append(item.TimeIndex.ToString(CultureInfo.InvariantCulture))
                .Append(" resource=0x").Append(item.ResourceId.ToString("X8", CultureInfo.InvariantCulture))
                .Append(" type=0x").Append(item.Type.ToString("X8", CultureInfo.InvariantCulture)).AppendLine();
            output.AppendLine("      stored 4x4 relative transform:");
            AppendMatrixRow(output, item.RelativeTransform.M11, item.RelativeTransform.M12,
                item.RelativeTransform.M13, item.RelativeTransform.M14);
            AppendMatrixRow(output, item.RelativeTransform.M21, item.RelativeTransform.M22,
                item.RelativeTransform.M23, item.RelativeTransform.M24);
            AppendMatrixRow(output, item.RelativeTransform.M31, item.RelativeTransform.M32,
                item.RelativeTransform.M33, item.RelativeTransform.M34);
            AppendMatrixRow(output, item.RelativeTransform.M41, item.RelativeTransform.M42,
                item.RelativeTransform.M43, item.RelativeTransform.M44);
        }
        if (shown < events.Count)
            output.Append("  ... ").Append((events.Count - shown).ToString(CultureInfo.InvariantCulture)).AppendLine(" more events omitted from this view.");
    }

    private static string Format(Vector3 value) =>
        $"({Format(value.X)}, {Format(value.Y)}, {Format(value.Z)})";

    private static string Format(Vector4 value) =>
        $"({Format(value.X)}, {Format(value.Y)}, {Format(value.Z)}, {Format(value.W)})";

    private static string Format(Quaternion value) =>
        $"({Format(value.X)}, {Format(value.Y)}, {Format(value.Z)}, {Format(value.W)})";

    private static string Format(float value) =>
        float.IsFinite(value) ? value.ToString("G9", CultureInfo.InvariantCulture) : "non-finite";

    private static void AppendMatrixRow(StringBuilder output, float a, float b, float c, float d) =>
        output.Append("          ").Append(Format(a)).Append(", ").Append(Format(b)).Append(", ")
            .Append(Format(c)).Append(", ").AppendLine(Format(d));
}
