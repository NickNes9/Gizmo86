using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Core.Tests.ViewModels;

public sealed class SpeedrunCsvExporterTests
{
    [Fact]
    public void ExportsRunVisitsAndLevelRecordsWithInvariantMillisecondsAndCsvEscaping()
    {
        SpeedrunLevelSplit[] visits =
        [
            new(1, 0x11223344, "Jungle, \"Outer\"", TimeSpan.FromMilliseconds(12_345).Ticks, 60),
            new(2, 0xAABBCCDD, "Crash Site", TimeSpan.FromMilliseconds(12_000).Ticks)
        ];
        SpeedrunLevelSummary[] summaries =
        [
            new(0x11223344, "Jungle, \"Outer\"", TimeSpan.FromMilliseconds(10_000).Ticks,
                TimeSpan.FromMilliseconds(12_345).Ticks, "Latest"),
            new(0xAABBCCDD, "Crash Site", null, TimeSpan.FromMilliseconds(12_000).Ticks, "Current")
        ];

        string csv = SpeedrunCsvExporter.Build(TimeSpan.FromSeconds(30).Ticks, visits, summaries);
        string[] rows = csv.TrimEnd('\r', '\n').Split("\r\n");

        Assert.Equal("record_type,visit,level_name,level_crc,elapsed,elapsed_ms,frames,personal_best,personal_best_ms,personal_best_frames,latest,latest_ms,latest_frames,state,total_frames", rows[0]);
        Assert.Equal("run,,,,00:00:30:000,30000,,,,,,,,Global,", rows[1]);
        Assert.Equal("visit,001,\"Jungle, \"\"Outer\"\"\",0x11223344,00:00:12:345,12345,60,,,,,,,Saved,", rows[2]);
        Assert.Equal("visit,002,Crash Site,0xAABBCCDD,00:00:12:000,12000,,,,,,,,Saved,", rows[3]);
        Assert.Equal("summary,,Crash Site,0xAABBCCDD,,,,,,,00:00:12:000,12000,,Current,", rows[4]);
        Assert.Equal("summary,,\"Jungle, \"\"Outer\"\"\",0x11223344,,,,00:00:10:000,10000,,00:00:12:345,12345,,Latest,", rows[5]);
    }

    [Fact]
    public void ExportsEmptyRunAsHeaderAndGlobalTimerOnly()
    {
        string csv = SpeedrunCsvExporter.Build(0, [], []);
        string[] rows = csv.TrimEnd('\r', '\n').Split("\r\n");

        Assert.Equal(2, rows.Length);
        Assert.Equal("run,,,,00:00:00:000,0,,,,,,,,Global,", rows[1]);
    }
}
