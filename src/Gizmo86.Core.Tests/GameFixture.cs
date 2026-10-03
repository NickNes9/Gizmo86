using System.Runtime.CompilerServices;

namespace Gizmo86.Core.Tests;

public sealed class GameFixture
{
    public const string FixtureRootVariable = "GIZMO86_FIXTURE_ROOT";
    public const string LooseTreeVariable = "GIZMO86_LOOSE_TREE";
    public const string ResearchTreeVariable = "GIZMO86_RESEARCH_TREE";

    private const string DefaultFixtureRoot = @"D:\Games\Pitfall - TLE";
    private const string DefaultLooseTree = @"C:\Users\Nick\Downloads\Sort\PITFALL\PC";
    private const string DefaultResearchTree = @"C:\Users\Nick\Downloads\Sort\PITFALL\Pitfall PC Research";

    private GameFixture(
        string? root,
        string? looseTree,
        string? researchTree,
        string? rootSkipReason,
        string? looseTreeSkipReason,
        string? researchTreeSkipReason)
    {
        Root = root;
        LooseTree = looseTree;
        ResearchTree = researchTree;
        RootSkipReason = rootSkipReason;
        LooseTreeSkipReason = looseTreeSkipReason;
        ResearchTreeSkipReason = researchTreeSkipReason;
    }

    public string? Root { get; }

    public string? LooseTree { get; }

    public string? ResearchTree { get; }

    public string? RootSkipReason { get; }

    public string? LooseTreeSkipReason { get; }

    public string? ResearchTreeSkipReason { get; }

    public string ArchivePath(string name) => Path.Combine(RequireRoot(), "Game", "data", name);

    /// <summary>
    /// The installed game's root, for tests that read loose files rather than archives. Goes
    /// through the same skip logic as <see cref="ArchivePath"/> so a test using it is skipped for
    /// the same reason when the installation is not where it is expected.
    /// </summary>
    public string RequireRoot() => Require(Root, RootSkipReason);

    public Stream OpenArchiveReadOnly(string name) =>
        new FileStream(ArchivePath(name), FileMode.Open, FileAccess.Read, FileShare.Read);

    public static string? FirstSkipReason(params string?[] reasons) =>
        reasons.FirstOrDefault(reason => reason is not null);

    public static GameFixture Discover()
    {
        var rootReasons = new List<string>();
        var looseTreeReasons = new List<string>();
        var researchTreeReasons = new List<string>();

        // An explicitly configured path is held to the same existence check as a
        // default one: a stale GIZMO86_FIXTURE_ROOT should skip with a clear reason
        // rather than fail deep inside a test with a missing-file exception.
        var root = ResolveTree(
            Environment.GetEnvironmentVariable(FixtureRootVariable),
            DefaultFixtureRoot,
            FixtureRootVariable,
            "a PC game folder containing Game\\data",
            rootReasons);

        var looseTree = ResolveTree(
            Environment.GetEnvironmentVariable(LooseTreeVariable),
            DefaultLooseTree,
            LooseTreeVariable,
            "a folder containing extracted textures\\ and fonts\\",
            looseTreeReasons);

        var researchTree = ResolveTree(
            Environment.GetEnvironmentVariable(ResearchTreeVariable),
            DefaultResearchTree,
            ResearchTreeVariable,
            "a folder containing quickclaw_body.(png|dds) reference artifacts",
            researchTreeReasons);

        return new GameFixture(
            root,
            looseTree,
            researchTree,
            Join(rootReasons),
            Join(looseTreeReasons),
            Join(researchTreeReasons));
    }

    private static string? Join(List<string> reasons) => reasons.Count == 0 ? null : string.Join(" ", reasons);

    private static string Require(string? path, string? skipReason) =>
        path ?? throw new InvalidOperationException(skipReason ?? "The game installation is unavailable.");

    private static string? ResolveTree(
        string? configured,
        string fallback,
        string variable,
        string description,
        List<string> reasons)
    {
        string? candidate = configured;
        if (candidate is null)
        {
            candidate = Directory.Exists(fallback) ? fallback : null;
        }
        else if (!Directory.Exists(candidate))
        {
            reasons.Add($"{variable} points at '{candidate}', which does not exist.");
            return null;
        }

        if (candidate is null)
            reasons.Add($"Set {variable} to {description}.");

        return candidate;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class GameFactAttribute : FactAttribute
{
    public GameFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = GameFixture.Discover().RootSkipReason;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class GameTheoryAttribute : TheoryAttribute
{
    public GameTheoryAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        Skip = GameFixture.Discover().RootSkipReason;
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class LooseTreeFactAttribute : FactAttribute
{
    public LooseTreeFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        var fixture = GameFixture.Discover();
        Skip = GameFixture.FirstSkipReason(fixture.RootSkipReason, fixture.LooseTreeSkipReason);
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class LooseTreeTheoryAttribute : TheoryAttribute
{
    public LooseTreeTheoryAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        var fixture = GameFixture.Discover();
        Skip = GameFixture.FirstSkipReason(fixture.RootSkipReason, fixture.LooseTreeSkipReason);
    }
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class LooseTreeResearchFactAttribute : FactAttribute
{
    public LooseTreeResearchFactAttribute(
        [CallerFilePath] string? sourceFilePath = null,
        [CallerLineNumber] int sourceLineNumber = -1)
        : base(sourceFilePath, sourceLineNumber)
    {
        var fixture = GameFixture.Discover();
        Skip = GameFixture.FirstSkipReason(fixture.RootSkipReason, fixture.LooseTreeSkipReason, fixture.ResearchTreeSkipReason);
    }
}
