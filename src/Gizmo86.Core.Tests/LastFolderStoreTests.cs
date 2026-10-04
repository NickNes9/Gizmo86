using Gizmo86.Core.Catalog;

namespace Gizmo86.Core.Tests;

// Every failure here is silent on purpose: the store is a convenience, and a corrupt preferences
// file must not stop the app opening. Each test uses a temp path so none of them touch a real
// profile or the installed game.
public class LastFolderStoreTests
{
    private static string TempFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "gizmo86-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }

    [Fact]
    public void RemembersAFolder()
    {
        string file = TempFile();
        string folder = Path.Combine(Path.GetTempPath(), "gizmo86-fake-install");
        Directory.CreateDirectory(folder);

        LastFolderStore.Save(folder, file);

        Assert.Equal(folder, LastFolderStore.Load(file));
    }

    [Fact]
    public void ReturnsNothingWhenThereIsNoFileYet()
    {
        Assert.Null(LastFolderStore.Load(TempFile()));
    }

    [Fact]
    public void ReturnsNothingForAnEmptyFile()
    {
        string file = TempFile();
        File.WriteAllText(file, "   ");

        Assert.Null(LastFolderStore.Load(file));
    }

    [Fact]
    public void DoesNotRememberAFolderThatNoLongerExists()
    {
        string file = TempFile();
        string missing = Path.Combine(Path.GetTempPath(), "gizmo86-not-installed-" + Guid.NewGuid().ToString("N"));

        LastFolderStore.Save(missing, file);

        // Otherwise a deleted install is remembered into a startup that cannot open it.
        Assert.Null(LastFolderStore.Load(file));
    }

    [Fact]
    public void TheDefaultPathIsUnderLocalApplicationDataNotBesideTheExe()
    {
        // The payload folder is republished in place, so a file written beside it would be deleted
        // by the next publish.
        Assert.Contains("Gizmo86", LastFolderStore.DefaultFilePath, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(LastFolderStore.FileName, LastFolderStore.DefaultFilePath, StringComparison.Ordinal);
    }
}