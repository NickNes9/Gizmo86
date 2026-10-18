using System.Numerics;
using Gizmo86.Core.Models;
using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Core.Tests.ViewModels;

public sealed class PreviewPaneSkeletonTests
{
    [Fact]
    public void LeavesAnimationUnselectedUntilThePlayerChoosesAClip()
    {
        var rig = new CharacterRig("Harry", [], 0);
        var surface = new ModelSurface("harrymodel", [], new Dictionary<uint, SurfaceTexture>());
        AnimationClipSummary backFlip = new("HarryAnimBackFlip", 0, 76, 0, 0, 0);
        AnimationClipSummary idle = new("HarryAnimIdle", 0, 76, 0, 0, 0);
        var pane = new PreviewPane();

        pane.ShowSurface(surface, [rig], "harrymodel", animations: [backFlip, idle]);

        Assert.Equal(2, pane.AnimationChoices.Count);
        Assert.Null(pane.SelectedAnimation);
        Assert.False(pane.IsAnimationPlaying);
        Assert.False(pane.CanPlayAnimation);
    }

    [Fact]
    public void PlaysAnActionOverlayWithoutReplacingTheBaseAnimation()
    {
        Quaternion runRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2);
        Quaternion handRotation = Quaternion.CreateFromAxisAngle(Vector3.UnitZ, MathF.PI / 2);
        var rig = new CharacterRig("Harry",
        [
            new CharacterBone(0, "root", -1, [1], Vector3.Zero),
            new CharacterBone(1, "hand", 0, [], Vector3.UnitY)
        ], 0);
        AnimationClipSummary run = new("HarryAnimRun", 1, 2, 0, 0, 0);
        AnimationClipSummary hand = new("HarryAnimHand", 1, 2, 0, 0, 0);
        var pane = new PreviewPane();
        pane.ShowSurface(new ModelSurface("harrymodel", [], new Dictionary<uint, SurfaceTexture>()),
            [rig], "harrymodel", animations: [run, hand]);
        string? requestedClip = null;
        pane.AnimationSelectionRequested += (_, name) => requestedClip = name;

        pane.SelectedAnimation = run;
        var absentRotation = new AnimationChannelValue<Vector4>(AnimationChannelStorage.Absent, 0, null, null);
        var absentVector = new AnimationChannelValue<Vector3>(AnimationChannelStorage.Absent, 0, null, null);
        var runTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, runRotation),
            new AnimationQuaternionKey(10, 0, runRotation)
        ]);
        var handTrack = new AnimationQuaternionTrack(0, 2, 1, 1, 16, 0, 10,
        [
            new AnimationQuaternionKey(0, 0, handRotation),
            new AnimationQuaternionKey(10, 0, handRotation)
        ]);
        AnimationClip runClip = new("HarryAnimRun", 0, 0, [new(0, 0, 0), new(0, 0, 0)],
            1, [], 0, [], Vector3.Zero, false, Vector4.Zero, false, false, [], 0);
        AnimationClip handClip = new("HarryAnimHand", 0, 0, [new(0, 0, 0), new(0, 0, 0)],
            1, [], 0, [], Vector3.Zero, false, Vector4.Zero, false, false, [], 0);
        var runChannels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, runTrack),
                absentVector, absentVector),
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector)
        ]);
        var handChannels = new AnimationClipChannelData([
            new AnimationBoneChannelValues(absentRotation, absentVector, absentVector),
            new AnimationBoneChannelValues(
                new(AnimationChannelStorage.CompressedBitstream, -1, 0, null, handTrack),
                absentVector, absentVector)
        ]);

        pane.SetDecodedAnimation(run.Name, runClip, runChannels);
        Assert.True(pane.CanPlayAnimation);
        Assert.True(pane.AnimationLayerAddCommand.CanExecute(null));
        pane.AnimationLayerAddCommand.Execute(null);
        PreviewAnimationLayer layer = Assert.Single(pane.AnimationLayers);
        layer.SelectedClip = hand;
        Assert.Equal(hand.Name, requestedClip);

        pane.SetDecodedAnimation(hand.Name, handClip, handChannels);

        Assert.Contains("1 overlay clip is active", pane.AnimationStatus, StringComparison.Ordinal);
        Assert.True(layer.OnlyAnimatedBones);
        Assert.InRange(MathF.Abs(Quaternion.Dot(runRotation, pane.Surface!.Skeleton!.Bones[0].RestRotation)), .9999f, 1f);
        Assert.InRange(MathF.Abs(Quaternion.Dot(
            Quaternion.Normalize(runRotation * handRotation), pane.Surface.Skeleton.Bones[1].RestRotation)), .9999f, 1f);

        layer.OnlyAnimatedBones = false;

        Assert.InRange(MathF.Abs(Quaternion.Dot(Quaternion.Identity,
            pane.Surface!.Skeleton!.Bones[0].RestRotation)), .9999f, 1f);
    }

    [Fact]
    public void StClaireUsesItsOwnRigAndItsOwnAnimationSet()
    {
        CharacterRig harry = new("Harry", Enumerable.Range(0, 76)
            .Select(index => new CharacterBone(index, $"HarryBone{index}", index == 0 ? -1 : 0, [], Vector3.Zero))
            .ToArray(), 0);
        CharacterRig stClair = new("StClair", Enumerable.Range(0, 64)
            .Select(index => new CharacterBone(index, $"StClairBone{index}", index == 0 ? -1 : 0, [], Vector3.Zero))
            .ToArray(), 0);
        AnimationClipSummary harryIdle = new("HarryAnimIdle", 0, 76, 0, 0, 0);
        AnimationClipSummary stClairRun = new("StClairAnimRun", 0, 64, 0, 0, 0);
        var pane = new PreviewPane();

        pane.ShowSurface(new ModelSurface("stClair", [], new Dictionary<uint, SurfaceTexture>()),
            [harry, stClair], "stClair", animations: [harryIdle, stClairRun]);

        Assert.Same(stClair, pane.SelectedSkeleton?.Rig);
        Assert.Same(stClair, pane.Surface?.Skeleton);
        Assert.Equal([stClairRun], pane.AnimationChoices);
        Assert.Null(pane.SelectedAnimation);

        pane.SelectedAnimation = stClairRun;

        Assert.Contains("Animation source rig: StClair (64 joints)", pane.AnimationStatus, StringComparison.Ordinal);
        Assert.False(pane.CanPlayAnimation);

        var mismatchedClip = new AnimationClip("StClairAnimRun", 0, 0,
            [new AnimationBoneChannels(-1, -1, -1)], 1, [], 0, [], Vector3.Zero, false, Vector4.Zero, false, false, [], 0);
        pane.SetDecodedAnimation(stClairRun.Name, mismatchedClip, new AnimationClipChannelData([]));

        Assert.False(pane.CanPlayAnimation);
        Assert.Contains("1 channels, but StClair has 64 joints", pane.AnimationStatus, StringComparison.Ordinal);
        Assert.Contains("Playback is blocked", pane.AnimationStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void CanPreviewHarryAnimationSetOnTheSelectedStClaireModelRig()
    {
        CharacterBone[] bones =
        [
            new CharacterBone(0, "root", -1, [1], Vector3.Zero),
            new CharacterBone(1, "spine", 0, [], Vector3.UnitY)
        ];
        CharacterRig harry = new("Harry", bones, 0);
        CharacterRig stClair = new("StClair", bones, 0);
        AnimationClipSummary harryIdle = new("HarryAnimIdle", 0, 2, 0, 0, 0);
        var pane = new PreviewPane();
        pane.ShowSurface(new ModelSurface("stClair", [], new Dictionary<uint, SurfaceTexture>()),
            [harry, stClair], "stClair", animations: [harryIdle]);

        pane.SelectedAnimationSource = pane.AnimationSourceChoices.Single(choice => ReferenceEquals(choice.Rig, harry));

        Assert.Same(stClair, pane.SelectedSkeleton?.Rig);
        Assert.Same(stClair, pane.Surface?.Skeleton);
        Assert.Equal([harryIdle], pane.AnimationChoices);

        string? requestedClip = null;
        pane.AnimationSelectionRequested += (_, name) => requestedClip = name;
        pane.SelectedAnimation = harryIdle;

        Assert.Equal("HarryAnimIdle", requestedClip);
        Assert.Contains("Animation source rig: Harry (2 joints)", pane.AnimationStatus, StringComparison.Ordinal);
        Assert.Contains("Preview target rig: StClair (2 joints)", pane.AnimationStatus, StringComparison.Ordinal);
        Assert.Same(stClair, pane.Surface?.Skeleton);
    }

    [Fact]
    public void RestoredOriginalStClairePaletteBindsToStClaireRig()
    {
        CharacterRig harry = new("Harry", Enumerable.Range(0, 76)
            .Select(index => new CharacterBone(index, $"HarryBone{index}", index == 0 ? -1 : 0, [], Vector3.Zero))
            .ToArray(), 0);
        CharacterRig stClair = new("StClair", Enumerable.Range(0, 64)
            .Select(index => new CharacterBone(index, $"StClairBone{index}", index == 0 ? -1 : 0, [], Vector3.Zero))
            .ToArray(), 0);
        SurfacePart part = new(1, [Vector3.Zero], [], [])
        {
            Skinning = new SurfaceSkinBinding([3, 4], [255, 0, 0, 0])
        };
        var pane = new PreviewPane();

        pane.ShowSurface(new ModelSurface("stClair", [part], new Dictionary<uint, SurfaceTexture>()),
            [harry, stClair], "stClair", verifiedOriginalSkinPalette: true);

        Assert.Same(stClair, pane.SelectedSkeleton?.Rig);
        Assert.Same(stClair, pane.Surface?.Skeleton);
        Assert.Same(stClair, pane.Surface?.SourceSkeleton);
        Assert.Contains("restored original bind palette for StClair", pane.SkeletonStatus, StringComparison.Ordinal);
        Assert.Contains("Skin binding preview: StClair → StClair", pane.SkeletonStatus, StringComparison.Ordinal);
        Assert.DoesNotContain("paused", pane.SkeletonStatus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void SelectsModelNameMatchAndKeepsRigPickerCollapsedUntilRequested()
    {
        var matchedRig = new CharacterRig("Harry", [
            new CharacterBone(0, "root", -1, [], Vector3.Zero)
        ], 0);
        var otherRig = new CharacterRig("Native Chief", [
            new CharacterBone(0, "root", -1, [], Vector3.Zero)
        ], 0);
        var surface = new ModelSurface("harrymodel", [], new Dictionary<uint, SurfaceTexture>());
        var pane = new PreviewPane();

        pane.ShowSurface(surface, [otherRig, matchedRig], "harrymodel");

        Assert.Same(matchedRig, pane.SelectedSkeleton?.Rig);
        Assert.Equal(CharacterRigAssociationKind.ModelName, pane.SelectedSkeleton!.AssociationKind);
        Assert.True(pane.HasAutomaticSkeleton);
        Assert.False(pane.ShowSkeletonPicker);
        Assert.True(pane.ShowRigOverrideToggle);
        Assert.Equal("Preview on rig...", pane.SkeletonPickerToggleLabel);
        Assert.True(pane.ShowSkeleton);
        Assert.Contains("matched to the model name", pane.SkeletonStatus, StringComparison.Ordinal);
        Assert.Contains("root", pane.SkeletonBoneLabels[0], StringComparison.Ordinal);

        pane.ShowSkeleton = false;
        Assert.Same(matchedRig, pane.SelectedSkeleton?.Rig);
        Assert.Same(surface.Parts, pane.Surface?.Parts);

        pane.IsSkeletonPickerExpanded = true;
        Assert.True(pane.ShowSkeletonPicker);
        pane.SelectedSkeleton = pane.SkeletonChoices.Single(choice => choice.Rig is null);
        Assert.Null(pane.SelectedSkeleton?.Rig);
        Assert.Equal(CharacterRigAssociationKind.Manual, pane.SelectedSkeleton!.AssociationKind);
        Assert.Contains("No automatic rig match", pane.SkeletonStatus, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolvesKnownCharacterModelsToTheirArchiveRigs()
    {
        var cases = new (string Model, string Rig, CharacterRigAssociationKind Kind)[]
        {
            ("harrymodel", "Harry", CharacterRigAssociationKind.ModelName),
            ("harrymodel_snowgear", "Harry", CharacterRigAssociationKind.KnownAlias),
            ("harrymodel_super", "Harrysuper", CharacterRigAssociationKind.ModelName),
            ("harrymodel_original", "HARRYMODEL_ORIGINAL", CharacterRigAssociationKind.ModelName),
            ("nichole_as_harry", "nichole_AS_HARRY", CharacterRigAssociationKind.ModelName),
            ("nichole", "Nichole", CharacterRigAssociationKind.ModelName),
            ("nichole_stage2", "nichole_stage2", CharacterRigAssociationKind.ModelName),
            ("nichole_stage3", "Nichole", CharacterRigAssociationKind.InferredAlias),
            ("nicole_stage5", "Nichole", CharacterRigAssociationKind.InferredAlias),
            ("nichole_stage6", "Nichole", CharacterRigAssociationKind.InferredAlias),
            ("nichole_snowgear", "Nichole", CharacterRigAssociationKind.KnownAlias),
            ("NicholeWchuteModel", "NicholeWchuteModel", CharacterRigAssociationKind.ModelName),
            ("leechmodel", "LeechModel", CharacterRigAssociationKind.ModelName),
            ("themole", "themole", CharacterRigAssociationKind.ModelName),
            ("chief", "chief", CharacterRigAssociationKind.ModelName),
            ("pusca", "Pusca", CharacterRigAssociationKind.ModelName),
            ("renegadenative", "renegadenative", CharacterRigAssociationKind.ModelName),
            ("ShamanModel", "Shaman", CharacterRigAssociationKind.ModelName),
            ("spinjamodel", "SpinjaModel", CharacterRigAssociationKind.ModelName),
            ("henchmanmodel", "henchmanmodel", CharacterRigAssociationKind.ModelName),
            ("ExplorerModel", "Explorer", CharacterRigAssociationKind.ModelName),
            ("explorermodel_type2", "explorer2", CharacterRigAssociationKind.KnownAlias),
            ("explorermodel_type3", "explorer3", CharacterRigAssociationKind.KnownAlias),
            ("bushninja", "bushninja", CharacterRigAssociationKind.ModelName),
            ("renegadebushninja", "renegadebushninja", CharacterRigAssociationKind.ModelName),
            ("stClair", "StClair", CharacterRigAssociationKind.ModelName),
            ("genericnative", "native_gen", CharacterRigAssociationKind.KnownAlias),
            ("bernardmodel", "bernard", CharacterRigAssociationKind.ModelName),
            ("micay", "micay", CharacterRigAssociationKind.ModelName),
            ("Pilot", "Pilot", CharacterRigAssociationKind.ModelName),
            ("nativeathletemodel", "nativeathletemodel", CharacterRigAssociationKind.ModelName),
            ("snbowlermodel", "snbowler", CharacterRigAssociationKind.ModelName),
            ("Supai", "Supai", CharacterRigAssociationKind.ModelName),
            ("quickclaw", "quickclaw", CharacterRigAssociationKind.ModelName)
        };
        CharacterRig[] rigs = cases.Select(testCase => testCase.Rig)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(name => new CharacterRig(name, [], 0))
            .ToArray();

        foreach ((string model, string rig, CharacterRigAssociationKind kind) in cases)
        {
            CharacterRigAssociation? association = CharacterRigAssociationResolver.Resolve(model, rigs);
            Assert.Equal(rig, association?.Rig.Name);
            Assert.Equal(kind, association?.Kind);
        }
    }

    [Fact]
    public void NicoleAppearancesDefaultToTheirAssociatedRigAndOfferPlayerRigOverrides()
    {
        CharacterRig nicoleSource = new("Nichole", [
            new CharacterBone(0, "Bip01", -1, [1], Vector3.Zero),
            new CharacterBone(1, "Bip01 Pelvis", 0, [], new Vector3(0, 0, 1))
        ], 0);
        CharacterRig harry = new("Harry", nicoleSource.Bones, 0);
        CharacterRig nicolePlayer = new("nichole_AS_HARRY", nicoleSource.Bones, 0);
        CharacterRig nativePlayer = new("nativeathletemodel", nicoleSource.Bones, 0);
        CharacterRig[] rigs = [nicoleSource, harry, nicolePlayer, nativePlayer,
            .. Enumerable.Range(0, 200).Select(index => new CharacterRig($"npc-{index}", [], 0))];
        var pane = new PreviewPane();

        pane.ShowSurface(new ModelSurface("nichole_stage3", [], new Dictionary<uint, SurfaceTexture>()), rigs,
            "nichole_stage3", animations:
            [new AnimationClipSummary("HarryAnimIdle", 0, 76, 0, 0, 0),
             new AnimationClipSummary("StClairAnimRun", 0, 64, 0, 0, 0)]);

        Assert.Same(nicoleSource, pane.SelectedSkeleton?.Rig);
        Assert.Same(nicoleSource, pane.Surface?.Skeleton);
        Assert.Same(nicoleSource, pane.Surface?.SourceSkeleton);
        Assert.Contains("Nichole → Nichole", pane.SkeletonStatus, StringComparison.Ordinal);
        Assert.Single(pane.AnimationChoices);
        Assert.Equal("HarryAnimIdle", pane.AnimationChoices[0].Name);
        Assert.Equal(5, pane.SkeletonChoices.Count); // none, original, and three player rigs
    }

    [Fact]
    public void InfersNicolePlayerAsSkinSourceWhenPaletteAddsNamedPlayerJoints()
    {
        CharacterBone[] sourceBones = Enumerable.Range(0, 68)
            .Select(index => new CharacterBone(index, $"source{index}", index == 0 ? -1 : 0, [], Vector3.Zero))
            .ToArray();
        sourceBones[63] = sourceBones[63] with { Name = "?Bip01 R Finger3" };
        sourceBones[64] = sourceBones[64] with { Name = "?Bip01 R Finger31" };
        var nicoleSource = new CharacterRig("Nichole", sourceBones, 0);

        CharacterBone[] playerBones = Enumerable.Range(0, 76)
            .Select(index => new CharacterBone(index, $"player{index}", index == 0 ? -1 : 0, [], Vector3.Zero))
            .ToArray();
        playerBones[68] = playerBones[68] with { Name = "?Bip01 R Finger3" };
        playerBones[69] = playerBones[69] with { Name = "?Bip01 R Finger31" };
        var nicolePlayer = new CharacterRig("nichole_AS_HARRY", playerBones, 0);
        var harry = new CharacterRig("Harry", playerBones, 0);
        var native = new CharacterRig("nativeathletemodel", playerBones, 0);
        SurfacePart part = new(1, [Vector3.Zero], [], [])
        {
            Skinning = new SurfaceSkinBinding([68, 69], [255, 0, 0, 0])
        };
        var pane = new PreviewPane();

        pane.ShowSurface(new ModelSurface("nichole", [part], new Dictionary<uint, SurfaceTexture>()),
            [nicoleSource, harry, nicolePlayer, native], "nichole");

        Assert.Same(nicolePlayer, pane.Surface?.SourceSkeleton);
        Assert.Same(nicoleSource, pane.SelectedSkeleton?.Rig);
        Assert.Contains("Skin source inferred from palette joints 68, 69", pane.SkeletonStatus, StringComparison.Ordinal);
        Assert.Contains("Skin binding preview: nichole_AS_HARRY → Nichole", pane.SkeletonStatus, StringComparison.Ordinal);
        Assert.DoesNotContain("paused", pane.SkeletonStatus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void LeavesUnknownOrAmbiguousNamesForManualSelection()
    {
        var rigs = new[]
        {
            new CharacterRig("Explorer2", [], 0),
            new CharacterRig("Explorer_2", [], 0)
        };

        Assert.Null(CharacterRigAssociationResolver.Resolve("explorermodel_type2", rigs));
        Assert.Null(CharacterRigAssociationResolver.Resolve("mcallister_dead", rigs));
    }

    [Fact]
    public void UnknownModelDoesNotOpenTheFullRigListAutomatically()
    {
        var pane = new PreviewPane();
        var surface = new ModelSurface("unknown_creature", [], new Dictionary<uint, SurfaceTexture>());

        pane.ShowSurface(surface, [new CharacterRig("Harry", [], 0)], "unknown_creature");

        Assert.Null(pane.SelectedSkeleton?.Rig);
        Assert.False(pane.ShowSkeletonPicker);
        Assert.True(pane.ShowRigOverrideToggle);
        Assert.Equal("Preview on rig...", pane.SkeletonPickerToggleLabel);
    }

    [Fact]
    public void ShowsSkeletonReadErrorsEvenWhenNoRigChoicesLoaded()
    {
        var surface = new ModelSurface("broken", [], new Dictionary<uint, SurfaceTexture>());
        var pane = new PreviewPane();

        pane.ShowSurface(surface, [], "broken", "bad archive");

        Assert.False(pane.HasSkeletonChoices);
        Assert.True(pane.HasSkeletonStatus);
        Assert.Contains("bad archive", pane.SkeletonStatus, StringComparison.Ordinal);
    }
}
