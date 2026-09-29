namespace Gizmo86.Core.Tests;

public sealed class DependencyHygieneTests
{
    // Six Labors ImageSharp is under a Six Labors Split License, not MIT, and v3 is not
    // redistributable at all; the whole reason this slice exists is to keep that dependency
    // out of a project that reads the game's own bytes. A guard test is the only thing that
    // keeps a convenient `using SixLabors...` from being added back months from now.
    [Fact]
    public void NoProjectReferencesSixLabors()
    {
        string root = RepositoryRoot();
        var offenders = new List<string>();
        foreach (string project in EnumerateProjects(root))
            if (File.ReadAllText(project).Contains("SixLabors", StringComparison.OrdinalIgnoreCase))
                offenders.Add(Path.GetRelativePath(root, project));

        Assert.True(offenders.Count == 0, "Six Labors may not come back. Offending projects: " + string.Join(", ", offenders));
    }

    [Fact]
    public void NoSourceFileImportsSixLabors()
    {
        string root = RepositoryRoot();
        var offenders = new List<string>();
        foreach (string source in EnumerateSources(root))
        {
            // This file names the vendor in its own method names, so scanning it would
            // report itself forever. The csproj guard above covers the package reference;
            // this one is about imports.
            if (string.Equals(Path.GetFileName(source), "DependencyHygieneTests.cs", StringComparison.Ordinal))
                continue;
            if (File.ReadAllText(source).Contains("SixLabors", StringComparison.OrdinalIgnoreCase))
                offenders.Add(Path.GetRelativePath(root, source));
        }

        Assert.True(offenders.Count == 0, "Six Labors may not come back. Offending files: " + string.Join(", ", offenders));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gizmo86.sln")))
            directory = directory.Parent;
        return directory?.FullName
            ?? throw new InvalidOperationException("Could not find Gizmo86.sln above " + AppContext.BaseDirectory);
    }

    // bin/obj hold restored copies of the old assets, .git is not a work tree, and the rest
    // are scratch or output directories, so a pruned walk is both correct and fast.
    private static IEnumerable<string> EnumerateProjects(string root) =>
        EnumerateFiles(root, "*.csproj");

    private static IEnumerable<string> EnumerateSources(string root) =>
        EnumerateFiles(root, "*.cs");

    private static IEnumerable<string> EnumerateFiles(string root, string pattern)
    {
        string[] skipped = { "bin", "obj", ".git", ".superpowers", "artifacts", "TestResults", "docs" };
        var pending = new Stack<string>();
        pending.Push(root);
        while (pending.Count > 0)
        {
            string current = pending.Pop();
            foreach (string file in Directory.EnumerateFiles(current, pattern))
                yield return file;
            foreach (string child in Directory.EnumerateDirectories(current))
            {
                if (!skipped.Contains(Path.GetFileName(child), StringComparer.Ordinal))
                    pending.Push(child);
            }
        }
    }
}
