using System.Runtime.CompilerServices;

namespace Gizmo86.Core.Tests;

public sealed class GameFixture
{
    public const string FixtureRootVariable = "GIZMO86_FIXTURE_ROOT";
    public const string LooseTreeVariable = "GIZMO86_LOOSE_TREE";

    private const string DefaultFixtureRoot = @"D:\Games\Pitfall - TLE";
    private const string DefaultLooseTree = @"C:\Users\Nick\Downloads\Sort\PITFALL\PC";

    private GameFixture(string? root, string? looseTree, string? skipReason)
    {
        Root = root;
        LooseTree = looseTree;
        SkipReason = skipReason;
    }

    public string? Root { get; }

    public string? LooseTree { get; }

    public string? SkipReason { get; }

    public string ArchivePath(string name) => Path.Combine(Root!, "Game", "data", name);

    public Stream OpenArchiveReadOnly(string name) =>
        new FileStream(ArchivePath(name), FileMode.Open, FileAccess.Read, FileShare.Read);

    public static GameFixture Discover()
    {
        var reasons = new List<string>();

        var root = ResolveTree(
            Environment.GetEnvironmentVariable(FixtureRootVariable),
            DefaultFixtureRoot,
            FixtureRootVariable,
            "a PC game folder containing Game\\data",
            reasons);

        var looseTree = ResolveTree(
            Environment.GetEnvironmentVariable(LooseTreeVariable),
            DefaultLooseTree,
            LooseTreeVariable,
            "a folder containing extracted textures\\ and fonts\\",
            reasons);

        return new GameFixture(root, looseTree, reasons.Count == 0 ? null : string.Join(" ", reasons));
    }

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
        if (GameFixture.Discover().SkipReason is { } reason)
            Skip = reason;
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
        if (GameFixture.Discover().SkipReason is { } reason)
            Skip = reason;
    }
}
