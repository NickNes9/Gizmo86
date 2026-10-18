using System.Buffers.Binary;
using System.Globalization;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Audio;

/// <summary>Readable views of PC sound-cue definitions and audio-stream reference records.</summary>
public static class PcAudioDefinitionTextReader
{
    private const int MaximumPayloadLength = 1024 * 1024;

    public static AssetInspection InspectCue(Stream source, string entryName, string dataDirectory,
        CancellationToken cancellationToken = default)
    {
        byte[] bytes = AssetTextPayload.Read(source, MaximumPayloadLength, "Sound cue", cancellationToken);
        return AssetTextPayload.WithText(bytes, DescribeCue(bytes, entryName, dataDirectory, cancellationToken), cancellationToken);
    }

    public static AssetInspection InspectStream(Stream source, string entryName, uint storedIdentity,
        string dataDirectory, CancellationToken cancellationToken = default)
    {
        byte[] bytes = AssetTextPayload.Read(source, MaximumPayloadLength, "Audio stream reference", cancellationToken);
        return AssetTextPayload.WithText(bytes, DescribeStream(bytes, entryName, storedIdentity, dataDirectory), cancellationToken);
    }

    public static string DescribeCue(ReadOnlySpan<byte> bytes, string entryName, string dataDirectory,
        CancellationToken cancellationToken = default)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall PC sound cue · structured reference view");
        output.Append("Archive entry: ").AppendLine(entryName);
        output.AppendLine("Sample IDs are resolved through samples.arc StoredCrc. The fixed cue parameters and per-reference data other than the sample ID remain uninterpreted; the original is available in Hex/raw export.");
        output.AppendLine();

        try
        {
            if (bytes.Length < 8 || !bytes[..6].SequenceEqual(new byte[6]))
                throw new InvalidDataException("Expected the six-byte zero cue prefix.");
            int firstEnd = bytes[6..].IndexOf((byte)0);
            if (firstEnd < 1) throw new InvalidDataException("Missing embedded cue name.");
            string name = ReadAscii(bytes.Slice(6, firstEnd), "cue name");
            int echoStart = 7 + firstEnd;
            if (echoStart >= bytes.Length) throw new InvalidDataException("Missing cue-name echo.");
            int echoLength = bytes[echoStart..].IndexOf((byte)0);
            if (echoLength != firstEnd || !bytes.Slice(6, firstEnd).SequenceEqual(bytes.Slice(echoStart, echoLength)))
                throw new InvalidDataException("Cue name echo does not match the embedded name.");

            int body = echoStart + echoLength + 1;
            int tailLength = bytes.Length - body;
            if (tailLength < 85 || (tailLength - 85) % 24 != 0)
                throw new InvalidDataException($"Unsupported cue-reference tail length {tailLength}.");
            int referenceCount = 1 + (tailLength - 85) / 24;

            output.Append("Embedded name: ").AppendLine(name);
            if (!name.Equals(entryName, StringComparison.OrdinalIgnoreCase))
                output.Append("Name note: embedded name differs from the archive entry: ").AppendLine(name);
            output.Append("Sample references: ").AppendLine(referenceCount.ToString(CultureInfo.InvariantCulture));
            output.AppendLine("Opaque cue data: 64-byte fixed block, 20 bytes per reference, and a 17-byte trailing block.");

            PcAudioResources? resources = PcAudioResources.Find(dataDirectory);
            for (int i = 0; i < referenceCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                uint id = BinaryPrimitives.ReadUInt32LittleEndian(bytes.Slice(body + 64 + i * 24, sizeof(uint)));
                PcAudioResource? sample = resources?.Sample(id);
                output.Append("  [").Append(i.ToString(CultureInfo.InvariantCulture)).Append("] 0x")
                    .Append(id.ToString("X8", CultureInfo.InvariantCulture));
                if (sample is null)
                    output.AppendLine("  (unresolved sample ID)");
                else
                    output.Append("  → ").AppendLine(sample.Name);
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            output.Append("Partial decode unavailable: ").AppendLine(error.Message);
        }

        return output.ToString();
    }

    public static string DescribeStream(ReadOnlySpan<byte> bytes, string entryName, uint storedIdentity,
        string dataDirectory)
    {
        var output = new StringBuilder();
        output.AppendLine("Pitfall PC audio-stream reference · structured view");
        output.Append("Archive entry: ").AppendLine(entryName);
        output.AppendLine("The StoredCrc identity links this record to a Dee stream. Its four-byte payload is metadata, not audio samples; the word's meaning is not established.");
        output.AppendLine();
        output.Append("Stored stream identity: 0x").AppendLine(storedIdentity.ToString("X8", CultureInfo.InvariantCulture));

        PcAudioResource? resource = PcAudioResources.Find(dataDirectory)?.Stream(storedIdentity);
        if (resource is not null)
            output.Append("Linked Dee resource: ").Append(resource.Name).Append(" (0x")
                .Append(storedIdentity.ToString("X8", CultureInfo.InvariantCulture)).AppendLine(").");
        else
            output.AppendLine("Linked Dee resource: unresolved in the local audio-stream index.");

        if (bytes.Length != sizeof(uint))
        {
            output.Append("Partial decode unavailable: expected 4 metadata bytes, received ")
                .Append(bytes.Length.ToString(CultureInfo.InvariantCulture)).AppendLine(".");
            return output.ToString();
        }

        uint word = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
        output.Append("Payload uint32: ").Append(word.ToString(CultureInfo.InvariantCulture))
            .Append(" (0x").Append(word.ToString("X8", CultureInfo.InvariantCulture)).AppendLine(").");
        return output.ToString();
    }

    private static string ReadAscii(ReadOnlySpan<byte> bytes, string label)
    {
        if (bytes.ContainsAnyExceptInRange((byte)0x20, (byte)0x7E))
            throw new InvalidDataException($"The {label} contains non-printable or non-ASCII bytes.");
        return Encoding.ASCII.GetString(bytes);
    }
}
