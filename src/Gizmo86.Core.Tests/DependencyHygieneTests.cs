namespace Gizmo86.Core.Tests;

public sealed class DependencyHygieneTests
{
    // The decode-only StbImageSharp reference was removed from Gizmo86.Core on 2026-09-30, and
    // this fact is what replaced the one that used to guard it. The old fact asserted the
    // reference existed, for a package nothing called, so it protected nothing but itself - and
    // while it stood it carried two claims about the catalog browser that the catalog browser
    // contradicted. Asserting the absence instead is the useful direction: it is a claim about
    // what this repository ships, it is true of every project here rather than of one line of
    // one csproj, and adding a general-purpose raster decoder back has to be a deliberate act
    // that deletes this fact rather than an accident.
    //
    // BCL-only is the standing position and the reason is not merely tidiness. The image formats
    // this repository round-trips are its own: PngWriter writes PNG, and Gizmo86.Core.Images reads
    // and writes the game's 24-bit BMPs and 8-bit greyscale images byte-exactly - which
    // gizmo86 verify proves over all 16,326 files without any imaging package. A codec this
    // project intends to re-encode with has to be its own, so that a round trip proves something
    // about the codec rather than that a general-purpose reader agrees with itself.
    [Fact]
    public void NoProjectReferencesAnImagingPackage()
    {
        string root = RepositoryRoot();
        string[] packages =
        [
            "StbImageSharp", "StbImageWriteSharp", "SixLabors.ImageSharp", "SixLabors", "ImageSharp",
        ];
        var offenders = new List<string>();
        foreach (string project in EnumerateProjects(root))
        {
            string text = File.ReadAllText(project);
            foreach (string package in packages)
            {
                if (text.Contains($"\"{package}\"", StringComparison.OrdinalIgnoreCase))
                    offenders.Add($"{Path.GetRelativePath(root, project)} ({package})");
            }
        }

        Assert.True(offenders.Count == 0,
            "Gizmo86.Core decodes and encodes every image format it round-trips in the BCL, so an " +
            "imaging package is a dependency with no caller. If one is wanted, add the caller in the " +
            "same change and delete this fact with it. Offending references: " + string.Join(", ", offenders));
    }

    // The other half of the same claim, and the half a csproj scan cannot see: a general-purpose
    // decoder can arrive transitively, and a source file can name one without any project
    // declaring it. Scanning the sources is what makes this more than a restatement of the fact
    // above, and the exclusion is the one this file needs - it names the vendors in its own
    // constant, so scanning it would report itself forever.
    [Fact]
    public void NoSourceFileImportsAnImagingPackage()
    {
        string root = RepositoryRoot();
        string[] namespaces = ["StbImageSharp", "StbImageWriteSharp", "SixLabors.ImageSharp", "SixLabors"];
        var offenders = new List<string>();
        foreach (string source in EnumerateSources(root))
        {
            if (string.Equals(Path.GetFileName(source), "DependencyHygieneTests.cs", StringComparison.Ordinal))
                continue;
            string text = File.ReadAllText(source);
            foreach (string name in namespaces)
            {
                if (text.Contains($"using {name}", StringComparison.Ordinal))
                    offenders.Add($"{Path.GetRelativePath(root, source)} ({name})");
            }
        }

        Assert.True(offenders.Count == 0,
            "An image format this repository round-trips is written and read by its own codecs. " +
            "Offending imports: " + string.Join(", ", offenders));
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
