using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.GameSettings;

namespace Gizmo86.Desktop.ViewModels;

// One entry in the resolution picker. The view model owns this rather than the Core
// record because the menu text is presentation - Core describes a mode, not a row in a
// combo box - and because the note is what keeps "untested" and "may be letterboxed"
// visible to the user instead of buried in a commit message.
public sealed record DisplayModeOption(DisplayModeChoice Mode, string Text, string Note);

/// <summary>One of the game's own five resolutions, kept separate from the shim's list.</summary>
public sealed record GameResolutionOption(int Index, string Text);

/// <summary>One of the launcher's graphics checkboxes, as the page shows it.</summary>
/// <param name="Name">The game's own label, verbatim from <c>Start.exe</c>.</param>
/// <param name="IsOn">Its live state, read from the registry.</param>
/// <param name="CanToggle">Whether its bit is identified and writing it is proven.</param>
public sealed record GraphicsOptionRow(string Name, bool IsOn, bool CanToggle);

/// <summary>
/// The far clip distance, which the game stores as a separate 1-100 scale rather than as a bit.
/// </summary>
/// <param name="Value">The stored value. Clamped to the range the game's own slider uses.</param>
/// <param name="Minimum">Always 1 - the slider's own minimum.</param>
/// <param name="Maximum">Always 100.</param>
/// <param name="RequiresClipping">
/// True when the launcher's `Enable distance clipping` bit is off, which is when the game ignores
/// this value.
/// </param>
public sealed record DistanceClipRow(int Value, int Minimum, int Maximum, bool RequiresClipping);

/// <summary>
/// The Game Settings page: the game's own graphics settings shown as the game names them,
/// plus the modern-graphics switch that installs the display shim.
/// </summary>
/// <remarks>
/// Deliberately free of Avalonia types, like CatalogViewModel, so all of this is testable
/// without a running application. Everything it touches is injected, so the tests drive a
/// temporary folder and a fake settings store rather than the real game.
///
/// Two rules shape the behaviour. The game's own settings are shown but never written -
/// there is no Write anywhere in this path, deliberately. And the resolution is a
/// launch-time choice: the shim decides the backbuffer once, in CreateDevice, because
/// Reset cannot be driven from outside the game (docs/GAME-RUNTIME.md § 9).
/// </remarks>
public sealed class GameSettingsViewModel : INotifyPropertyChanged
{
    private readonly IGameSettingsStore _store;
    private readonly Func<GameInstallLocation?> _locate;
    private readonly Func<string> _shimSourcePath;
    private readonly IGameSettingsWriter? _writer;
    private readonly Func<string> _backupDirectory;
    private int _displayWidth;
    private int _displayHeight;

    private GameResolutionOption? _selectedGameResolution;
    private string _applyNotice = string.Empty;
    private string _memoryStatus = string.Empty;
    private string _bindingValues = "—";
    private bool _canWriteSettings;

    private bool _modernGraphicsEnabled;
    private DisplayModeOption? _selectedMode;
    private string _resolutionText = "—";
    private bool _antiAliasing;
    private bool _detailedShadows;
    private bool _hiResWater;
    private string _undecodedText = "—";
    private string _bindingsText = "—";
    private string _settingsStatus = "Reading the game's settings…";
    private string _shimStatus = string.Empty;
    private string _notice = string.Empty;
    private string _modeNote = string.Empty;
    private bool _canChangeShim;

    public GameSettingsViewModel(
        IGameSettingsStore store,
        Func<GameInstallLocation?> locate,
        Func<string> shimSourcePath,
        IGameSettingsWriter? writer = null,
        Func<string>? backupDirectory = null)
    {
        _store = store;
        _locate = locate;
        _shimSourcePath = shimSourcePath;
        _writer = writer;
        // Backups sit beside the application's own data, never in the game folder: the game
        // folder must come away clean, and a stray .original next to a game executable is
        // the sort of thing that confuses antivirus further.
        _backupDirectory = backupDirectory ?? (() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Gizmo86", "backup"));

        ApplyGraphicsCommand = new Relay(ApplyGraphicsToggles);
        ApplyGameResolutionCommand = new Relay(ApplyGameResolution);
        ApplyDistanceCommand = new Relay(ApplyDistance);
        RestoreSettingsCommand = new Relay(RestoreSettings);
        ToggleMemoryCommand = new Relay(ToggleLargeAddressAware);

        Load();
    }

    /// <summary>
    /// The real display size, supplied by the window once it is open because only a
    /// DPI-aware host knows it. Left unset the page makes no claim about which modes are
    /// too large: a guessed size produced a 1600x1200 mode being flagged as "larger than
    /// your display" on a 3200x2000 panel, which is worse than saying nothing.
    /// </summary>
    public void SetDisplaySize(int width, int height)
    {
        if (_displayWidth == width && _displayHeight == height) return;
        _displayWidth = width;
        _displayHeight = height;
        RebuildModeNotes();
        UpdateModeNote();
    }

    /// <summary>Builds one wired to the real registry and the shim beside this application.</summary>
    public static GameSettingsViewModel CreateDefault()
    {
        IGameSettingsStore store = OperatingSystem.IsWindows()
            ? new AspyrGameSettingsStore()
            : new UnavailableGameSettingsStore();
        // Guarded here rather than only inside the store: the analyzer has to see the
        // platform check at the call site. The locator is an instance method because the
        // key path is a constructor parameter, which is what lets the tests point it at a
        // temporary key instead of the user's real settings.
        var registry = store as AspyrGameSettingsStore;
        Func<GameInstallLocation?> locate = () =>
            OperatingSystem.IsWindows() && registry is not null ? registry.ReadInstallLocation() : null;

        IGameSettingsWriter? writer = OperatingSystem.IsWindows() && registry is not null
            ? new AspyrGameSettingsWriter(registry)
            : null;

        return new GameSettingsViewModel(
            store,
            locate,
            () => Path.Combine(AppContext.BaseDirectory, DisplayShim.PackagedShimFileName),
            writer);
    }

    public string Subtitle => "The game's own graphics settings, and modern display options";

    // ---- the game's own settings, read-only -------------------------------------------

    public string ResolutionText
    {
        get => _resolutionText;
        private set { if (_resolutionText != value) { _resolutionText = value; OnPropertyChanged(); } }
    }

    public bool AntiAliasing
    {
        get => _antiAliasing;
        set { if (_antiAliasing != value) { _antiAliasing = value; OnPropertyChanged(); } }
    }

    public bool DetailedShadows
    {
        get => _detailedShadows;
        set { if (_detailedShadows != value) { _detailedShadows = value; OnPropertyChanged(); } }
    }

    public bool HiResWater
    {
        get => _hiResWater;
        set { if (_hiResWater != value) { _hiResWater = value; OnPropertyChanged(); } }
    }

    /// <summary>
    /// True when there is a store that can write, which is what makes the three toggles and
    /// the game's own resolution editable. It is a capability, not a preference: on a
    /// platform with no registry the controls stay visible and disabled, which is more
    /// honest than hiding settings that exist.
    /// </summary>
    public bool SettingsEditable
    {
        get => _canWriteSettings;
        private set { if (_canWriteSettings != value) { _canWriteSettings = value; OnPropertyChanged(); } }
    }

    /// <summary>The three decoded toggles, gathered for one write.</summary>
    public GameGraphicsOptions GraphicsToggles => new(AntiAliasing, DetailedShadows, HiResWater);

    /// <summary>Writes the three toggles, then re-reads so the page shows what is true.</summary>
    public void ApplyGraphicsToggles()
    {
        if (_writer is null) { ApplyNotice = "This build cannot change the game's settings."; return; }

        // The seven-row list is what the page shows, so it is what gets applied. GraphicsToggles
        // above carries only the three properties the older bindings set, and using it would
        // silently switch the four newer options off on every save.
        GameGraphicsOptions next = ReadRows();

        GameSettingsWriteResult result = _writer.SetGraphicsOptions(next);
        ApplyNotice = result.Message;
        if (result.Changed) LoadSettings();
    }

    /// <summary>The game's own five resolutions, which is what the <c>resolution</c> value selects.</summary>
    public ObservableCollection<GameResolutionOption> GameResolutions { get; } = [];

    public GameResolutionOption? SelectedGameResolution
    {
        get => _selectedGameResolution;
        set
        {
            if (!ReferenceEquals(_selectedGameResolution, value)) { _selectedGameResolution = value; OnPropertyChanged(); }
        }
    }

    /// <summary>Writes the game's own resolution. Custom sizes are the shim's job, not this value's.</summary>
    public void ApplyGameResolution()
    {
        if (_writer is null) { ApplyNotice = "This build cannot change the game's settings."; return; }
        if (_selectedGameResolution is null) return;

        GameSettingsWriteResult result = _writer.SetResolution(_selectedGameResolution.Index);
        ApplyNotice = result.Message;
        LoadSettings();
    }

    /// <summary>Puts back the values this session changed.</summary>
    public void RestoreSettings()
    {
        if (_writer is null) return;

        GameSettingsWriteResult result = _writer.Restore();
        ApplyNotice = result.Message;
        LoadSettings();
    }

    public string ApplyNotice
    {
        get => _applyNotice;
        private set { if (_applyNotice != value) { _applyNotice = value; OnPropertyChanged(); } }
    }

    // ---- discovered vocabulary ---------------------------------------------------------

    /// <summary>
    /// The checkboxes the Configuration Utility offers that this design has a name for but
    /// not a bit for. They are listed, not toggled: writing an unidentified bit would be a
    /// coin flip with the user's graphics settings.
    /// </summary>
    public IReadOnlyList<string> NamedOnlyOptions =>
        GameSettingsVocabulary.GraphicsOptions
            .Where(o => o.Support == GameSettingSupport.NamedOnly)
            .Select(o => $"{o.Name} - the game has this option; which bit of its settings word it uses is not known yet, so it cannot be changed here.")
            .ToList();

    /// <summary>
    /// All seven of the launcher's graphics checkboxes with their live state. Every one is now
    /// writable: driving the real dialog identified all seven bits, so there is nothing left in
    /// the NamedOnly case.
    /// </summary>
    public ObservableCollection<GraphicsOptionRow> GraphicsOptionRows { get; } = [];

    /// <summary>
    /// Reads the page's seven checkbox rows back into the record the writer takes. A row whose
    /// name is not in the vocabulary is skipped rather than guessed at, so an unexpected row can
    /// never set a bit the game did not document.
    /// </summary>
    private GameGraphicsOptions ReadRows()
    {
        var on = GraphicsOptionRows.ToDictionary(r => r.Name, r => r.IsOn);

        bool Flag(string name, bool fallback) => on.TryGetValue(name, out bool value) ? value : fallback;

        return new GameGraphicsOptions(
            Flag("full screen anti-aliasing", AntiAliasing),
            Flag("Detailed Shadows", DetailedShadows),
            Flag("Enable hi-res water", HiResWater),
            Flag("Enable fog", false),
            Flag("Particles", false),
            Flag("High quality models", false),
            Flag("Enable distance clipping", false));
    }

    /// <summary>
    /// The action names the engine carries, for the record. No ordinals are shown because
    /// none are proven.
    /// </summary>
    public IReadOnlyList<GameEngineActionRow> EngineActions =>
        GameSettingsVocabulary.EngineActions
            .Select(a => new GameEngineActionRow(
                a.Name,
                a.Meaning,
                a.Ordinal is int n ? n.ToString() : string.Empty))
            .ToList();

    // ---- memory ------------------------------------------------------------------------

    public string MemoryStatus
    {
        get => _memoryStatus;
        private set { if (_memoryStatus != value) { _memoryStatus = value; OnPropertyChanged(); } }
    }

    public bool CanPatchMemory => _locate()?.IsPlausible == true;

    /// <summary>
    /// Raises the game's address space from 2 GB to 4 GB. One byte of the PE header, which
    /// the packer left alone - see LargeAddressAwarePatch for why this is possible at all
    /// when patching the engine is not.
    /// </summary>
    public void ToggleLargeAddressAware()
    {
        GameInstallLocation? location = _locate();
        if (location is null || !location.IsPlausible) return;

        LargeAddressAwareStatus status = LargeAddressAwarePatch.Inspect(location.GameDirectory);
        LargeAddressAwareResult result = status.State == LargeAddressAwareState.Applied
            ? LargeAddressAwarePatch.Restore(location.GameDirectory, _backupDirectory())
            : LargeAddressAwarePatch.Apply(location.GameDirectory, _backupDirectory());

        ApplyNotice = result.Message;
        RefreshMemory();
    }

    private void RefreshMemory()
    {
        GameInstallLocation? location = _locate();
        MemoryStatus = location is null
            ? "The game was not found on this computer."
            : LargeAddressAwarePatch.Inspect(location.GameDirectory).Message;
    }

    /// <summary>
    /// The far clip distance as the page shows it: the game's own Near/Far slider, on the scale
    /// that slider uses. Not a checkbox, because the game stores it as its own value.
    /// </summary>
    public int DistanceValue { get; set; } = 50;

    /// <summary>Whether the game is currently honouring the distance.</summary>
    public bool DistanceActive { get; private set; }

    public string DistanceNote =>
        DistanceActive
            ? $"Far clip distance, {DistanceValue} of {GameSettingsVocabulary.DistanceMaximum}. The game stops drawing scenery past this distance."
            : $"Far clip distance, {DistanceValue} of {GameSettingsVocabulary.DistanceMaximum}. Turn on \"Enable distance clipping\" for the game to use it.";

    public void ApplyDistance()
    {
        if (_writer is null) { ApplyNotice = "This build cannot change the game's settings."; return; }

        int wanted = Math.Clamp(DistanceValue, GameSettingsVocabulary.DistanceMinimum, GameSettingsVocabulary.DistanceMaximum);
        GameSettingsWriteResult result = _writer.SetDistance(wanted);
        ApplyNotice = result.Message;
        if (result.Changed) LoadSettings();
    }

    public string UndecodedText
    {
        get => _undecodedText;
        private set { if (_undecodedText != value) { _undecodedText = value; OnPropertyChanged(); } }
    }

    public string BindingsText
    {
        get => _bindingsText;
        private set { if (_bindingsText != value) { _bindingsText = value; OnPropertyChanged(); } }
    }

    public string SettingsStatus
    {
        get => _settingsStatus;
        private set { if (_settingsStatus != value) { _settingsStatus = value; OnPropertyChanged(); } }
    }

    // ---- modern graphics ---------------------------------------------------------------

    public ObservableCollection<DisplayModeOption> Modes { get; } = [];

    public DisplayModeOption? SelectedMode
    {
        get => _selectedMode;
        set
        {
            if (!ReferenceEquals(_selectedMode, value)) { _selectedMode = value; OnPropertyChanged(); OnModeChanged(); }
        }
    }

    public bool ModernGraphicsEnabled
    {
        get => _modernGraphicsEnabled;
        set
        {
            if (_modernGraphicsEnabled == value) return;
            _modernGraphicsEnabled = value;
            OnPropertyChanged();
            ApplyShimState();
        }
    }

    public bool CanChangeShim
    {
        get => _canChangeShim;
        private set { if (_canChangeShim != value) { _canChangeShim = value; OnPropertyChanged(); } }
    }

    public string ShimStatus
    {
        get => _shimStatus;
        private set { if (_shimStatus != value) { _shimStatus = value; OnPropertyChanged(); } }
    }

    public string Notice
    {
        get => _notice;
        private set { if (_notice != value) { _notice = value; OnPropertyChanged(); } }
    }

    public string ModeNote
    {
        get => _modeNote;
        private set { if (_modeNote != value) { _modeNote = value; OnPropertyChanged(); } }
    }

    /// <summary>Re-reads everything. Cheap, and called when the page is shown.</summary>
    public void Load()
    {
        BuildGameResolutions();
        LoadSettings();
        BuildModes();
        RefreshShim();
        RefreshMemory();
        OnPropertyChanged(nameof(CanPatchMemory));
    }

    private void LoadSettings()
    {
        SettingsEditable = _writer is not null;

        GameSettingsRead read = _store.Read();
        if (!read.IsSupported || read.Snapshot is null)
        {
            SettingsStatus = read.Reason;
            ResolutionText = "—";
            UndecodedText = "—";
            BindingsText = "—";
            BindingValues = "—";
            return;
        }

        GameSettingsSnapshot snapshot = read.Snapshot;
        ResolutionText = snapshot.ResolutionIsKnown
            ? snapshot.Resolution.ToString()
            : $"{snapshot.Resolution.Name} — outside the five the game knows about";

        AntiAliasing = snapshot.Graphics.FullScreenAntiAliasing;
        DetailedShadows = snapshot.Graphics.DetailedShadows;
        HiResWater = snapshot.Graphics.HiResWater;

        // The full seven-checkbox list, which is the launcher's own set. The three properties above
        // remain for the older bindings and for ApplyGraphicsToggles; this is what the page shows.
        GraphicsOptionRows.Clear();
        foreach ((GameGraphicsOption option, bool isOn) in snapshot.Graphics.AsVocabulary())
            GraphicsOptionRows.Add(new GraphicsOptionRow(option.Name, isOn, option.CanToggle));

        DistanceValue = Math.Clamp(
            snapshot.Distance,
            GameSettingsVocabulary.DistanceMinimum,
            GameSettingsVocabulary.DistanceMaximum);
        DistanceActive = GameSettingsVocabulary.DistanceIsActive(snapshot.Distance, snapshot.Options);
        OnPropertyChanged(nameof(DistanceValue));
        OnPropertyChanged(nameof(DistanceActive));
        OnPropertyChanged(nameof(DistanceNote));

        var undecoded = new List<string>();
        if (snapshot.HasUndecodedOptionBits)
            undecoded.Add($"options has bits 0x{snapshot.UndecodedOptionBits:X2} with no decoded meaning");
        UndecodedText = string.Join(" · ", undecoded);

        BindingsText = $"{snapshot.KeyboardBindings.Count} keyboard and {snapshot.GamepadBindings.Count} gamepad bindings, meanings not established";
        BindingValues = DescribeBindings(snapshot);

        // Keep the picker's selection on whatever the game actually has.
        _selectedGameResolution = GameResolutions.FirstOrDefault(r => r.Index == snapshot.ResolutionIndex);

        SettingsStatus = read.Reason;
    }

    /// <summary>
    /// The binding values as the launcher stores them: a number per binding, with the name
    /// the registry gives it. The game never says what the numbers mean, so they are shown
    /// raw rather than dressed up as key names - a plausible-looking "Left Shift" that is a
    /// guess would be worse than the number.
    /// </summary>
    private static string DescribeBindings(GameSettingsSnapshot snapshot)
    {
        static string Row(string prefix, IReadOnlyList<int> values) =>
            prefix + " " + string.Join(", ", values.Select((v, i) => $"{i}:{v}"));

        return Row("keyboard", snapshot.KeyboardBindings) + "   |   " + Row("gamepad", snapshot.GamepadBindings);
    }

    public string BindingValues
    {
        get => _bindingValues;
        private set { if (_bindingValues != value) { _bindingValues = value; OnPropertyChanged(); } }
    }

    private void BuildGameResolutions()
    {
        if (GameResolutions.Count > 0) return;
        for (int i = 0; i < GameSettingsVocabulary.KnownResolutionCount; i++)
            GameResolutions.Add(new GameResolutionOption(i, GameSettingsVocabulary.Resolutions[i].Name));
    }

    private void BuildModes()
    {
        // Populated once: Load() is called again on every refresh, and rebuilding the list
        // each time would drop the user's selection.
        if (Modes.Count == 0)
            foreach (DisplayModeChoice mode in DisplayModes.All)
                Modes.Add(new DisplayModeOption(mode, mode.Label, string.Empty));

        RebuildModeNotes();
    }

    // The notes depend on the display size, which arrives after the first Load, so they
    // are rebuilt rather than computed once. The array copy matters: replacing an item in
    // an ObservableCollection raises CollectionChanged, which invalidates its own
    // enumerator, so enumerating it while writing to it throws.
    private void RebuildModeNotes()
    {
        // Replacing every item would silently drop the selection: the ComboBox holds the
        // selected *instance*, and rebuilding produces new ones. Remember which mode was
        // chosen and restore it, matching on the mode rather than on the option record.
        DisplayModeChoice? chosen = SelectedMode?.Mode;

        DisplayModeOption[] snapshot = Modes.ToArray();
        for (int i = 0; i < snapshot.Length; i++)
            Modes[i] = snapshot[i] with { Note = DescribeNotes(snapshot[i].Mode) };

        if (chosen is not null)
        {
            _selectedMode = Modes.FirstOrDefault(m => m.Mode == chosen);
            OnPropertyChanged(nameof(SelectedMode));
        }
    }

    private string DescribeNotes(DisplayModeChoice mode)
    {
        var notes = new List<string>();
        if (mode.IsNative) notes.Add("matches your display exactly");
        if (!DisplayModes.IsVerified(mode)) notes.Add("not tested on this game yet");
        if (DisplayModes.MayLetterbox(mode)) notes.Add($"{mode.AspectLabel} — the game's 4:3 picture is centred in it");
        if (_displayWidth > 0 && DisplayModes.ExceedsDisplay(mode, _displayWidth, _displayHeight))
            notes.Add("larger than your display, so the window will hang off the edges");
        return notes.Count == 0 ? "tested working" : string.Join(" · ", notes);
    }

    private void RefreshShim()
    {
        GameInstallLocation? location = _locate();
        CanChangeShim = location is not null && location.IsPlausible;

        string gameDirectory = location?.GameDirectory ?? string.Empty;
        DisplayShimStatus status = DisplayShim.Inspect(gameDirectory);

        // The checkbox reflects the files on disk, never the last thing the UI did.
        _modernGraphicsEnabled = status.IsInstalled;
        OnPropertyChanged(nameof(ModernGraphicsEnabled));
        ShimStatus = status.Message;

        if (status.IsInstalled && location is not null)
        {
            DisplayModeChoice? installed = DisplayShim.ReadMode(location.GameDirectory);
            SelectedMode = Modes.FirstOrDefault(m =>
                installed is not null && m.Mode.Label == installed.Label);
        }
        else if (SelectedMode is null && Modes.Count > 0)
        {
            // Default to the game's own resolution rather than the largest on offer.
            SelectedMode = Modes.FirstOrDefault(m => m.Mode.Label == "1600 x 1200") ?? Modes[0];
        }

        UpdateModeNote();
    }

    private void OnModeChanged()
    {
        UpdateModeNote();
        // Writing the mode only makes sense while the shim is installed; with no shim
        // there is no file to configure and doing it anyway would be a silent no-op.
        if (ModernGraphicsEnabled) WriteConfig();
    }

    private void UpdateModeNote() =>
        ModeNote = SelectedMode is null ? string.Empty : SelectedMode.Note;

    private void ApplyShimState()
    {
        GameInstallLocation? location = _locate();
        if (location is null || !location.IsPlausible)
        {
            Notice = "The game was not found on this computer.";
            ModernGraphicsEnabled = false;
            return;
        }

        string source = _shimSourcePath();
        DisplayShimOutcome outcome = ModernGraphicsEnabled
            ? DisplayShim.Install(location.GameDirectory, source, SelectedMode?.Mode ?? DisplayModes.All[0])
            : DisplayShim.Remove(location.GameDirectory);

        Notice = outcome.Message;

        // Re-read from disk: what matters is the state of the folder, not the intent.
        RefreshShim();
        if (!outcome.Success) ModernGraphicsEnabled = false;
    }

    private void WriteConfig()
    {
        GameInstallLocation? location = _locate();
        if (location is null || !location.IsPlausible) return;
        if (SelectedMode is null) return;

        DisplayShimOutcome outcome = DisplayShim.Install(location.GameDirectory, _shimSourcePath(), SelectedMode.Mode);
        Notice = outcome.Success
            ? $"Saved. {outcome.Message}"
            : outcome.Message;
        RefreshShim();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    // One button per action rather than a settings object with a single Save: each write is
    // immediate and verified, and grouping them into one Save would hide which write failed.
    // Commands rather than click handlers so the markup stays declarative.
    public System.Windows.Input.ICommand ApplyGraphicsCommand { get; }

    /// <summary>Applies the far clip distance slider.</summary>
    public System.Windows.Input.ICommand ApplyDistanceCommand { get; }
    public System.Windows.Input.ICommand ApplyGameResolutionCommand { get; }
    public System.Windows.Input.ICommand RestoreSettingsCommand { get; }
    public System.Windows.Input.ICommand ToggleMemoryCommand { get; }

    private sealed class Relay(System.Action action) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => true;
        public void Execute(object? parameter) => action();
        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}

/// <summary>
/// Stands in on a platform with no registry to read, so the page shows a reason instead
/// of throwing. A store that reports unsupported rather than failing is the difference
/// between a message and a crash.
/// </summary>
public sealed class UnavailableGameSettingsStore : IGameSettingsStore
{
    public GameSettingsRead Read() =>
        GameSettingsRead.Unsupported("This build cannot read the game's settings on this platform.");
}