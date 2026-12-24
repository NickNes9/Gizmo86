using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gizmo86.Core.GameProfiles;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Core.Tests.GameProfiles;

public sealed class GizmoProfileStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "gizmo86-profile-store-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    [Fact]
    public void TwoProfilesKeepSaveCopiesAndSettingsIndependentAfterReload()
    {
        string gameA = CreateGame("game-a", ValidSave(0x11));
        string gameB = CreateGame("game-b", ValidSave(0x22));
        string seedA = WriteSave("source-a.dat", ValidSave(0x31));
        string seedB = WriteSave("source-b.dat", ValidSave(0x42));

        var first = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profileA = first.CreateProfile("Practice A", Path.Combine(gameA, GameInstallLocation.ExecutableName), seedA);
        var profileB = first.CreateProfile("Practice B", Path.Combine(gameB, GameInstallLocation.ExecutableName), seedB);
        var firstSettings = new ProfileSettingsSession(first);
        firstSettings.Save(profileA.Id, "displayDraft", new StoredDisplayDraft(1280, 720, true));
        firstSettings.Save(profileA.Id, "controlsDraft", new[] { 17, 31, 48 });
        first.SetSettingJson(profileA.Id, "playerCheats", "{\"speed\":100}");
        firstSettings.Save(profileB.Id, "displayDraft", new StoredDisplayDraft(1920, 1080, false));
        firstSettings.Save(profileB.Id, "controlsDraft", new[] { 30, 44, 0 });
        first.SetSettingJson(profileB.Id, "playerCheats", "{\"speed\":80}");

        var reopened = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var reopenedSettings = new ProfileSettingsSession(reopened);
        Assert.Equal(profileA.Id, Assert.Single(reopened.Profiles, p => p.Name == "Practice A").Id);
        Assert.Equal(profileB.Id, Assert.Single(reopened.Profiles, p => p.Name == "Practice B").Id);
        Assert.NotEqual(reopened.GetSavePath(profileA.Id, Assert.Single(reopened.GetSaves(profileA.Id)).Id),
            reopened.GetSavePath(profileB.Id, Assert.Single(reopened.GetSaves(profileB.Id)).Id));
        Assert.Equal(new StoredDisplayDraft(1280, 720, true), reopenedSettings.Load<StoredDisplayDraft>(profileA.Id, "displayDraft"));
        Assert.Equal(new StoredDisplayDraft(1920, 1080, false), reopenedSettings.Load<StoredDisplayDraft>(profileB.Id, "displayDraft"));
        Assert.Equal(new[] { 17, 31, 48 }, reopenedSettings.Load<int[]>(profileA.Id, "controlsDraft"));
        Assert.Equal(new[] { 30, 44, 0 }, reopenedSettings.Load<int[]>(profileB.Id, "controlsDraft"));
        Assert.Equal(ValidSave(0x31), File.ReadAllBytes(reopened.GetSavePath(profileA.Id, Assert.Single(reopened.GetSaves(profileA.Id)).Id)!));
        Assert.Equal(ValidSave(0x42), File.ReadAllBytes(reopened.GetSavePath(profileB.Id, Assert.Single(reopened.GetSaves(profileB.Id)).Id)!));
    }

    [Fact]
    public void GameplayStatisticsPathsAreScopedToProfileAndSelectedSave()
    {
        string gameA = CreateGame("statistics-game-a", ValidSave(0x61));
        string gameB = CreateGame("statistics-game-b", ValidSave(0x62));
        string seedA = WriteSave("statistics-seed-a.dat", ValidSave(0x63));
        string seedB = WriteSave("statistics-seed-b.dat", ValidSave(0x64));
        string root = Path.Combine(_root, "statistics-profiles");
        var store = new GizmoProfileStore(root);
        var profileA = store.CreateProfile("Statistics A", Path.Combine(gameA, GameInstallLocation.ExecutableName), seedA);
        var profileB = store.CreateProfile("Statistics B", Path.Combine(gameB, GameInstallLocation.ExecutableName), seedB);
        string saveA = Assert.Single(store.GetSaves(profileA.Id)).Id;
        string saveB = Assert.Single(store.GetSaves(profileB.Id)).Id;

        string aPath = store.GetGameplayStatisticsPath(profileA.Id, saveA);
        string bPath = store.GetGameplayStatisticsPath(profileB.Id, saveB);
        string aUnselectedPath = store.GetGameplayStatisticsPath(profileA.Id, null);

        Assert.NotEqual(aPath, bPath);
        Assert.NotEqual(aPath, aUnselectedPath);
        Assert.StartsWith(Path.Combine(root, profileA.Id), aPath, StringComparison.OrdinalIgnoreCase);
        Assert.Throws<InvalidOperationException>(() => store.GetGameplayStatisticsPath(profileA.Id, saveB));

        var reopened = new GizmoProfileStore(root);
        Assert.Equal(aPath, reopened.GetGameplayStatisticsPath(profileA.Id, saveA));
    }

    [Fact]
    public void NewProfileStartsFreshWithoutInheritingInstallSaveThenRestoresItAfterCapture()
    {
        string game = CreateGame("new-profile-game", ValidSave(0x51));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profile = store.CreateProfile("Fresh profile", Path.Combine(game, GameInstallLocation.ExecutableName));
        string target = Path.Combine(game, "Save", "save.dat");
        byte[] original = File.ReadAllBytes(target);

        ProfileSavePreparation result = store.PrepareLaunch(profile.Id);

        Assert.True(result.Success, result.Message);
        Assert.False(File.Exists(target));
        Assert.NotNull(result.BackupPath);
        Assert.Equal(original, File.ReadAllBytes(result.BackupPath!));
        Assert.Equal(profile.Id, store.PendingCapture?.ProfileId);

        byte[] freshProgress = ValidSave(0x52);
        File.WriteAllBytes(target, freshProgress);
        Assert.NotNull(store.CaptureAfterExit(profile.Id, target));

        Assert.Equal(original, File.ReadAllBytes(target));
        var profileSave = Assert.Single(store.GetSaves(profile.Id));
        Assert.Equal(freshProgress, File.ReadAllBytes(store.GetSavePath(profile.Id, profileSave.Id)!));
        Assert.Null(store.PendingCapture);
    }

    [Fact]
    public void FailedFreshLaunchRestoresInstallSaveWhenNoNewGameSaveWasWritten()
    {
        string game = CreateGame("fresh-launch-rollback", ValidSave(0x53));
        string target = Path.Combine(game, "Save", "save.dat");
        byte[] original = File.ReadAllBytes(target);
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profile = store.CreateProfile("Fresh profile", Path.Combine(game, GameInstallLocation.ExecutableName));

        ProfileSavePreparation prepared = store.PrepareLaunch(profile.Id);
        Assert.True(prepared.Success, prepared.Message);
        Assert.False(File.Exists(target));

        ProfileSavePreparation rolledBack = store.RollbackPreparedLaunch(prepared);

        Assert.True(rolledBack.Success, rolledBack.Message);
        Assert.Equal(original, File.ReadAllBytes(target));
        Assert.Empty(store.GetSaves(profile.Id));
        Assert.Null(store.PendingCapture);
    }

    [Fact]
    public void FreshLaunchRecoveryAfterStoreReloadCapturesProfileAndRestoresInstallSave()
    {
        string game = CreateGame("fresh-launch-recovery", ValidSave(0x54));
        string target = Path.Combine(game, "Save", "save.dat");
        byte[] original = File.ReadAllBytes(target);
        string profileRoot = Path.Combine(_root, "profiles");
        var store = new GizmoProfileStore(profileRoot);
        var profile = store.CreateProfile("Fresh profile", Path.Combine(game, GameInstallLocation.ExecutableName));
        Assert.True(store.PrepareLaunch(profile.Id).Success);
        byte[] freshProgress = ValidSave(0x55);
        File.WriteAllBytes(target, freshProgress);

        var reopened = new GizmoProfileStore(profileRoot);
        Assert.NotNull(reopened.PendingCapture);
        Assert.NotNull(reopened.CaptureAfterExit(profile.Id, target));

        Assert.Equal(original, File.ReadAllBytes(target));
        var captured = Assert.Single(reopened.GetSaves(profile.Id));
        Assert.Equal(freshProgress, File.ReadAllBytes(reopened.GetSavePath(profile.Id, captured.Id)!));
        Assert.Null(reopened.PendingCapture);
    }

    [Fact]
    public void FreshLaunchRecoveryDoesNotImportOriginalSaveIfProcessNeverRemovedIt()
    {
        string game = CreateGame("fresh-launch-before-remove", ValidSave(0x57));
        string target = Path.Combine(game, "Save", "save.dat");
        byte[] original = File.ReadAllBytes(target);
        string profileRoot = Path.Combine(_root, "profiles");
        var store = new GizmoProfileStore(profileRoot);
        var profile = store.CreateProfile("Fresh profile", Path.Combine(game, GameInstallLocation.ExecutableName));
        Assert.True(store.PrepareLaunch(profile.Id).Success);

        // Model an interruption after the journal is durable but before the file is removed.
        File.WriteAllBytes(target, original);
        var reopened = new GizmoProfileStore(profileRoot);

        Assert.Null(reopened.CaptureAfterExit(profile.Id, target));
        Assert.Equal(original, File.ReadAllBytes(target));
        Assert.Empty(reopened.GetSaves(profile.Id));
        Assert.Null(reopened.PendingCapture);
    }

    [Fact]
    public void NewProfileCanStartWithoutASaveAndOwnItsFirstProgress()
    {
        string game = CreateGameWithoutSave("fresh-first-progress");
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var player = store.CreateProfile("Fresh practice", launcher);
        var other = store.CreateProfile("Second player", launcher);
        string target = Path.Combine(game, "Save", "save.dat");

        var prep = store.PrepareLaunch(player.Id);
        Assert.True(prep.Success, prep.Message);
        Assert.False(File.Exists(target));
        byte[] progress = ValidSave(0x56);
        File.WriteAllBytes(target, progress);
        Assert.NotNull(store.CaptureAfterExit(player.Id, target));

        var firstSave = Assert.Single(store.GetSaves(player.Id));
        Assert.Equal(progress, File.ReadAllBytes(store.GetSavePath(player.Id, firstSave.Id)!));
        Assert.Empty(store.GetSaves(other.Id));
        ProfileSavePreparation otherPrep = store.PrepareLaunch(other.Id);
        Assert.True(otherPrep.Success, otherPrep.Message);
        Assert.False(File.Exists(target));
        byte[] otherProgress = ValidSave(0x58);
        File.WriteAllBytes(target, otherProgress);
        Assert.NotNull(store.CaptureAfterExit(other.Id, target));
        Assert.Equal(progress, File.ReadAllBytes(target));
        var secondSave = Assert.Single(store.GetSaves(other.Id));
        Assert.Equal(otherProgress, File.ReadAllBytes(store.GetSavePath(other.Id, secondSave.Id)!));
    }

    [Fact]
    public void StagingToDisposableFixtureIsValidatedAndCanBeRolledBackExactly()
    {
        byte[] original = ValidSave(0x61);
        byte[] profileSave = ValidSave(0x72);
        string game = CreateGame("disposable-game", original);
        string importedSave = WriteSave("selected-save.dat", profileSave);
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profile = store.CreateProfile("Disposable test", Path.Combine(game, GameInstallLocation.ExecutableName), importedSave);

        ProfileSavePreparation staged = store.PrepareLaunch(profile.Id);

        Assert.True(staged.Success, staged.Message);
        Assert.Equal(profileSave, File.ReadAllBytes(Path.Combine(game, "Save", "save.dat")));
        Assert.NotNull(staged.BackupPath);
        Assert.Equal(original, File.ReadAllBytes(staged.BackupPath!));
        Assert.Equal(profile.Id, store.PendingCapture?.ProfileId);

        ProfileSavePreparation rolledBack = store.RollbackPreparedLaunch(staged);

        Assert.True(rolledBack.Success, rolledBack.Message);
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(game, "Save", "save.dat")));
        Assert.Null(store.PendingCapture);
        Assert.True(File.Exists(staged.BackupPath));
    }

    [Fact]
    public void RollbackRemovesOnlyTheProfileSaveWhenFixtureHadNoOriginalSave()
    {
        string game = CreateGameWithoutSave("empty-disposable-game");
        string importedSave = WriteSave("selected-no-original.dat", ValidSave(0x73));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profile = store.CreateProfile("Disposable test", Path.Combine(game, GameInstallLocation.ExecutableName), importedSave);

        ProfileSavePreparation staged = store.PrepareLaunch(profile.Id);
        Assert.True(staged.Success, staged.Message);
        Assert.True(File.Exists(staged.GameSavePath));
        Assert.Null(staged.BackupPath);

        ProfileSavePreparation rolledBack = store.RollbackPreparedLaunch(staged);

        Assert.True(rolledBack.Success, rolledBack.Message);
        Assert.False(File.Exists(staged.GameSavePath));
        Assert.Null(store.PendingCapture);
    }

    [Fact]
    public void RollbackPreservesAChangedGameSaveInsteadOfDiscardingGameWrites()
    {
        string original = Path.Combine(_root, "original.dat");
        string game = CreateGame("changed-after-stage", ValidSave(0x74));
        string target = Path.Combine(game, "Save", "save.dat");
        string importedSave = WriteSave("selected-before-game-write.dat", ValidSave(0x75));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profile = store.CreateProfile("Disposable test", Path.Combine(game, GameInstallLocation.ExecutableName), importedSave);
        File.WriteAllBytes(original, File.ReadAllBytes(target));

        ProfileSavePreparation staged = store.PrepareLaunch(profile.Id);
        Assert.True(staged.Success, staged.Message);
        byte[] gameWrite = ValidSave(0x76);
        File.WriteAllBytes(target, gameWrite);

        ProfileSavePreparation rolledBack = store.RollbackPreparedLaunch(staged);

        Assert.False(rolledBack.Success);
        Assert.Contains("changed since launch preparation", rolledBack.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(gameWrite, File.ReadAllBytes(target));
        Assert.Equal(File.ReadAllBytes(original), File.ReadAllBytes(staged.BackupPath!));
    }

    [Fact]
    public void NormalExitCapturesProgressOnlyIntoTheLaunchedProfile()
    {
        string game = CreateGame("capture-after-exit", ValidSave(0x77));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string initialSave = WriteSave("profile-start.dat", ValidSave(0x78));
        string otherSave = WriteSave("other-profile-start.dat", ValidSave(0x79));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var selectedProfile = store.CreateProfile("Selected", launcher, initialSave);
        var otherProfile = store.CreateProfile("Other", launcher, otherSave);
        string gameSave = Path.Combine(game, "Save", "save.dat");

        ProfileSavePreparation staged = store.PrepareLaunch(selectedProfile.Id);
        Assert.True(staged.Success, staged.Message);
        byte[] progressedSave = ValidSave(0x7A);
        File.WriteAllBytes(gameSave, progressedSave);

        string? capturedName = store.CaptureAfterExit(selectedProfile.Id, gameSave);

        Assert.NotNull(capturedName);
        Assert.Equal(2, store.GetSaves(selectedProfile.Id).Count);
        Assert.Single(store.GetSaves(otherProfile.Id));
        Assert.Null(store.PendingCapture);
        string? capturedPath = store.GetSaves(selectedProfile.Id)
            .Select(save => store.GetSavePath(selectedProfile.Id, save.Id))
            .Single(path => path is not null && File.ReadAllBytes(path).SequenceEqual(progressedSave));
        Assert.NotNull(capturedPath);
    }

    [Fact]
    public void ExitCannotCaptureANonOwningProfileOrAnUnexpectedSavePath()
    {
        string game = CreateGame("capture-owner", ValidSave(0x70));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var owner = store.CreateProfile("Owner", launcher, WriteSave("owner-seed.dat", ValidSave(0x71)));
        var other = store.CreateProfile("Other", launcher, WriteSave("other-seed.dat", ValidSave(0x72)));
        string target = Path.Combine(game, "Save", "save.dat");
        Assert.True(store.PrepareLaunch(owner.Id).Success);
        File.WriteAllBytes(target, ValidSave(0x73));
        string unexpected = WriteSave("unexpected.dat", ValidSave(0x74));

        Assert.Null(store.CaptureAfterExit(other.Id, target));
        Assert.Null(store.CaptureAfterExit(owner.Id, unexpected));
        Assert.Single(store.GetSaves(other.Id));
        Assert.Single(store.GetSaves(owner.Id));
        Assert.Equal(owner.Id, store.PendingCapture?.ProfileId);
        Assert.NotNull(store.CaptureAfterExit(owner.Id, target));
        Assert.Null(store.PendingCapture);
    }

    [Fact]
    public void ExitingWithoutSavingClearsPendingCaptureAcrossRestart()
    {
        string game = CreateGameWithoutSave("no-save-after-exit");
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string profiles = Path.Combine(_root, "profiles");
        var store = new GizmoProfileStore(profiles);
        var owner = store.EnsureDefaultProfile(launcher, null);
        string target = Path.Combine(game, "Save", "save.dat");
        Assert.True(store.PrepareLaunch(owner.Id).Success);
        Assert.NotNull(store.PendingCapture);
        Assert.Null(store.CaptureAfterExit(owner.Id, target));

        var reopened = new GizmoProfileStore(profiles);
        Assert.Null(reopened.PendingCapture);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.WriteAllBytes(target, ValidSave(0x75));
        Assert.Null(reopened.CaptureAfterExit(owner.Id, target));
        Assert.Empty(reopened.GetSaves(owner.Id));
    }

    [Fact]
    public void FailedLaunchWithoutStagedSaveCancelsCaptureWithoutTouchingInstallSave()
    {
        byte[] original = ValidSave(0x78);
        string game = CreateGame("fallback-rollback", original);
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var owner = store.EnsureDefaultProfile(launcher, null);
        var preparation = store.PrepareLaunch(owner.Id);
        Assert.True(preparation.Success, preparation.Message);
        Assert.Null(preparation.SnapshotId);
        Assert.NotNull(store.PendingCapture);

        var rollback = store.RollbackPreparedLaunch(preparation);
        Assert.True(rollback.Success, rollback.Message);
        Assert.Null(store.PendingCapture);
        Assert.Equal(original, File.ReadAllBytes(Path.Combine(game, "Save", "save.dat")));
        Assert.Empty(store.GetSaves(owner.Id));
    }

    [Fact]
    public void InvalidExistingGameSaveIsRejectedWithoutBeingOverwritten()
    {
        string game = CreateGame("invalid-target", ValidSave(0x81));
        string target = Path.Combine(game, "Save", "save.dat");
        byte[] invalid = [1, 3, 3, 7];
        File.WriteAllBytes(target, invalid);
        string importedSave = WriteSave("valid-source.dat", ValidSave(0x82));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profile = store.CreateProfile("Disposable test", Path.Combine(game, GameInstallLocation.ExecutableName), importedSave);

        ProfileSavePreparation result = store.PrepareLaunch(profile.Id);

        Assert.False(result.Success);
        Assert.Contains("existing game save", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(invalid, File.ReadAllBytes(target));
        Assert.Null(store.PendingCapture);
    }

    [Fact]
    public void ProfileSwitchIsRejectedWhileGameIsRunning()
    {
        string game = CreateGame("switch-guard", ValidSave(0x91));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var first = store.EnsureDefaultProfile(Path.Combine(game, GameInstallLocation.ExecutableName), null);
        var second = store.CreateProfile("Other", Path.Combine(game, GameInstallLocation.ExecutableName));

        Assert.Throws<InvalidOperationException>(() => store.SetActiveProfile(second.Id, gameRunning: true));
        Assert.Equal(first.Id, store.ActiveProfile?.Id);

        store.SetActiveProfile(second.Id, gameRunning: false);
        Assert.Equal(second.Id, store.ActiveProfile?.Id);
    }

    [Fact]
    public void ProfileSwitchCapturesOutgoingSaveAndStagesIncomingSaveImmediately()
    {
        string game = CreateGame("profile-switch-save", ValidSave(0x92));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string gameSavePath = Path.Combine(game, "Save", "save.dat");
        string seedB = WriteSave("profile-switch-b.dat", ValidSave(0x93));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var profileA = store.EnsureDefaultProfile(launcher, null);
        var profileB = store.CreateProfile("Practice B", launcher, seedB);
        byte[] changedA = ValidSave(0x94);
        File.WriteAllBytes(gameSavePath, changedA);

        ProfileSaveSwitchResult toB = store.SwitchProfileAndStageSave(profileB.Id, gameRunning: false);

        Assert.True(toB.Success, toB.Message);
        Assert.Equal(profileB.Id, store.ActiveProfile?.Id);
        Assert.Equal(ValidSave(0x93), File.ReadAllBytes(gameSavePath));
        Assert.Null(store.PendingCapture);
        GizmoSaveSnapshot aCopy = Assert.Single(store.GetSaves(profileA.Id), save =>
            File.ReadAllBytes(store.GetSavePath(profileA.Id, save.Id)!).SequenceEqual(changedA));

        Assert.True(store.PrepareLaunch(profileB.Id).Success);
        byte[] changedB = ValidSave(0x95);
        File.WriteAllBytes(gameSavePath, changedB);
        Assert.NotNull(store.CaptureAfterExit(profileB.Id, gameSavePath));

        ProfileSaveSwitchResult backToA = store.SwitchProfileAndStageSave(profileA.Id, gameRunning: false);

        Assert.True(backToA.Success, backToA.Message);
        Assert.Equal(profileA.Id, store.ActiveProfile?.Id);
        Assert.Equal(changedA, File.ReadAllBytes(gameSavePath));
        GizmoSaveSnapshot bCopy = Assert.Single(store.GetSaves(profileB.Id), save =>
            File.ReadAllBytes(store.GetSavePath(profileB.Id, save.Id)!).SequenceEqual(changedB));
        Assert.Equal(changedA, File.ReadAllBytes(store.GetSavePath(profileA.Id, aCopy.Id)!));
        Assert.Equal(changedB, File.ReadAllBytes(store.GetSavePath(profileB.Id, bCopy.Id)!));
        Assert.Null(store.PendingCapture);
    }

    [Fact]
    public void ProfileWithoutCustomLauncherUsesSharedLauncherWithoutPersistingOne()
    {
        string game = CreateGame("profile-shared-launcher", ValidSave(0xA4));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string incoming = WriteSave("profile-shared-incoming.dat", ValidSave(0xA5));
        var store = new GizmoProfileStore(Path.Combine(_root, "shared-launcher-profiles"));
        var current = store.EnsureDefaultProfile(launcher, null);
        var target = store.CreateProfile("Shared path profile", launcherPath: null, seedSavePath: incoming);

        ProfileSaveSwitchResult switched = store.SwitchProfileAndStageSave(target.Id,
            gameRunning: false, sharedLauncherPath: launcher);

        Assert.True(switched.Success, switched.Message);
        Assert.Equal(target.Id, store.ActiveProfile?.Id);
        Assert.Equal(ValidSave(0xA5), File.ReadAllBytes(Path.Combine(game, "Save", "save.dat")));
        Assert.Equal("", Assert.Single(store.Profiles, profile => profile.Id == target.Id).LauncherPath);
        Assert.True(store.ValidateLaunchPreparation(target.Id, launcher).Success);
        Assert.True(store.PrepareLaunch(target.Id, launcher).Success);
        Assert.Equal(launcher, Assert.Single(store.Profiles, profile => profile.Id == current.Id).LauncherPath);
    }

    [Fact]
    public void ProfileSwitchWithUnsavedFreshProfileDoesNotReplaceInstallSaveUntilLaunch()
    {
        string game = CreateGame("profile-switch-fresh", ValidSave(0x96));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string gameSavePath = Path.Combine(game, "Save", "save.dat");
        byte[] existingSave = File.ReadAllBytes(gameSavePath);
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        _ = store.EnsureDefaultProfile(launcher, null);
        var fresh = store.CreateProfile("Fresh run", launcher);

        ProfileSaveSwitchResult switched = store.SwitchProfileAndStageSave(fresh.Id, gameRunning: false);

        Assert.True(switched.Success, switched.Message);
        Assert.Equal(fresh.Id, store.ActiveProfile?.Id);
        Assert.Equal(existingSave, File.ReadAllBytes(gameSavePath));
        Assert.Null(store.PendingCapture);

        ProfileSavePreparation launch = store.PrepareLaunch(fresh.Id);
        Assert.True(launch.Success, launch.Message);
        Assert.False(File.Exists(gameSavePath));
        Assert.Equal(existingSave, File.ReadAllBytes(launch.BackupPath!));
    }

    [Fact]
    public void FreshProfileNeverCapturesThePreviousInstallSaveOnAnIdleSwitch()
    {
        byte[] original = ValidSave(0xB0);
        byte[] freshProgress = ValidSave(0xB1);
        string game = CreateGame("fresh-profile-idle-switch", original);
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string gameSavePath = Path.Combine(game, "Save", "save.dat");
        string profileRoot = Path.Combine(_root, "fresh-idle-profiles");
        var store = new GizmoProfileStore(profileRoot);
        var previous = store.EnsureDefaultProfile(launcher, gameSavePath);
        var fresh = store.CreateProfile("Fresh", launcher);

        Assert.True(store.SwitchProfileAndStageSave(fresh.Id, gameRunning: false).Success);
        Assert.Null(store.CaptureCurrentGameSave(fresh.Id, gameSavePath));
        Assert.True(store.SwitchProfileAndStageSave(previous.Id, gameRunning: false).Success);
        Assert.Empty(store.GetSaves(fresh.Id));
        Assert.Equal(original, File.ReadAllBytes(gameSavePath));

        Assert.True(store.SwitchProfileAndStageSave(fresh.Id, gameRunning: false).Success);
        Assert.True(store.PrepareLaunch(fresh.Id).Success);
        File.WriteAllBytes(gameSavePath, freshProgress);
        Assert.NotNull(store.CaptureAfterExit(fresh.Id, gameSavePath));
        Assert.Equal(original, File.ReadAllBytes(gameSavePath));

        store = new GizmoProfileStore(profileRoot);
        Assert.Null(store.CaptureCurrentGameSave(fresh.Id, gameSavePath));
        Assert.True(store.SwitchProfileAndStageSave(previous.Id, gameRunning: false).Success);
        var ownedSave = Assert.Single(store.GetSaves(fresh.Id));
        Assert.Equal(freshProgress, File.ReadAllBytes(store.GetSavePath(fresh.Id, ownedSave.Id)!));

        Assert.True(store.SwitchProfileAndStageSave(fresh.Id, gameRunning: false).Success);
        Assert.Equal(freshProgress, File.ReadAllBytes(gameSavePath));
        Assert.NotNull(store.CaptureCurrentGameSave(fresh.Id, gameSavePath));
    }

    [Theory]
    [InlineData(0xB2, false)]
    [InlineData(0xB3, true)]
    [InlineData(0xB4, false)]
    public void InterruptedSelectedSaveStageCapturesOnlyTheVerifiedSnapshot(int installedMarker, bool shouldCapture)
    {
        string game = CreateGame("interrupted-selected-stage", ValidSave(0xB2));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string gameSave = Path.Combine(game, "Save", "save.dat");
        string profileRoot = Path.Combine(_root, "interrupted-stage-profiles");
        var store = new GizmoProfileStore(profileRoot);
        var incoming = store.CreateProfile("Incoming", launcher, WriteSave("incoming.dat", ValidSave(0xB3)));
        Assert.True(store.PrepareLaunch(incoming.Id).Success);
        var snapshot = Assert.Single(store.GetSaves(incoming.Id));
        Assert.False(store.PrepareLaunch(incoming.Id).Success);

        // Restore the durable intent to model a stop before staging was committed.
        string catalogPath = Path.Combine(profileRoot, "profiles.json");
        JsonNode catalog = JsonNode.Parse(File.ReadAllText(catalogPath))!;
        catalog["PendingCaptureUncommittedStageSha256"] = snapshot.Sha256;
        File.WriteAllText(catalogPath, catalog.ToJsonString());
        byte[] installed = ValidSave((byte)installedMarker);
        File.WriteAllBytes(gameSave, installed);

        var reopened = new GizmoProfileStore(profileRoot);
        Assert.Equal(shouldCapture, reopened.CaptureAfterExit(incoming.Id, gameSave) is not null);
        Assert.Null(reopened.PendingCapture);
        Assert.Equal(installed, File.ReadAllBytes(gameSave));
        Assert.Equal(snapshot.Id, Assert.Single(reopened.GetSaves(incoming.Id)).Id);
        if (!shouldCapture) Assert.Null(reopened.CaptureCurrentGameSave(incoming.Id, gameSave));
    }

    [Fact]
    public void ProfileSwitchRejectsCorruptIncomingSnapshotWithoutChangingActiveSave()
    {
        string game = CreateGame("profile-switch-corrupt", ValidSave(0x97));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string gameSavePath = Path.Combine(game, "Save", "save.dat");
        byte[] currentSave = File.ReadAllBytes(gameSavePath);
        string imported = WriteSave("profile-switch-valid.dat", ValidSave(0x98));
        var store = new GizmoProfileStore(Path.Combine(_root, "profiles"));
        var current = store.EnsureDefaultProfile(launcher, null);
        var target = store.CreateProfile("Corrupt target", launcher, imported);
        string targetSnapshot = store.GetSavePath(target.Id, store.GetSaves(target.Id).Single().Id)!;
        File.WriteAllBytes(targetSnapshot, [1, 3, 3, 7]);

        ProfileSaveSwitchResult switched = store.SwitchProfileAndStageSave(target.Id, gameRunning: false);

        Assert.False(switched.Success);
        Assert.Equal(current.Id, store.ActiveProfile?.Id);
        Assert.Equal(currentSave, File.ReadAllBytes(gameSavePath));
        Assert.Null(store.PendingCapture);
    }

    [Fact]
    public void LegacySchemaOneProfileKeepsStoredDataWithoutRewritingNativeSettings()
    {
        Directory.CreateDirectory(_root);
        string game = CreateGame("legacy-game", ValidSave(0xA1));
        string launcher = Path.Combine(game, GameInstallLocation.ExecutableName);
        string catalog = JsonSerializer.Serialize(new
        {
            SchemaVersion = 1,
            ActiveProfileId = "legacy",
            PendingCaptureProfileId = "",
            PendingCaptureGameSavePath = "",
            Profiles = new[]
            {
                new
                {
                    Id = "legacy", Name = "Default", LauncherPath = launcher,
                    SelectedSaveId = (string?)null,
                    Saves = Array.Empty<object>(),
                    Settings = new Dictionary<string, string>
                    {
                        ["displayDraft"] = "{\"resolution\":1280}",
                        ["gameRegistry"] = "{\"Values\":{\"resolution\":4}}"
                    }
                }
            }
        });
        File.WriteAllText(Path.Combine(_root, "profiles.json"), catalog);

        var store = new GizmoProfileStore(_root);

        Assert.Equal("legacy", store.EnsureDefaultProfile(launcher, null).Id);
        Assert.Equal("{\"resolution\":1280}", store.GetSettingJson("legacy", "displayDraft"));
        Assert.Equal("{\"Values\":{\"resolution\":4}}", store.GetSettingJson("legacy", "gameRegistry"));
        Assert.True(store.PrepareLaunch("legacy").Success);
        Assert.Equal(ValidSave(0xA1), File.ReadAllBytes(Path.Combine(game, "Save", "save.dat")));
    }

    private string CreateGame(string name, byte[] save)
    {
        string game = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(game, "Save"));
        File.WriteAllBytes(Path.Combine(game, GameInstallLocation.ExecutableName), [0x4D, 0x5A]);
        File.WriteAllBytes(Path.Combine(game, "Save", "save.dat"), save);
        return game;
    }

    private string CreateGameWithoutSave(string name)
    {
        string game = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.Combine(game, "Save"));
        File.WriteAllBytes(Path.Combine(game, GameInstallLocation.ExecutableName), [0x4D, 0x5A]);
        return game;
    }

    private string WriteSave(string name, byte[] bytes)
    {
        string path = Path.Combine(_root, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] ValidSave(byte marker)
    {
        byte[] bytes = new byte[PcSaveContainerReader.ExpectedLength];
        int slotHeader = PcSaveContainerReader.PrefixLength;
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(slotHeader), marker);
        bytes[slotHeader + PcSaveContainerReader.SlotHeaderLength - 4] = 0;
        bytes[slotHeader + PcSaveContainerReader.SlotHeaderLength - 4 + 3] = marker;
        return bytes;
    }

    private sealed record StoredDisplayDraft(int Width, int Height, bool VSync);
}
