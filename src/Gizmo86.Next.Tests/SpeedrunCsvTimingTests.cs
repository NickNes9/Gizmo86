using Gizmo86.Desktop.ViewModels;
using Xunit;

public sealed class SpeedrunCsvTimingTests
{
    [Theory]
    [InlineData("level,elapsed_ms\nA,62345", 62345)]
    [InlineData("level,segment_time\nA,1:02", 62000)]
    [InlineData("level;segment_time\nA;1:02,345", 62345)]
    [InlineData("level,segment_time\nA,1:02:03.456", 3723456)]
    public void SegmentDuration(string csv, long ms) =>
        Assert.Equal(ms * TimeSpan.TicksPerMillisecond,
            Assert.Single(SpeedrunComparisonCsvImporter.Parse(csv)).ElapsedTicks);

    [Fact]
    public void CumulativeSplitDurationsCannotGoBackwards()
    {
        var splits = SpeedrunComparisonCsvImporter.Parse("level,split_time\nA,0:59\nB,1:02");
        Assert.Equal(TimeSpan.FromSeconds(3).Ticks, splits[1].ElapsedTicks);
        Assert.Throws<InvalidDataException>(() =>
            SpeedrunComparisonCsvImporter.Parse("level,split_time\nA,1:02\nB,0:59"));
    }
}

public sealed class OrderedSpeedrunCsvTimingTests
{
    const string Header = "record_type,visit,level_name,level_crc,elapsed_ms,state,personal_best_ms\n";

    [Fact]
    public void RepeatedVisitsRetainTheirOwnTimeUntilDetour()
    {
        string csv = Header + "visit,001,A,0x1,6000,Saved,\nvisit,002,B,0x2,5000,Saved,\n" +
            "visit,003,A,0x1,4000,Saved,\nvisit,004,C,0x3,10,Current visit,\nsummary,,A,0x1,,,3000";
        var route = SpeedrunComparisonCsvImporter.ParseRoute(csv);
        Assert.Equal(new long[] { 6000, 5000, 4000 }, route.Select(r => r.ElapsedTicks / 10000));
        Assert.Equal(3000, Assert.Single(SpeedrunComparisonCsvImporter.Parse(csv)).ElapsedTicks / 10000);
        Assert.Equal(3, SpeedrunComparisonCsvImporter.MatchingPrefix(route, [(1,"A"),(2,"B"),(1,"A")]));
        Assert.Equal(1, SpeedrunComparisonCsvImporter.MatchingPrefix(route, [(1,"A"),(3,"B"),(1,"A")]));
    }

    [Theory]
    [InlineData("visit,002,A,0x1,4000,Saved,")]
    [InlineData("visit,001,A,0xZZ,4000,Saved,")]
    [InlineData("visit,001,A,0x1,-1,Saved,")]
    [InlineData("visit,001,A,0x1,500,Current visit,\nvisit,002,B,0x2,400,Saved,")]
    public void InvalidVisitStopsImport(string row) =>
        Assert.Throws<InvalidDataException>(() => SpeedrunComparisonCsvImporter.ParseRoute(Header + row));

    [Fact]
    public void SummaryOnlyIsNotAnOrderedRoute() =>
        Assert.Empty(SpeedrunComparisonCsvImporter.ParseRoute(Header + "summary,,A,0x1,,,1000"));
}

public sealed class ActiveSpeedrunCsvTimingTests
{
    const string Csv = "record_type,visit,level_name,level_crc,elapsed_ms,state,latest_ms,personal_best_ms\n" +
        "visit,001,A,0x1,200,Current visit,,\nsummary,,A,0x1,,Current,200,";

    [Fact]
    public void ActiveClockCannotBecomeItsOwnBenchmark()
    {
        Assert.Empty(SpeedrunComparisonCsvImporter.ParseRoute(Csv));
        Assert.Throws<InvalidDataException>(() => SpeedrunComparisonCsvImporter.Parse(Csv));
        Assert.Equal(8000, Assert.Single(SpeedrunComparisonCsvImporter.Parse(Csv + "8000")).ElapsedTicks / 10000);
    }
}
