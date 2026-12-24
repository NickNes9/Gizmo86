using Gizmo86.Core.Mods;
using Gizmo86.Core.Archives;
using static Gizmo86.Core.Tests.ArcBytes;

namespace Gizmo86.Core.Tests;

public sealed class ArcModSessionTests
{
    [Fact]
    public void HarryOrderAndRecovery()
    {
        string? fixtures = Environment.GetEnvironmentVariable("GIZMO_HARRY_MOD_FIXTURE");
        if (fixtures == null) Assert.Skip("Set GIZMO_HARRY_MOD_FIXTURE to generated Harry samples.");
        string path = Directory.CreateTempSubdirectory("harry-arc-").FullName;
        try
        {
            string arc = Path.Combine(path,"models.arc");
            string Sample(string file) => Path.Combine(fixtures,file);
            var data = File.ReadAllBytes(Sample("base.raw"));
            byte[] pristine = Concat(U32((uint)data.Length+4), data, U32(1), U32(123), U32(4),
                U32((uint)data.Length), AsciiZ("harrymodel"), I64(777));
            File.WriteAllBytes(arc,pristine);
            string datasets = Path.Combine(path, "datasets.arc");
            // A key match can refer to an independent variant. Only identical
            // model bytes are eligible for implicit propagation.
            byte[] variant = data.ToArray();
            variant[^1] ^= 1;
            byte[] Bundle(string name, byte[] bytes) => Concat(new byte[9], U32(1), AsciiZ(name),
                AsciiZ("Models"), U32(1), U32(123), U32((uint)bytes.Length), U32(0), bytes);
            byte[] firstBundle = Bundle("same", data);
            byte[] otherBundle = Bundle("different", variant);
            byte[] pristineDatasets = Concat(U32((uint)(4 + firstBundle.Length + otherBundle.Length)),
                firstBundle, otherBundle, U32(2),
                U32(345), U32(4), U32((uint)firstBundle.Length), AsciiZ("same"), I64(0),
                U32(678), U32((uint)(4 + firstBundle.Length)), U32((uint)otherBundle.Length), AsciiZ("different"), I64(0));
            File.WriteAllBytes(datasets, pristineDatasets);

            void VerifyEmbedded(string expectedName)
            {
                byte[] merged = ArcEntryEditor.Read(datasets, "same");
                var section = Assert.Single(PcDatasetFirstSectionReader.ReadSupportedSections(merged));
                var item = Assert.Single(section.Items);
                Assert.Equal(File.ReadAllBytes(Sample(expectedName)), merged.AsSpan(item.PayloadOffset, item.PayloadLength).ToArray());
                Assert.Equal(otherBundle, ArcEntryEditor.Read(datasets, "different"));
            }
            string wide = Sample("wide.croc"), thin = Sample("skinny.croc");
            ArcModSession.Prepare(path,[wide,thin]);
            Assert.Equal(File.ReadAllBytes(Sample("wide-first.raw")),ArcEntryEditor.Read(arc,"harrymodel"));
            VerifyEmbedded("wide-first.raw");
            ArcModSession.Recover(path);
            Assert.Equal(pristine,File.ReadAllBytes(arc));
            Assert.Equal(pristineDatasets, File.ReadAllBytes(datasets));
            ArcModSession.Prepare(path,[thin,wide]);
            Assert.Equal(File.ReadAllBytes(Sample("skinny-first.raw")),ArcEntryEditor.Read(arc,"harrymodel"));
            VerifyEmbedded("skinny-first.raw");
            File.WriteAllBytes(arc,[1,2,3]);
            Assert.Throws<IOException>(()=>ArcModSession.Recover(path));
            Assert.Equal(new byte[]{1,2,3},File.ReadAllBytes(arc));
            Assert.Equal(pristine, File.ReadAllBytes(arc+".gizmo-original"));
            Assert.Equal(pristineDatasets, File.ReadAllBytes(datasets));
        }
        finally { Directory.Delete(path,true); }
    }
}
