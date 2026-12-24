using System.Numerics;
using System.Runtime.ExceptionServices;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;
using Gizmo86.Next;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class AssetPreviewTransportTests
{
    [Fact]
    public void TimelineMappingIsStableAndClampedToDecodedSamples()
    {
        Assert.Equal(0, AssetPreviewTimeline.TimeAtTrackbar(-1, 1000, 20));
        Assert.Equal(10, AssetPreviewTimeline.TimeAtTrackbar(500, 1000, 20));
        Assert.Equal(20, AssetPreviewTimeline.TimeAtTrackbar(1001, 1000, 20));
        Assert.Equal(30, AssetPreviewTimeline.FrameIndexAt(2.01, 15, 60));
        Assert.Equal(30, AssetPreviewTimeline.FrameIndexAt(2, 15, 60));
        Assert.Equal(29, AssetPreviewTimeline.FrameIndexAt(1.999, 15, 60));
        Assert.Equal(0, AssetPreviewTimeline.FrameIndexAt(-1, 15, 60));
        Assert.Equal(59, AssetPreviewTimeline.FrameIndexAt(100, 15, 60));
        Assert.Equal(-1, AssetPreviewTimeline.FrameIndexAt(0, 15, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => AssetPreviewTimeline.FrameIndexAt(0, 0, 1));
    }

    [Fact]
    public void QuickBrowseShowsOnlyCategoriesWithAnActualArchive()
    {
        AssetQuickBrowseOption[] all = AssetQuickBrowse.Available(
            ["Animations", "Sounds", "Samples", "AudioStreams", "Models"]).ToArray();
        Assert.Equal(["Animations", "Sounds", "Samples", "AudioStreams"],
            all.Select(option => option.ArchiveName));

        AssetQuickBrowseOption[] partial = AssetQuickBrowse.Available(["Samples", "Models"]).ToArray();
        Assert.Single(partial);
        Assert.Equal("PCM samples", partial[0].Label);
        Assert.Empty(AssetQuickBrowse.Available(["Models", "Textures"]));
    }

    [Fact]
    public void StandaloneClipIsPreviewableOnlyForAnExactResolvedRigChannelCount()
    {
        CharacterRig rig = TestRig("Harry", 2);
        CharacterRig[] rigs = [rig];

        Assert.Same(rig, AnimationAssetModelResolver.ResolveClipRig("Harry_idle", 2, rigs));
        Assert.Null(AnimationAssetModelResolver.ResolveClipRig("Harry_idle", 1, rigs));
        Assert.Null(AnimationAssetModelResolver.ResolveClipRig("Unknown_idle", 2, rigs));
    }

    [Fact]
    public void ModelPreviewRequiresARealSkinPaletteThatMatchesTheClipRig()
    {
        CharacterRig harry = TestRig("Harry", 2);
        CharacterRig stClair = TestRig("StClair", 2);
        CharacterRig[] rigs = [harry, stClair];

        Assert.True(AnimationAssetModelResolver.MatchesSkinPalette("HarryModel", rigs, [0, 1], harry));
        Assert.False(AnimationAssetModelResolver.MatchesSkinPalette("HarryModel", rigs, [], harry));
        Assert.False(AnimationAssetModelResolver.MatchesSkinPalette("HarryModel", rigs, [0, 9], harry));
        Assert.False(AnimationAssetModelResolver.MatchesSkinPalette("StClairModel", rigs, [0, 1], harry));
    }

    [Fact]
    public void StandalonePreviewChoosesTheResolvedModelBeforeItsAliasesAndSkipsOtherRigs()
    {
        CharacterRig harry = TestRig("Harry", 76);
        CharacterRig[] rigs = [harry, TestRig("StClair", 76)];
        ArcEntry model = new("harrymodel", 7, 1000, 0, 0);
        ArcEntry alias = new("harrymodel_snowgear", 5, 800, 0, 0);
        ArcEntry other = new("StClairModel", 2, 900, 0, 0);
        ArcEntry invalid = new("harrymodel", 3, 0, 0, 0);

        Assert.Equal([model, alias], AnimationAssetModelResolver.FindModelCandidates(
            [alias, other, invalid, model], rigs, harry));
    }

    [Fact]
    public void StandalonePreviewDoesNotGuessWhenTheClipRigRemainsAmbiguous()
    {
        CharacterRig[] rigs = [TestRig("Harry", 76), TestRig("Harrymodel", 76)];
        Assert.Null(AnimationAssetModelResolver.ResolveClipRig("02-a_final-harry", 76, rigs));
    }

    [Fact]
    public void CopiedPcHarryClipMatchesItsModelAndSamplesChangingPoses()
    {
        string? data = Environment.GetEnvironmentVariable("GIZMO86_ANIMATION_PREVIEW_DATA");
        if (string.IsNullOrWhiteSpace(data) || !Directory.Exists(data))
            Assert.Skip("Set GIZMO86_ANIMATION_PREVIEW_DATA to a disposable copy of the PC game data directory.");
        string animationPath = Path.Combine(data, "animatio.arc");
        using var file = File.OpenRead(animationPath);
        var archive = new ArcArchiveReader(file);
        ArcEntry entry = Assert.Single(archive.Read().Entries, item => item.Name == "02-a_final-harry");
        var search = AnimationAssetModelResolver.Find(data, animationPath, entry, TestContext.Current.CancellationToken);
        Assert.NotNull(search.Match);
        var match = search.Match!;
        Assert.Equal("harrymodel", match.ModelEntry.Name);
        Assert.Equal("Harry", match.Rig.Name);
        Assert.Equal(76, match.Rig.Bones.Count);
        Assert.NotEmpty(match.Surface.Parts);
        using Stream stream = archive.OpenEntry(entry);
        byte[] bytes = new byte[checked((int)entry.Size)];
        stream.ReadExactly(bytes);
        AnimationClip clip = AnimationClipReader.Read(bytes);
        var channels = AnimationClipChannelDecoder.Decode(clip);
        Assert.True(AnimationPoseSampler.HasAnimatedKeys(channels));
        AnimationPoseSample first = AnimationPoseSampler.Sample(clip, channels, match.Rig, match.Rig, match.Rig, 0);
        AnimationPoseSample later = AnimationPoseSampler.Sample(clip, channels, match.Rig, match.Rig, match.Rig, 0.5);
        Assert.Equal(76, first.SourceSkinningMatrices.Count);
        Assert.Equal(76, later.SourceSkinningMatrices.Count);
        Assert.False(first.SourceSkinningMatrices.SequenceEqual(later.SourceSkinningMatrices));
    }

    [Fact]
    public void MediaPlayerOccupiesItsOwnVisibleWinFormsLayoutRow()
    {
        RunOnSta(() =>
        {
            using var host = new PassiveForm
            {
                ClientSize = new Size(800, 600),
                FormBorderStyle = FormBorderStyle.None,
                ShowInTaskbar = false,
                Opacity = 0
            };
            var preview = new Panel { BackColor = Color.Black, Margin = Padding.Empty };
            var status = new Label { Dock = DockStyle.Fill, Text = "fixture status", Margin = Padding.Empty };
            var media = new Panel { Dock = DockStyle.Fill, BackColor = Color.DarkSlateGray, AutoSize = true, Height = 88,
                Margin = Padding.Empty, Visible = false };
            var layout = new AssetPreviewLayout(preview, status, media, Color.Black, 25, 88);
            host.Controls.Add(layout);

            host.Show();
            Application.DoEvents();
            host.PerformLayout();
            layout.PerformLayout();
            Application.DoEvents();

            Assert.True(preview.Height > 0);
            Assert.True(status.Height > 0);
            Assert.Equal(0, layout.RowStyles[2].Height);
            media.Visible = true;
            Application.DoEvents();
            layout.PerformLayout();
            Assert.Equal(88, layout.RowStyles[2].Height);
            Assert.True(status.Top >= preview.Bottom);
            Assert.True(media.Top >= status.Bottom);
            Assert.True(media.Bottom <= layout.ClientRectangle.Bottom);
            media.Visible = false;
            Application.DoEvents();
            layout.PerformLayout();
            Assert.Equal(0, layout.RowStyles[2].Height);
            host.Hide();
        });
    }

    static CharacterRig TestRig(string name, int count) => new(name,
        Enumerable.Range(0, count).Select(index => new CharacterBone(index, $"bone-{index}",
            index == 0 ? -1 : 0, [], Vector3.Zero)).ToArray(), 0);

    static void RunOnSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) ExceptionDispatchInfo.Capture(failure).Throw();
    }

    sealed class PassiveForm : Form
    {
        protected override bool ShowWithoutActivation => true;
    }
}
