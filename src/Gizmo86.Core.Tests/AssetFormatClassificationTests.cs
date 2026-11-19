using System.Buffers.Binary;
using System.Text;
using Gizmo86.Core.Assets;

namespace Gizmo86.Core.Tests;

// The archive categories do not name file types: sounds.arc holds cue definitions rather than
// waveforms, and datasets.arc holds compound bundles. Only 33 of 16,322 entry names contain a
// dot, so the only way to label an entry is from its leading bytes. These tests pin the
// signatures measured against the real archives; see docs/formats/assets.md.
public class AssetFormatClassificationTests
{
    private static byte[] Lead(params (string Text, byte[] Bytes)[] parts)
    {
        var result = new List<byte>();
        foreach ((string text, byte[] bytes) in parts)
        {
            if (text.Length > 0) result.AddRange(Encoding.Latin1.GetBytes(text));
            result.AddRange(bytes);
        }
        return result.ToArray();
    }

    private static byte[] U32(uint value)
    {
        var buffer = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(buffer, value);
        return buffer;
    }

    [Fact]
    public void RecognisesTheSonyVagAudioHeader()
    {
        // PS2 and GameCube samples.arc: 2,084 entries lead with "VAGp".
        byte[] lead = Lead(("VAGp", [0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00]));

        AssetFormat format = AssetFormatDetector.Detect(lead);

        Assert.Equal(AssetKind.Audio, format.Kind);
        Assert.Equal("Sony VAG audio", format.Name);
    }

    [Fact]
    public void RecognisesAWavHeaderAndReadsItsParameters()
    {
        // The 2,061 reference WAVs: 91.5% are 16 kHz mono 16-bit.
        var bytes = new byte[48];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 108);
        "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), 1);      // PCM
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), 1);      // mono
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), 16_000); // rate
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34), 16);     // bits

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Audio, format.Kind);
        Assert.Equal("RIFF/WAVE audio", format.Name);
        Assert.Contains("16000", format.Detail);
        Assert.Contains("mono", format.Detail);
    }

    [Fact]
    public void RecognisesAModelByItsNameFieldAtOffsetSix()
    {
        // All 1,797 models.arc entries begin with six zero bytes and an internal name.
        byte[] lead = Lead(("", [0, 0, 0, 0, 0, 0]), ("Quickclaw\0", []));

        AssetFormat format = AssetFormatDetector.Detect(lead);

        Assert.Equal(AssetKind.Model, format.Kind);
        Assert.Equal("Model mesh", format.Name);
        Assert.Equal("Quickclaw", format.Detail);
    }

    [Fact]
    public void RecognisesAGeometryChunk()
    {
        // Level and model mesh data: 01 00 00 00, a terminator, then a plausible vertex count.
        byte[] lead = Lead(("", [0x01, 0x00, 0x00, 0x00, 0x00, 0x90, 0x01, 0x00, 0x00]));

        AssetFormat format = AssetFormatDetector.Detect(lead);

        Assert.Equal(AssetKind.Geometry, format.Kind);
        Assert.Contains("400", format.Detail);
    }

    [Fact]
    public void RecognisesASmallIntegerTypeTagAsAScript()
    {
        // quickdat.arc is 72 of 72, scripts.arc 3,453 of 3,584, audiostr.arc 64 of 68.
        AssetFormat format = AssetFormatDetector.Detect(U32(24));

        Assert.Equal(AssetKind.Script, format.Kind);
        Assert.Contains("24", format.Detail);
    }

    [Fact]
    public void TreatsALargeLeadingIntegerAsUnknownRatherThanAScript()
    {
        // The tag is a small enum in practice; refusing 0x7FFFFFFF keeps an offset-looking value
        // from being reported as a script.
        Assert.Equal(AssetKind.Unknown, AssetFormatDetector.Detect(U32(0x7FFF_FFFF)).Kind);
    }

    [Fact]
    public void RecognisesAPayloadThatLeadsWithItsOwnName()
    {
        // 9,686 entries across shaders, animatio, particle and characte do this.
        byte[] lead = Encoding.Latin1.GetBytes("jungle_rt_temple_bricks_05\0");

        AssetFormat format = AssetFormatDetector.Detect(lead, "jungle_rt_temple_bricks_05");

        Assert.Equal(AssetKind.Script, format.Kind);
        Assert.Contains("name", format.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void DoesNotCallAPayloadANameEchoWhenItLeadsWithSomethingElse()
    {
        byte[] lead = Encoding.Latin1.GetBytes("something else entirely\0");

        Assert.Equal(AssetKind.Unknown, AssetFormatDetector.Detect(lead, "jungle_rt_temple_bricks_05").Kind);
    }

    [Fact]
    public void PrefersASpecificSignatureOverTheNameEcho()
    {
        // A texture whose internal name happens to start with its entry name is still a texture.
        byte[] lead = Encoding.Latin1.GetBytes("TXFLquickclaw_body\0");

        AssetFormat format = AssetFormatDetector.Detect(lead, "quickclaw_body");

        Assert.Equal(AssetKind.Texture, format.Kind);
    }

    [Fact]
    public void AnEmptyProbeIsUnknownRatherThanAnError()
    {
        AssetFormat format = AssetFormatDetector.Detect([]);

        Assert.Equal(AssetKind.Unknown, format.Kind);
        Assert.NotNull(format.Name);
    }

    [Fact]
    public void AProbeOfOnlyThreeBytesIsClassifiedWithoutThrowing()
    {
        Assert.Equal(AssetKind.Unknown, AssetFormatDetector.Detect([0x01, 0x02, 0x03]).Kind);
    }

    [Fact]
    public void AModelNameFieldIsOnlyAcceptedWhenItIsPrintableAscii()
    {
        // A control byte in that field means the six-zero-bytes shape was a coincidence.
        byte[] lead = Lead(("", [0, 0, 0, 0, 0, 0]), ("Ba\x1bn", []));

        Assert.Equal(AssetKind.Unknown, AssetFormatDetector.Detect(lead).Kind);
    }

    [Fact]
    public void AnEmptyNameFieldIsNotAModel()
    {
        byte[] lead = Lead(("", [0, 0, 0, 0, 0, 0, 0x00]), ("\0", []));

        Assert.Equal(AssetKind.Unknown, AssetFormatDetector.Detect(lead).Kind);
    }

    [Fact]
    public void RecognisesASoundCueRatherThanAModel()
    {
        // sounds.arc entries also open with six zero bytes and a name, so the shape alone would
        // call all 1,813 of them models. What separates them is what follows the name: a model
        // continues with a scale float and a bone matrix, while a cue repeats its own name in
        // lower case.
        byte[] lead = Lead(("", [0, 0, 0, 0, 0, 0]), ("scene10leechline2\0", []), ("scene10leechline2\0", []));

        AssetFormat format = AssetFormatDetector.Detect(lead);

        Assert.Equal(AssetKind.Script, format.Kind);
        Assert.Contains("cue", format.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RecognisesACompoundAssetBundle()
    {
        // datasets.arc: nine zero bytes, a section count at offset 9, then a named bundle at 13.
        var bytes = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(9), 11);
        Encoding.ASCII.GetBytes("a01\0").CopyTo(bytes.AsSpan(13));

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Data, format.Kind);
        Assert.Contains("bundle", format.Name, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("11", format.Detail);
    }

    [Fact]
    public void AnImplausibleBundleCountIsNotReportedAsABundle()
    {
        var bytes = new byte[24];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(9), 0xFFFF_FFFF);
        Encoding.ASCII.GetBytes("a01\0").CopyTo(bytes.AsSpan(13));

        Assert.Equal(AssetKind.Unknown, AssetFormatDetector.Detect(bytes).Kind);
    }

    [Fact]
    public void RecognisesNamedBundlesWithNoSections()
    {
        var bytes = new byte[32];
        Encoding.ASCII.GetBytes("JournalEntry\0").CopyTo(bytes.AsSpan(13));

        AssetFormat format = AssetFormatDetector.Detect(bytes);

        Assert.Equal(AssetKind.Data, format.Kind);
        Assert.Contains("0", format.Detail);
    }

    [Fact]
    public void AModelWhoseNameFieldIsFollowedByBinaryDataIsStillAModel()
    {
        // The real quickclaw: after "Quickclaw\0" comes a scale float of 1.0, then a bone matrix.
        byte[] lead = Lead(("", [0, 0, 0, 0, 0, 0]), ("Quickclaw\0", []), ("", [0x00, 0x00, 0x80, 0x3F, 0x01, 0x00, 0x00, 0x00]));

        AssetFormat format = AssetFormatDetector.Detect(lead);

        Assert.Equal(AssetKind.Model, format.Kind);
    }

    [Fact]
    public void StillRecognisesTheGameCubeTextureMagic()
    {
        AssetFormat format = AssetFormatDetector.Detect(Encoding.Latin1.GetBytes("LFXT"));

        Assert.Equal(AssetKind.Texture, format.Kind);
    }
}
