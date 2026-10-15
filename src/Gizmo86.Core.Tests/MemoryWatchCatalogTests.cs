using Gizmo86.Core.Memory;

namespace Gizmo86.Core.Tests;

public sealed class MemoryWatchCatalogTests
{
    [Fact]
    public void CheatEngineReaderImportsDirectModuleFieldsAndSkipsPointerChains()
    {
        string path = Path.Combine(Path.GetTempPath(), $"gizmo-memory-table-{Guid.NewGuid():N}.CT");
        File.WriteAllText(path, """
            <?xml version="1.0" encoding="utf-8"?>
            <CheatTable>
              <CheatEntries>
                <CheatEntry>
                  <Description>"Canteen"</Description>
                  <VariableType>4 Bytes</VariableType>
                  <Address>"PITFALL The Lost Expedition.exe"+4EEC68</Address>
                </CheatEntry>
                <CheatEntry>
                  <Description>"Health Value"</Description>
                  <VariableType>4 Bytes</VariableType>
                  <Address>"PITFALL The Lost Expedition.exe"+517034</Address>
                  <Offsets><Offset>638</Offset></Offsets>
                </CheatEntry>
                <CheatEntry>
                  <Description>"No description"</Description>
                  <VariableType>4 Bytes</VariableType>
                  <Address>"PITFALL The Lost Expedition.exe"+1234</Address>
                </CheatEntry>
              </CheatEntries>
            </CheatTable>
            """);

        try
        {
            KnownMemoryTableResult result = CheatEngineTableReader.Read(path);

            KnownMemorySymbol symbol = Assert.Single(result.Symbols);
            Assert.Equal("Canteen", symbol.Name);
            Assert.Equal("PITFALL The Lost Expedition.exe", symbol.ModuleName);
            Assert.Equal(0x4EEC68u, symbol.ModuleRva);
            Assert.Equal(4, symbol.Width);
            Assert.Equal(1, result.SkippedPointerChains);
        }
        finally
        {
            File.Delete(path);
        }
    }
}
