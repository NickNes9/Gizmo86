using System.Runtime.CompilerServices;

namespace Gizmo86.Core.Tests;

public sealed class GameFixture
{
    public const string FixtureRootVariable = "GIZMO86_FIXTURE_ROOT";
    public const string LooseTreeVariable = "GIZMO86_LOOSE_TREE";

    private const string DefaultFixtureRoot = @"D:\Games\Pitfall - TLE";
    private const string DefaultLooseTree = @"C:\Users\Nick\Downloads\Sort\PITFALL\PC";

    private GameFixture(string? root, string? looseTree, string? rootSkipReason, string? looseTreeSkipReason)
    {
        Root = root;
        LooseTree = looseTree;
        RootSkipReason = rootSkipReason;
        LooseTreeSkipReason = looseTreeSkipReason;
    }

    public string? Root { get; }

    public string? LooseTree { get; }

    public string? RootSkipReason { get; }

    public string? LooseTreeSkipReason { get; }

    public string ArchivePath(string name) => Path.Combine(Require(Root, RootSkipReason), "Game", "data", name);

    public Stream OpenArchiveReadOnly(string name) =>
        new FileStream(ArchivePath(name), FileMode.Open, FileAccess.Read, FileShare.Read);

    public static string? FirstSkipReason(params string?[] reasons) =>
        reasons.FirstOrDefault(reason => reason is not null);

    public static GameFixture Discover()
    {
        var rootReasons = new List<string>();
        var looseTreeReasons = new List<string>();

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

        return new GameFixture(
            root,
            looseTree,
            Join(rootReasons),
            Join(looseTreeReasons));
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
