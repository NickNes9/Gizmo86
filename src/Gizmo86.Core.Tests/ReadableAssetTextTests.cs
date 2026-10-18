using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Audio;
using Gizmo86.Core.Models;
using Gizmo86.Core.Particles;

namespace Gizmo86.Core.Tests;

public sealed class ReadableAssetTextTests
{
    [Fact]
    public void ParticleDefinitionShowsMeasuredWordsWithoutInventingFieldNames()
    {
        byte[] bytes = [.. Encoding.ASCII.GetBytes("spark\0"), .. new byte[13]];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(6), 14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(10), 2);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(14), unchecked((uint)BitConverter.SingleToInt32Bits(.5f)));
        bytes[^1] = 1;

        string text = ParticleDefinitionReader.Describe(bytes, "spark");

        Assert.Contains("Embedded name: spark", text);
        Assert.Contains("word[00] +0x00: 0x0000000E", text);
        Assert.Contains("word[02] +0x08: 0x3F000000  | float32 view: 0.5", text);
        Assert.Contains("Trailing byte: 0x01", text);
        Assert.DoesNotContain("field_", text);
    }

    [Fact]
    public void ParticleDefinitionRefusesAnUnmeasuredTailShape()
    {
        string text = ParticleDefinitionReader.Describe("spark\0\x0E"u8, "spark");

        Assert.Contains("Partial decode unavailable", text);
    }

    [GameFact]
    public void EveryInstalledParticleEntryUsesTheMeasuredNameAndWordLayout()
    {
        using FileStream file = GameFixture.Discover().OpenArchiveReadOnly("particle.arc");
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("particle.arc");

        Assert.Equal(650, archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            using Stream payload = reader.OpenEntry(entry);
            byte[] bytes = new byte[entry.Size];
            payload.ReadExactly(bytes);
            string text = ParticleDefinitionReader.Describe(bytes, entry.Name);
            Assert.Contains($"Embedded name: {entry.Name}", text);
            Assert.Contains("Post-name layout:", text);
            Assert.DoesNotContain("Partial decode unavailable", text);
        }
    }

    [GameFact]
    public void EveryInstalledCharacterRigCanBeShownAsReadableBones()
    {
        using FileStream file = GameFixture.Discover().OpenArchiveReadOnly("characte.arc");
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("characte.arc");

        Assert.Equal(268, archive.Entries.Count);
        foreach (ArcEntry entry in archive.Entries)
        {
            using Stream payload = reader.OpenEntry(entry);
            byte[] bytes = new byte[entry.Size];
            payload.ReadExactly(bytes);
            string text = CharacterRigTextReader.Describe(bytes, entry.Name);
            Assert.Contains("Bones (indices and parent/child links", text);
            Assert.DoesNotContain("Partial decode unavailable", text);
        }
    }

    [GameFact]
    public void RepresentativeAnimationClipShowsDecodedChannelText()
    {
        using FileStream file = GameFixture.Discover().OpenArchiveReadOnly("animatio.arc");
        var reader = new ArcArchiveReader(file);
        ArcArchive archive = reader.Read("animatio.arc");
        ArcEntry entry = archive.Entries.Single(item => item.Name == "45_final_harry");
        using Stream payload = reader.OpenEntry(entry);
        byte[] bytes = new byte[entry.Size];
        payload.ReadExactly(bytes);

        string text = AnimationClipTextReader.Describe(bytes, entry.Name);

        Assert.Contains("Decoded channels:", text);
        Assert.Contains("Channel references", text);
        Assert.DoesNotContain("Channel decode unavailable", text);
        Assert.DoesNotContain("Partial decode unavailable", text);
        AnimationClip clip = AnimationClipReader.Read(bytes);
        Assert.Equal(Math.Min(clip.Events.Count, 64),
            text.Split("stored 4x4 relative transform", StringSplitOptions.None).Length - 1);
    }

    [GameFact]
    public void RepresentativeSoundCueAndAudioStreamShowTheirRelationships()
    {
        var fixture = GameFixture.Discover();
        string dataDirectory = Path.Combine(fixture.RequireRoot(), "Game", "data");

        using FileStream cueFile = fixture.OpenArchiveReadOnly("sounds.arc");
        var cueReader = new ArcArchiveReader(cueFile);
        ArcArchive cueArchive = cueReader.Read("sounds.arc");
        ArcEntry cue = cueArchive.Entries.Single(item => item.Name == "02_bodyfallGrassDirt");
        using Stream cuePayload = cueReader.OpenEntry(cue);
        byte[] cueBytes = new byte[cue.Size];
        cuePayload.ReadExactly(cueBytes);
        string cueText = PcAudioDefinitionTextReader.DescribeCue(cueBytes, cue.Name, dataDirectory);
        Assert.Contains("Sample references:", cueText);
        Assert.DoesNotContain("Partial decode unavailable", cueText);

        using FileStream streamFile = fixture.OpenArchiveReadOnly("audiostr.arc");
        var streamReader = new ArcArchiveReader(streamFile);
        ArcArchive streamArchive = streamReader.Read("audiostr.arc");
        ArcEntry audioStream = streamArchive.Entries.Single(item => item.Name == "scene 66 mx");
        using Stream streamPayload = streamReader.OpenEntry(audioStream);
        byte[] streamBytes = new byte[audioStream.Size];
        streamPayload.ReadExactly(streamBytes);
        string streamText = PcAudioDefinitionTextReader.DescribeStream(streamBytes, audioStream.Name,
            audioStream.StoredCrc, dataDirectory);
        Assert.Contains("Stored stream identity: 0x", streamText);
        Assert.Contains("Payload uint32:", streamText);
    }
}
