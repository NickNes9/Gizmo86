using Gizmo86.Core.Gameplay;
using Xunit;

namespace Gizmo86.Core.Tests;

public sealed class PlayerRouteTracePracticeEditorTests
{
    static readonly DateTimeOffset Start = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void PortableTraceRoundTripsTwoLevelsTwoCharactersAndRepeatedVisitWithoutJoiningSegments()
    {
        PlayerRouteTraceDocument source = Document(1000,
        [
            Sample(1, 0, 0xA1, "Altar", 1, "Harry", 1),
            Sample(2, 100, 0xA1, "Altar", 1, "Harry", 2),
            Sample(3, 200, 0xB2, "Jungle", 2, "StClair", 3),
            Sample(4, 300, 0xB2, "Jungle", 2, "StClair", 4),
            Sample(5, 400, 0xA1, "Altar", 3, "Nicole", 5),
            Sample(6, 500, 0xA1, "Altar", 3, "Nicole", 6)
        ]);

        PlayerRouteTraceDocument imported = PlayerRouteTraceJsonCodec.Deserialize(PlayerRouteTraceJsonCodec.Serialize(source));
        Assert.Equal(4, imported.SchemaVersion);
        Assert.Equal(6, imported.Samples.Count);
        Assert.Equal(["Harry", "StClair", "Nicole"], imported.Samples
            .GroupBy(sample => sample.VisitNumber).OrderBy(group => group.Key)
            .Select(group => group.First().ActiveCharacter));

        var playback = new PlayerRouteTracePlayback(imported);
        Assert.Equal([1, 2, 3], playback.Visits.Select(visit => visit.VisitNumber));
        Assert.True(playback.TrySample(0xA1, 1, 50, out PlayerRouteGhostPose firstAltar));
        Assert.Equal(1.5f, firstAltar.X);
        Assert.True(playback.TrySample(0xA1, 3, 0, out PlayerRouteGhostPose secondAltar));
        Assert.Equal(5f, secondAltar.X);
        Assert.False(playback.TrySample(0xA1, 2, 50, out _));
        Assert.False(PlayerRouteTracePracticeEditor.SupportsAnimatedPlayback(imported));
        Assert.Equal(0, playback.FindNextVisitIndex(0xA1));
        Assert.Equal(2, playback.FindNextVisitIndex(0xA1, 0));
        Assert.Equal(-1, playback.FindNextVisitIndex(0xA1, 2));
        Assert.Equal(-1, playback.FindNextVisitIndex(0xA1, int.MaxValue));
    }

    [Fact]
    public void SpliceReplacesOneTakeRetimesSuffixAndLeavesOriginalAndOtherVisitsAlone()
    {
        PlayerRouteTraceDocument original = Document(1000,
        [
            Sample(1, 0, 0xA1, "Altar", 1, "Harry", 1),
            Sample(2, 100, 0xA1, "Altar", 1, "Harry", 2),
            Sample(3, 200, 0xB2, "Jungle", 2, "StClair", 3),
            Sample(4, 300, 0xB2, "Jungle", 2, "StClair", 4),
            Sample(5, 400, 0xA1, "Altar", 3, "Nicole", 5),
            Sample(6, 500, 0xA1, "Altar", 3, "Nicole", 6)
        ]);
        PlayerRouteTraceDocument replacement = Document(2000,
        [
            Sample(1, 10, 0xB2, "Jungle", 1, "Pusca", 20),
            Sample(2, 50, 0xB2, "Jungle", 1, "Pusca", 30)
        ]);

        PlayerRouteTraceDocument edited = PlayerRouteTracePracticeEditor.ReplaceVisit(original,
            0xB2, 2, replacement, 1);

        Assert.NotSame(original, edited);
        Assert.False(original.Metadata?.IsPracticeCopy ?? false);
        Assert.True(edited.Metadata?.IsPracticeCopy);
        Assert.Equal(6, edited.Samples.Count);
        PlayerRouteTraceSample[] jungle = edited.Samples.Where(sample => sample.LevelCrc == 0xB2).ToArray();
        Assert.All(jungle, sample => Assert.Equal("Pusca", sample.ActiveCharacter));
        Assert.Equal(new long[] { 200, 220 }, jungle.Select(sample => sample.ElapsedStopwatchTicks));
        PlayerRouteTraceSample[] suffix = edited.Samples.Where(sample => sample.VisitNumber == 3).ToArray();
        Assert.Equal(new long[] { 320, 420 }, suffix.Select(sample => sample.ElapsedStopwatchTicks));
        Assert.Equal(edited.StartedAtUtc.AddMilliseconds(320), suffix[0].SampledAtUtc);
        Assert.Equal(400, original.Samples.Single(sample => sample.VisitNumber == 3 && sample.Sequence == 5).ElapsedStopwatchTicks);
        Assert.Equal(0xA1u, suffix[0].LevelCrc);
        Assert.Equal(edited.Samples.Count, edited.Samples.Select(sample => sample.Sequence).Distinct().Count());
        Assert.Equal(4, PlayerRouteTraceJsonCodec.Deserialize(PlayerRouteTraceJsonCodec.Serialize(edited)).SchemaVersion);
    }

    [Fact]
    public void AppendTakeCombinesOnlyCompatibleLevelVisitAndRetimesLaterVisits()
    {
        PlayerRouteTraceDocument original = Document(1000,
        [
            Sample(1, 0, 0xA1, "Altar", 1, "Harry", 1),
            Sample(2, 100, 0xA1, "Altar", 1, "Harry", 2),
            Sample(3, 200, 0xB2, "Jungle", 2, "StClair", 3),
            Sample(4, 300, 0xB2, "Jungle", 2, "StClair", 4)
        ]);
        PlayerRouteTraceDocument addition = Document(1000,
        [
            Sample(1, 10, 0xA1, "Altar", 1, "Nicole", 8),
            Sample(2, 40, 0xA1, "Altar", 1, "Nicole", 9)
        ]);

        PlayerRouteTraceDocument edited = PlayerRouteTracePracticeEditor.AppendCompatibleVisit(original,
            0xA1, 1, addition, 1);

        Assert.True(edited.Metadata?.IsPracticeCopy);
        Assert.Equal(new long[] { 231, 331 }, edited.Samples
            .Where(sample => sample.VisitNumber == 2).Select(sample => sample.ElapsedStopwatchTicks));
        Assert.Contains(edited.Samples, sample => sample.VisitNumber == 1 && sample.ActiveCharacter == "Nicole");
        Assert.All(edited.Samples.Where(sample => sample.VisitNumber == 1), sample => Assert.Equal(0xA1u, sample.LevelCrc));
        Assert.Equal(200, original.Samples[2].ElapsedStopwatchTicks);
        Assert.Equal(3, original.Samples[2].X);
    }

    [Fact]
    public void AppendPreservesBothBoundarySamplesAndDoesNotBlendAcrossTakes()
    {
        PlayerRouteTraceDocument original = Document(1000,
        [
            Sample(1, 0, 0xA1, "Altar", 1, "Harry", 1),
            Sample(2, 100, 0xA1, "Altar", 1, "Harry", 2),
            Sample(3, 100, 0xB2, "Jungle", 2, "Harry", 3),
            Sample(4, 200, 0xA1, "Altar", 3, "Harry", 4)
        ]);
        PlayerRouteTraceDocument addition = Document(1000,
        [
            Sample(1, 10, 0xA1, "Altar", 1, "Nicole", 20),
            Sample(2, 40, 0xA1, "Altar", 1, "Nicole", 30)
        ]);

        PlayerRouteTraceDocument edited = PlayerRouteTracePracticeEditor.AppendCompatibleVisit(
            original, 0xA1, 1, addition, 1);
        var playback = new PlayerRouteTracePlayback(edited);
        Assert.True(playback.TrySample(0xA1, 1, 100, out var end));
        Assert.Equal(2f, end.X);
        Assert.True(playback.TrySample(0xA1, 1, 101, out var start));
        Assert.Equal(20f, start.X);
        Assert.True(playback.TrySample(0xA1, 1, 50, out var middle));
        Assert.Equal(1.5f, middle.X);
        Assert.Equal(131, edited.Samples.Single(sample => sample.VisitNumber == 2).ElapsedStopwatchTicks);
        Assert.Equal(231, edited.Samples.Single(sample => sample.VisitNumber == 3).ElapsedStopwatchTicks);
        Assert.Equal(100, original.Samples[2].ElapsedStopwatchTicks);
    }

    [Fact]
    public void ReplaceDoesNotRetimeEarlierVisitAtTheSameTick()
    {
        PlayerRouteTraceDocument original = Document(1000,
        [
            Sample(1, 0, 0xA1, "Altar", 1, "Harry", 1),
            Sample(2, 100, 0xA1, "Altar", 1, "Harry", 2),
            Sample(3, 100, 0xB2, "Jungle", 2, "Harry", 3),
            Sample(4, 100, 0xA1, "Altar", 3, "Harry", 4)
        ]);
        PlayerRouteTraceDocument replacement = Document(1000,
        [
            Sample(1, 10, 0xB2, "Jungle", 1, "Nicole", 8),
            Sample(2, 40, 0xB2, "Jungle", 1, "Nicole", 9)
        ]);
        PlayerRouteTraceDocument edited = PlayerRouteTracePracticeEditor.ReplaceVisit(original, 0xB2, 2, replacement, 1);
        Assert.Equal(100, edited.Samples.Single(sample => sample.VisitNumber == 1 && sample.X == 2).ElapsedStopwatchTicks);
        Assert.Equal(130, edited.Samples.Single(sample => sample.VisitNumber == 3).ElapsedStopwatchTicks);
        Assert.Equal(new long[] { 100, 130 }, edited.Samples.Where(sample => sample.VisitNumber == 2)
            .Select(sample => sample.ElapsedStopwatchTicks));
        Assert.Equal(100, original.Samples[3].ElapsedStopwatchTicks);
    }

    [Fact]
    public void ImportRejectsUnknownCaptureKindsAndOversizedRigIdentity()
    {
        PlayerRouteTraceDocument good = Document(1000,
        [
            Sample(1, 0, 0xA1, "Altar", 1, "Harry", 1),
            Sample(2, 100, 0xA1, "Altar", 1, "Harry", 2)
        ]);
        PlayerRouteTraceDocument badKind = good with { SchemaVersion = 4,
            Metadata = new PlayerRouteTraceMetadata("executable-plugin", "skeleton-pose", "model", "rig") };
        Assert.Throws<InvalidDataException>(() => PlayerRouteTraceJsonCodec.Deserialize(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(badKind)));

        PlayerRouteTraceDocument badRig = good with { SchemaVersion = 4,
            Metadata = new PlayerRouteTraceMetadata("position-route", "root-transform-only", "model", new string('r', 257)) };
        Assert.Throws<InvalidDataException>(() => PlayerRouteTraceJsonCodec.Deserialize(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(badRig)));

        PlayerRouteTraceDocument unsupportedPose = good with { SchemaVersion = 4,
            Metadata = new PlayerRouteTraceMetadata("position-route", "skeleton-pose", "model", "rig") };
        InvalidDataException unsupported = Assert.Throws<InvalidDataException>(() => PlayerRouteTraceJsonCodec.Deserialize(
            System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(unsupportedPose)));
        Assert.Contains("position-route data only", unsupported.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ProfileRouteStorageIsSeparateAndDoesNotShareAcrossProfileIds()
    {
        string root = Path.Combine(Path.GetTempPath(), "gizmo-route-profile-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            PlayerRouteTraceDocument first = Document(1000,
            [
                Sample(1, 0, 0xA1, "Altar", 1, "Harry", 1),
                Sample(2, 100, 0xA1, "Altar", 1, "Harry", 2)
            ]);
            PlayerRouteTraceDocument second = Document(1000,
            [
                Sample(1, 0, 0xB2, "Jungle", 1, "Nicole", 8),
                Sample(2, 100, 0xB2, "Jungle", 1, "Nicole", 9)
            ]);
            PlayerRouteTraceProfileStore.Save(root, "fixture-a", first);
            Assert.Null(PlayerRouteTraceProfileStore.Load(root, "fixture-b"));
            PlayerRouteTraceProfileStore.Save(root, "fixture-b", second);
            Assert.Equal(0xA1u, PlayerRouteTraceProfileStore.Load(root, "fixture-a")!.Samples[0].LevelCrc);
            Assert.Equal(0xB2u, PlayerRouteTraceProfileStore.Load(root, "fixture-b")!.Samples[0].LevelCrc);
            PlayerRouteTraceDocument practice = PlayerRouteTracePracticeEditor.ReplaceVisit(first,
                0xA1, 1, first, 1);
            string savedPractice = PlayerRouteTraceProfileStore.SavePracticeCopy(root, "fixture-a", practice);
            Assert.StartsWith(Path.Combine(root, "route-traces", "fixture-a", "practice-copies"), savedPractice,
                StringComparison.OrdinalIgnoreCase);
            Assert.True(File.Exists(savedPractice));
            Assert.False(Directory.Exists(Path.Combine(root, "route-traces", "fixture-b", "practice-copies")));
            Assert.Throws<ArgumentException>(() => PlayerRouteTraceProfileStore.GetPath(root, "../live"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    static PlayerRouteTraceDocument Document(long frequency, IReadOnlyList<PlayerRouteTraceSample> samples) =>
        new(4, Start, samples.Max(sample => sample.SampledAtUtc), frequency,
            "synthetic-fixture", 100, samples, new PlayerRouteTraceMetadata());

    static PlayerRouteTraceSample Sample(int sequence, long ticks, uint level, string levelName,
        int visit, string character, float x) =>
        new(sequence, ticks, null, Start.AddMilliseconds(ticks), level, levelName, visit, character, x, x + 1, x + 2,
            CharacterModelId: character, RigId: null);
}
