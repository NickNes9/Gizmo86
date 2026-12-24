using Gizmo86.Core.Mods;

namespace Gizmo86.Core.Tests;

public sealed class PortalModPackageTests
{
    [Fact]
    public void RoundTripUsesDataOnlyAndRequiresObservedCrossing()
    {
        string folder = Directory.CreateTempSubdirectory("portal-mod").FullName;
        try
        {
            string path = Path.Combine(folder,"test-portal.croc");
            var definition = new LevelPortalDefinition(1, 2, 6, 10, 20, 30, 3);
            PortalModPackage.Create(path, definition);
            Assert.True(PortalModPackage.IsPortal(CrocModPackage.ReadManifest(path)));
            Assert.Equal(definition, PortalModPackage.Read(path));
            var trigger = PortalModPackage.Read(path).MakeTrigger();
            Guid session = Guid.NewGuid();
            Assert.False(trigger.Observe(new(session,1,1,false,false,10,20,30)));
            Assert.False(trigger.Observe(new(session,1,1,false,false,15,20,30)));
            Assert.True(trigger.Observe(new(session,1,1,false,false,10,20,30)));
            Assert.False(trigger.Observe(new(session,1,1,false,false,10,20,30)));
            Assert.Throws<InvalidDataException>(() => PortalModPackage.Create(Path.Combine(folder,"invalid.croc"),
                definition with { Radius = 500 }));
        }
        finally { Directory.Delete(folder, true); }
    }
}
