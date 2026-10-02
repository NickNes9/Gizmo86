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
    private int _displayWidth;
    private int _displayHeight;

    private bool _modernGraphicsEnabled;
    private DisplayModeOption? _selectedMode;
    private string _resolutionText = "—";
    private bool _resolutionIsKnown = true;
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
        Func<string> shimSourcePath)
    {
        _store = store;
        _locate = locate;
        _shimSourcePath = shimSourcePath;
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

        return new GameSettingsViewModel(
            store,
            locate,
            () => Path.Combine(AppContext.BaseDirectory, DisplayShim.PackagedShimFileName));
    }

    public string Subtitle => "The game's own graphics settings, and modern display options";

    // ---- the game's own settings, read-only -------------------------------------------

    public string ResolutionText
    {
        get => _resolutionText;
        private set { if (_resolutionText != value) { _resolutionText = value; OnPropertyChanged(); } }
    }

    public bool AntiAliasing { get => _antiAliasing; private set { if (_antiAliasing != value) { _antiAliasing = value; OnPropertyChanged(); } } }
    public bool DetailedShadows { get => _detailedShadows; private set { if (_detailedShadows != value) { _detailedShadows = value; OnPropertyChanged(); } } }
    public bool HiResWater { get => _hiResWater; private set { if (_hiResWater != value) { _hiResWater = value; OnPropertyChanged(); } } }

    /// <summary>
    /// These three are shown disabled and always will be. The controls are visible rather
    /// than hidden so the page mirrors what the game has, and a visible control that cannot
    /// be used yet is more honest than one that is missing.
    /// </summary>
    public bool SettingsEditable => false;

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
        LoadSettings();
        BuildModes();
        RefreshShim();
    }

    private void LoadSettings()
    {
        GameSettingsRead read = _store.Read();
        if (!read.IsSupported || read.Snapshot is null)
        {
            SettingsStatus = read.Reason;
            ResolutionText = "—";
            UndecodedText = "—";
            BindingsText = "—";
            return;
        }

        GameSettingsSnapshot snapshot = read.Snapshot;
        ResolutionText = snapshot.ResolutionIsKnown
            ? snapshot.Resolution.ToString()
            : $"{snapshot.Resolution.Name} — outside the five the game knows about";
        _resolutionIsKnown = snapshot.ResolutionIsKnown;

        AntiAliasing = snapshot.Graphics.FullScreenAntiAliasing;
        DetailedShadows = snapshot.Graphics.DetailedShadows;
        HiResWater = snapshot.Graphics.HiResWater;

        var undecoded = new List<string>
        {
            $"distance = {snapshot.Distance} (meaning not established)",
        };
        if (snapshot.HasUndecodedOptionBits)
            undecoded.Add($"options has bits 0x{snapshot.UndecodedOptionBits:X2} with no decoded meaning");
        UndecodedText = string.Join(" · ", undecoded);

        BindingsText = $"{snapshot.KeyboardBindings.Count} keyboard and {snapshot.GamepadBindings.Count} gamepad bindings, meanings not established";
        SettingsStatus = read.Reason;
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