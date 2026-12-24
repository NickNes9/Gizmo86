using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Gizmo86.Core.Control;
using Gizmo86.Core.Gameplay;

namespace Gizmo86.Desktop.ViewModels;

public sealed class RandomizerPreviewViewModel : INotifyPropertyChanged
{
    private string _seedInput = string.Empty;
    private string _selectedGameMode = "Vanilla";
    private string _selectedItemPolicy = "Shuffle pickups + grant required gear";
    private string _status = "Generate an offline preview. It will not change Pitfall or its save.";
    private string _summary = "No preview generated.";
    private bool _isGenerating;
    private RandomizerPreviewReport? _currentReport;

    public RandomizerPreviewViewModel()
    {
        GenerateSeedCommand = new RelayCommand(GenerateRandomSeed, () => !IsGenerating);
        GeneratePreviewCommand = new RelayCommand(() => _ = GeneratePreviewAsync(), () => !IsGenerating);
    }

    public IReadOnlyList<string> GameModes { get; } = ["Vanilla", "Modded"];
    public IReadOnlyList<string> ItemPolicies { get; } =
        ["Shuffle pickups + grant required gear", "Shuffle pickups only", "Grant required gear on entry", "No item rewards"];
    public ObservableCollection<RandomizerPreviewLevel> Levels { get; } = [];
    public ICommand GenerateSeedCommand { get; }
    public ICommand GeneratePreviewCommand { get; }

    public string SeedInput
    {
        get => _seedInput;
        set
        {
            if (!Set(ref _seedInput, value)) return;
            OnPropertyChanged(nameof(CanCopySeed));
            NotifyPreviewFreshness();
        }
    }

    public string SelectedGameMode
    {
        get => _selectedGameMode;
        set
        {
            if (!Set(ref _selectedGameMode, value)) return;
            NotifyPreviewFreshness();
        }
    }

    public string SelectedItemPolicy
    {
        get => _selectedItemPolicy;
        set
        {
            if (!Set(ref _selectedItemPolicy, value)) return;
            NotifyPreviewFreshness();
        }
    }

    public string Status
    {
        get => _status;
        private set => Set(ref _status, value);
    }

    public string Summary
    {
        get => _summary;
        private set => Set(ref _summary, value);
    }

    public bool IsGenerating
    {
        get => _isGenerating;
        private set
        {
            if (!Set(ref _isGenerating, value)) return;
            OnPropertyChanged(nameof(GenerateButtonText));
            OnPropertyChanged(nameof(CanExportManifest));
            OnPropertyChanged(nameof(PreviewFreshnessText));
            ((RelayCommand)GenerateSeedCommand).RaiseCanExecuteChanged();
            ((RelayCommand)GeneratePreviewCommand).RaiseCanExecuteChanged();
        }
    }

    public string GenerateButtonText => IsGenerating ? "Generating…" : "Generate preview";
    public bool CanCopySeed => !string.IsNullOrWhiteSpace(SeedInput);
    public bool HasLevels => Levels.Count > 0;
    public bool HasNoLevels => Levels.Count == 0;
    public bool HasPreview => _currentReport is not null;
    public IReadOnlyList<RandomizerInventoryPreviewEntry> InventoryPoolDraft =>
        _currentReport?.InventoryPoolDraft?.Assignments ?? [];

    public bool TryGetLiveItemPolicy(out uint[] mapping, out bool enableItemRewards,
        out bool grantRequirements, out string reason)
    {
        mapping = [];
        enableItemRewards = false;
        grantRequirements = false;
        if (!CanExportManifest || _currentReport is null)
        {
            reason = "Generate a fresh preview for the current seed before applying it.";
            return false;
        }
        if (_currentReport.Ruleset.GameMode != "vanilla")
        {
            reason = "Live apply currently supports Vanilla only; Modded route rules are not implemented.";
            return false;
        }
        if (!RandomizerRulesetProfile.TryParseItemPolicy(_currentReport.Ruleset.ItemPolicy,
                out RandomizerItemPolicy policy))
        {
            reason = "This item policy is not supported for live apply.";
            return false;
        }
        if (policy == RandomizerItemPolicy.NoItems)
        {
            reason = "";
            return true;
        }
        enableItemRewards = true;
        grantRequirements = policy is RandomizerItemPolicy.Grant or RandomizerItemPolicy.GrantRequirementsOnly;
        if (_currentReport.InventoryPoolDraft?.Assignments is not { Count: 8 } assignments)
        {
            reason = "The preview does not contain the complete eight-item pool.";
            return false;
        }

        var replacements = assignments.ToDictionary(entry => entry.OriginalItemId, StringComparer.Ordinal);
        var coreItems = GizmoInventoryProtocol.Items
            .Where(item => item.TableIndex < 8)
            .OrderBy(item => item.TableIndex)
            .ToArray();
        if (coreItems.Length != 8)
        {
            reason = "Gizmo's supported core-item table is incomplete.";
            return false;
        }

        var result = new uint[8];
        for (int i = 0; i < coreItems.Length; ++i)
        {
            if (!replacements.TryGetValue(coreItems[i].Id, out RandomizerInventoryPreviewEntry? entry))
            {
                reason = $"The preview is missing a supported replacement for {coreItems[i].Name}.";
                return false;
            }
            GizmoInventoryItem? replacement = GizmoInventoryProtocol.FindItem(entry.ReplacementItemId);
            if (replacement is null || replacement.TableIndex >= 8)
            {
                reason = $"The preview contains an unsupported replacement for {coreItems[i].Name}.";
                return false;
            }
            result[i] = replacement.Hash;
        }
        if (result.Distinct().Count() != result.Length)
        {
            reason = "The preview contains duplicate replacement items.";
            return false;
        }
        mapping = result;
        reason = "";
        return true;
    }
    public bool CanExportManifest => !IsGenerating && IsPreviewCurrent();
    public string PreviewFreshnessText => IsGenerating
        ? "Building the selected preview…"
        : !HasPreview
        ? "Generate a preview before saving a manifest."
        : CanExportManifest ? "Preview matches the current seed and profile."
        : "Seed or profile changed since preview; generate it again before saving.";
    public string ManifestJson => _currentReport is null
        ? string.Empty
        : RandomizerPreviewBuilder.Serialize(_currentReport);
    public string ManifestFileName => _currentReport is null
        ? "Gizmo86-randomizer-preview.json"
        : $"Gizmo86-{_currentReport.Seed}-{_currentReport.Ruleset.GameMode}-{_currentReport.Ruleset.ItemPolicy}.json";

    private void GenerateRandomSeed()
    {
        if (IsGenerating) return;
        SeedInput = RandomizerSeededOrder.GenerateSeed();
        Status = "New replayable seed created. Generate a preview to see its candidate order.";
    }

    public void SetStatus(string message) => Status = message;

    public async Task ImportManifestAsync(ReadOnlyMemory<byte> manifestBytes)
    {
        if (IsGenerating)
        {
            Status = "Wait for the current preview to finish before loading a manifest.";
            return;
        }

        try
        {
            RandomizerPreviewManifestSettings settings = RandomizerPreviewBuilder.ReadManifestSettings(manifestBytes);
            RandomizerPreviewReport? previousReport = _currentReport;
            SelectedGameMode = settings.Profile.GameMode.ToString();
            SelectedItemPolicy = ItemPolicyLabel(settings.Profile.ItemPolicy);
            SeedInput = settings.Seed;
            Status = "Manifest loaded. Regenerating its preview against Gizmo's bundled world model…";
            await GeneratePreviewAsync();

            if (ReferenceEquals(_currentReport, previousReport) || _currentReport is not { } currentReport)
                return;

            if (!string.Equals(currentReport.SourceModelSha256, settings.SourceModelSha256, StringComparison.OrdinalIgnoreCase))
                Status = "Seed and profile restored, but this build uses a different world-model fingerprint; the regenerated order may differ from the saved manifest.";
            else
                Status = "Manifest restored and preview regenerated with its original seed, profile, algorithm, and world model.";
        }
        catch (Exception error) when (error is ArgumentException or InvalidDataException or NotSupportedException or
                                      System.Text.Json.JsonException or InvalidOperationException or KeyNotFoundException or FormatException)
        {
            Status = $"Could not load randomizer manifest: {error.Message}";
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public async Task GeneratePreviewAsync()
    {
        if (IsGenerating) return;
        if (!RandomizerRulesetProfile.TryParseGameMode(SelectedGameMode, out RandomizerGameMode gameMode))
        {
            Status = "Choose Vanilla or Modded.";
            return;
        }

        string itemToken = ItemPolicyToken(SelectedItemPolicy);
        if (!RandomizerRulesetProfile.TryParseItemPolicy(itemToken, out RandomizerItemPolicy itemPolicy))
        {
            Status = "Choose an item behavior.";
            return;
        }

        string? requestedSeed = string.IsNullOrWhiteSpace(SeedInput) ? null : SeedInput;
        var profile = new RandomizerRulesetProfile(gameMode, itemPolicy);
        IsGenerating = true;
        Status = "Building a deterministic preview from Gizmo's bundled PC world model…";
        try
        {
            RandomizerPreviewReport report = await Task.Run(() => RandomizerPreviewBuilder.Build(
                RandomizerPreviewBuilder.ReadBundledWorldModel(), requestedSeed, profile));

            _currentReport = report;
            SeedInput = report.Seed;
            Levels.Clear();
            foreach (RandomizerPreviewLevel level in report.Levels)
                Levels.Add(level);

            Summary = $"{report.CandidateLevelCount:N0} named candidates · " +
                      $"{report.RuntimeEligibleRouteCount:N0} runtime-eligible routes · " +
                      $"world model SHA-256 {report.SourceModelSha256}";
            Status = $"Preview ready · seed {report.Seed} · {report.Ruleset.GameMode} · {report.Ruleset.ItemPolicy}. " +
                     "This profile scopes the preview stream only; no gameplay rules were applied.";
            OnPropertyChanged(nameof(ManifestJson));
            OnPropertyChanged(nameof(ManifestFileName));
            OnPropertyChanged(nameof(HasLevels));
            OnPropertyChanged(nameof(HasNoLevels));
            OnPropertyChanged(nameof(HasPreview));
            OnPropertyChanged(nameof(InventoryPoolDraft));
            NotifyPreviewFreshness();
        }
        catch (Exception error) when (error is ArgumentException or IOException or InvalidDataException or
                                      InvalidOperationException or System.Text.Json.JsonException)
        {
            Status = $"Preview failed: {error.Message}";
        }
        finally
        {
            IsGenerating = false;
        }
    }

    private bool Set<T>(ref T field, T value, [CallerMemberName] string? propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        OnPropertyChanged(propertyName);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));

    private bool IsPreviewCurrent()
    {
        if (_currentReport is null ||
            !RandomizerRulesetProfile.TryParseGameMode(SelectedGameMode, out RandomizerGameMode gameMode))
            return false;

        string itemToken = ItemPolicyToken(SelectedItemPolicy);
        if (!RandomizerRulesetProfile.TryParseItemPolicy(itemToken, out _))
            return false;

        try
        {
            return string.Equals(RandomizerSeededOrder.NormalizeSeed(SeedInput), _currentReport.Seed,
                       StringComparison.Ordinal) &&
                   _currentReport.Ruleset.GameMode == gameMode.ToString().ToLowerInvariant() &&
                   _currentReport.Ruleset.ItemPolicy == ItemPolicyToken(SelectedItemPolicy);
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    private static string ItemPolicyToken(string label) => label switch
    {
        "Grant Items" or "Shuffle + requirements" or "Shuffle items + grant missing gear" or
            "Shuffle pickups + grant required gear" => "grant",
        "Shuffle only" or "Shuffle items only" or "Shuffle pickups only" => "shuffle-only",
        "Grant requirements only" or "Grant missing gear only" or "Grant required gear on entry" => "grant-requirements-only",
        "No Items" or "No item rewards" => "no-items",
        _ => string.Empty
    };

    private static string ItemPolicyLabel(RandomizerItemPolicy policy) => policy switch
    {
        RandomizerItemPolicy.Grant => "Shuffle pickups + grant required gear",
        RandomizerItemPolicy.ShuffleOnly => "Shuffle pickups only",
        RandomizerItemPolicy.GrantRequirementsOnly => "Grant required gear on entry",
        RandomizerItemPolicy.NoItems => "No item rewards",
        _ => ""
    };

    private void NotifyPreviewFreshness()
    {
        OnPropertyChanged(nameof(CanExportManifest));
        OnPropertyChanged(nameof(PreviewFreshnessText));
    }

    private sealed class RelayCommand(Action execute, Func<bool> canExecute) : ICommand
    {
        public event EventHandler? CanExecuteChanged;
        public bool CanExecute(object? parameter) => canExecute();
        public void Execute(object? parameter) => execute();
        public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
