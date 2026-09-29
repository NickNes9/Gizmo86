namespace Gizmo86.Core.Tests;

public sealed class DependencyHygieneTests
{
    // StbImageSharp is Core's one imaging dependency. It is deliberately unused as of this
    // commit: the game's two BMPs are decoded and written back by Gizmo86.Core.Images in BCL,
    // because a codec we intend to re-encode with has to be ours rather than a general-purpose
    // reader's. It is Public Domain / Unlicense, pure managed, and has no dependencies, so
    // carrying it costs nothing, and it stays as the decoder for the next slice's preview
    // provider. Without this guard it looks like dead weight, and an ordinary "remove unused
    // packages" pass would delete it.
    [Fact]
    public void CoreKeepsTheDecodeOnlyStbDependency()
    {
        string root = RepositoryRoot();
        string core = Path.Combine(root, "src", "Gizmo86.Core", "Gizmo86.Core.csproj");
        string tests = Path.Combine(root, "src", "Gizmo86.Core.Tests", "Gizmo86.Core.Tests.csproj");

        Assert.True(File.Exists(core), $"No {core}.");
        Assert.True(
            File.ReadAllText(core).Contains("\"StbImageSharp\""),
            "Gizmo86.Core must keep its StbImageSharp reference: the game image formats are " +
            "encoded in BCL, but a general-purpose decoder is still the right tool for reading " +
            "arbitrary image bytes in the catalog browser. If it is removed deliberately, remove " +
            "this fact in the same change.");
        Assert.True(
            !File.ReadAllText(tests).Contains("\"StbImageSharp\""),
            "The test project must reach StbImageSharp transitively through Gizmo86.Core, not by " +
            "declaring it again. A redundant direct reference is what rots first.");
    }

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

    // The other two facts read source, so they cannot see a package arriving transitively:
    // nothing in this repository would name SixLabors, yet a restored, non-redistributable DLL
    // would still land in the output and ship. This checks what actually got copied, which is
    // the thing that matters for licensing. It also catches a stale DLL left in bin/ by an
    // old restore, which is why a clean may be needed after a deliberate downgrade experiment.
    //
    // The output directories are discovered rather than listed by project name, because the two
    // projects that actually ship an editor are the ones a test run never builds. A hardcoded
    // list plus a skip-when-absent would let this pass green having checked neither of them.
    // Discovering also means a fifth project is covered without editing the guard.
    [Fact]
    public void NoBuildOutputCarriesTheImageSharpAssembly()
    {
        string sourceRoot = Path.Combine(RepositoryRoot(), "src");
        Assert.True(Directory.Exists(sourceRoot), $"No src directory at {sourceRoot}.");

        var outputs = Directory
            .EnumerateDirectories(sourceRoot, "bin", SearchOption.AllDirectories)
            .ToList();

        var found = outputs
            .SelectMany(output => Directory.EnumerateFiles(output, "SixLabors*.dll", SearchOption.AllDirectories))
            .ToList();

        Assert.True(
            found.Count == 0,
            "A Six Labors assembly is in the build output: " +
            string.Join(", ", found.Select(path => Path.GetRelativePath(sourceRoot, path))) +
            ". Delete the stale bin folder (a leftover from an old restore fails this too) and find what pulled it in.");
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Gizmo86.sln")))
            directory = directory.Parent;
        return directory?.FullName
            ?? throw new InvalidOperationException("Could not find Gizmo86.sln above " + AppContext.BaseDirectory);
    }

    // Central Package Management and shared build props can carry a reference without any
    // .csproj naming it, so the root-level ones are scanned alongside the project files. This
    // is deliberately shallow: the four names are looked for at the repository root only, so a
    // Directory.Build.props in a nested or per-project directory, or a packages.lock.json beside
    // a project, is not scanned. The output-level fact below is the backstop for the transitive
    // case; a reference smuggled in through a nested shared-props file is a known gap, and the
    // fix is to widen this walk if one ever appears.
    private static IEnumerable<string> EnumerateProjects(string root)
    {
        foreach (string file in EnumerateFiles(root, "*.csproj")) yield return file;
        foreach (string name in new[] { "Directory.Packages.props", "Directory.Build.props", "Directory.Build.targets", "packages.lock.json" })
        {
            string path = Path.Combine(root, name);
            if (File.Exists(path)) yield return path;
        }
    }

    private static IEnumerable<string> EnumerateSources(string root) =>
        EnumerateFiles(root, "*.cs");

    // bin/obj hold restored copies of the old assets, .git is not a work tree, and the rest
    // are scratch or output directories, so a pruned walk is both correct and fast.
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
