using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Core.Tests.ViewModels;

public sealed class DeveloperToolsEventLogTests
{
    [Fact]
    public void NewestEventsAppearFirstAndHistoryIsBounded()
    {
        var log = new DeveloperToolsEventLog();
        DateTimeOffset start = DateTimeOffset.Parse("2026-10-22T10:00:00Z");

        for (int i = 1; i <= DeveloperToolsEventLog.Capacity + 3; i++)
            log.Add("Test", $"Event {i}", start.AddSeconds(i));

        Assert.Equal(DeveloperToolsEventLog.Capacity, log.Entries.Count);
        Assert.Equal("Event 27", log.Entries[0].Message);
        Assert.Equal("Event 4", log.Entries[^1].Message);
        Assert.Equal(start.AddSeconds(27), log.Entries[0].Timestamp);
    }
}