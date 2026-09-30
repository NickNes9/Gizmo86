using Gizmo86.Desktop;

namespace Gizmo86.Core.Tests;

public class StartupPathTests
{
    [Fact]
    public void AFolderNamedOnTheCommandLineIsTheStartupPath()
    {
        Assert.Equal(@"D:\Games\Pitfall - TLE", StartupPath.From([@"D:\Games\Pitfall - TLE"]));
    }

    [Fact]
    public void AnAppStartedWithNoArgumentsOpensOnNothing()
    {
        Assert.Null(StartupPath.From([]));
    }

    [Fact]
    public void AvaloniasOwnSwitchesAreNotMistakenForAFolder()
    {
        // Avalonia takes its own switches and Program hands them straight through, so a switch
        // reaching this method is the framework's, not a path - and a path beginning with a
        // hyphen would be a folder whose name starts with one.
        Assert.Null(StartupPath.From(["--renderer-software"]));
    }

    [Fact]
    public void AFolderAfterOneOfAvaloniasSwitchesIsStillFound()
    {
        Assert.Equal(
            @"D:\Games\Pitfall - TLE",
            StartupPath.From(["--renderer-software", @"D:\Games\Pitfall - TLE"]));
    }

    [Fact]
    public void TheFirstNonSwitchArgumentWins()
    {
        Assert.Equal("first", StartupPath.From(["first", "second"]));
    }

    [Fact]
    public void TheSeparatorIsSkippedRatherThanTakenAsAFolder()
    {
        // Avalonia's convention for "--" is "the rest are not for the framework", which is the
        // opposite of what is wanted here, so it is skipped instead of being read as a path.
        Assert.Equal("after", StartupPath.From(["--", "after"]));
    }

    [Fact]
    public void EmptyArgumentsAreSkippedRatherThanEndingTheSearch()
    {
        Assert.Equal("folder", StartupPath.From(["", "folder"]));
    }

    [Fact]
    public void AnEmptyCommandLineOpensOnNothing()
    {
        Assert.Null(StartupPath.From(["", "--", "--renderer-software"]));
    }

    [Fact]
    public void NoArgumentsAtAllIsRejectedRatherThanReturningNothingQuietly()
    {
        // The other cases all pass a real list; a null one is a caller bug and the framework's
        // ArgumentNullException is the right answer, matching the rest of the repository.
        Assert.Throws<ArgumentNullException>(() => StartupPath.From(null!));
    }
}
