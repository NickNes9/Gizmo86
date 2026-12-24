using System.Numerics;
using Gizmo86.Core.Gameplay;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AnimatedGhostFileWorkflowTests
{
    const string Fingerprint = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";
    static readonly AnimatedGhostRig Harry = new(1, 11, 21, 1);
    static readonly AnimatedGhostRig Nicole = new(2, 12, 22, 1);

    [Fact]
    public void UserFileOpenEditExportDoesNotChangeSources()
    {
        using var fixture = new TemporaryFolder();
        string originalPath = fixture.File("base.gzg");
        string retakePath = fixture.File("retake.gzg");
        string resultPath = fixture.File("edited.gzg");
        AnimatedGhostFileWorkflow.ExportNew(originalPath, new(Fingerprint, false,
            [Visit(0xAA, 1, 0, TimeSpan.TicksPerSecond, Harry, 1),
             Visit(0xBB, 2, TimeSpan.TicksPerSecond, TimeSpan.TicksPerSecond, Nicole, 2)]));
        AnimatedGhostFileWorkflow.ExportNew(retakePath, new(Fingerprint, false,
            [Visit(0xBB, 3, 0, 2 * TimeSpan.TicksPerSecond, Nicole, 30)]));
        byte[] originalBytes = File.ReadAllBytes(originalPath);
        byte[] retakeBytes = File.ReadAllBytes(retakePath);

        var timeline = AnimatedGhostFileWorkflow.Open(originalPath);
        var retake = AnimatedGhostFileWorkflow.Open(retakePath);
        var edited = timeline.ReplaceVisit(2, retake, 3);
        Assert.True(edited.Run.IsPracticeCopy);
        Assert.Equal(2, edited.Run.Visits.Length);
        Assert.False(edited.TryPreview(1, 0, out _)); // Still before the first captured pose.
        Assert.True(edited.TryPreview(1, TimeSpan.TicksPerSecond, out var pose));
        Assert.Equal(Nicole, pose.Rig);
        Assert.Equal(30f, pose.RootTransform.M41);
        AnimatedGhostFileWorkflow.ExportNew(resultPath, edited.Run);

        var saved = AnimatedGhostFileWorkflow.Open(resultPath);
        Assert.True(saved.Run.IsPracticeCopy);
        Assert.Equal(3 * TimeSpan.TicksPerSecond, saved.Run.DurationTicks);
        Assert.Equal(originalBytes, File.ReadAllBytes(originalPath));
        Assert.Equal(retakeBytes, File.ReadAllBytes(retakePath));
    }

    [Fact]
    public void CannotOverwriteAnExistingDestination()
    {
        using var fixture = new TemporaryFolder();
        string destination = fixture.File("base.gzg");
        File.WriteAllText(destination, "keep this");
        var run = new AnimatedGhostRun(Fingerprint, false,
            [Visit(0xAA, 1, 0, TimeSpan.TicksPerSecond, Harry, 1)]);
        Assert.Throws<IOException>(() => AnimatedGhostFileWorkflow.ExportNew(destination, run));
        Assert.Equal("keep this", File.ReadAllText(destination));
        Assert.Single(Directory.GetFiles(fixture.Path));
    }

    [Fact]
    public void InvalidExportLeavesNoNewOrTemporaryFile()
    {
        using var fixture = new TemporaryFolder();
        string destination = fixture.File("invalid.gzg");
        var invalid = new AnimatedGhostRun(Fingerprint, false, []);
        Assert.Throws<InvalidDataException>(() => AnimatedGhostFileWorkflow.ExportNew(destination, invalid));
        Assert.Empty(Directory.GetFiles(fixture.Path));
    }

    [Fact]
    public void PositionRoutesAndInvalidAnimatedFilesCannotOpenAsPerformances()
    {
        using var fixture = new TemporaryFolder();
        string route = fixture.File("legacy.json");
        string invalid = fixture.File("invalid.gzg");
        File.WriteAllText(route, "{ \"SchemaVersion\": 4 }");
        File.WriteAllText(invalid, "GZGP");
        Assert.Contains("position-only", Assert.Throws<InvalidDataException>(() =>
            AnimatedGhostFileWorkflow.Open(route)).Message);
        Assert.Throws<InvalidDataException>(() => AnimatedGhostFileWorkflow.Open(invalid));
    }

    static AnimatedGhostVisit Visit(uint level, int order, long start, long duration, AnimatedGhostRig rig, float x) =>
        new(level, order, start, duration,
            [new(TimeSpan.TicksPerMillisecond, rig, Matrix4x4.CreateTranslation(x, 0, 0), [Matrix4x4.Identity])]);

    sealed class TemporaryFolder : IDisposable
    {
        public string Path { get; } = Directory.CreateTempSubdirectory("gizmo-animated-file-test-").FullName;
        public string File(string name) => System.IO.Path.Combine(Path, name);
        public void Dispose()
        {
            foreach (string file in Directory.EnumerateFiles(Path)) System.IO.File.Delete(file);
            Directory.Delete(Path);
        }
    }
}
