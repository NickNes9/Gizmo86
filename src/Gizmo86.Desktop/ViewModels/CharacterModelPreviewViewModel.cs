using System.ComponentModel;
using System.Runtime.CompilerServices;
using Gizmo86.Core.Archives;
using Gizmo86.Core.Models;

namespace Gizmo86.Desktop.ViewModels;

/// <summary>Loads the exact model entry selected by the live-swap resource mapping for the Cheats preview.</summary>
public sealed class CharacterModelPreviewViewModel : INotifyPropertyChanged, IDisposable
{
    private CancellationTokenSource? _loadCancellation;
    private ModelSurface? _surface;
    private string _status = "Choose a model and a detected or selected Pitfall install to preview it.";
    private bool _isBusy;

    public ModelSurface? Surface
    {
        get => _surface;
        private set { if (ReferenceEquals(_surface, value)) return; _surface = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSurface)); OnPropertyChanged(nameof(ShowStatus)); }
    }
    public bool HasSurface => Surface is not null;
    public bool ShowStatus => !HasSurface;
    public string Status { get => _status; private set => Set(ref _status, value); }
    public bool IsBusy { get => _isBusy; private set => Set(ref _isBusy, value); }

    public event PropertyChangedEventHandler? PropertyChanged;

    public async Task LoadAsync(string character, string? dataDirectory)
    {
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
        var cancellation = _loadCancellation = new CancellationTokenSource();
        Surface = null;

        if (string.IsNullOrWhiteSpace(dataDirectory) || !Directory.Exists(dataDirectory))
        {
            IsBusy = false;
            Status = "Select or detect a Pitfall install to load this local preview.";
            return;
        }
        if (!PcLaunchCheatService.TryGetPreviewModelEntryName(character, out string modelEntryName))
        {
            IsBusy = false;
            Status = $"No exact model mapping is available for {character}; no substitute preview is shown.";
            return;
        }

        string modelArchivePath = Path.Combine(dataDirectory, "models.arc");
        if (!File.Exists(modelArchivePath))
        {
            IsBusy = false;
            Status = "This install does not contain models.arc, so the character preview is unavailable.";
            return;
        }

        IsBusy = true;
        Status = $"Loading {modelEntryName} from the selected game install…";
        try
        {
            ModelSurface surface = await Task.Run(() => ReadModel(modelArchivePath, dataDirectory, modelEntryName,
                cancellation.Token), cancellation.Token);
            cancellation.Token.ThrowIfCancellationRequested();
            Surface = surface;
            Status = $"{surface.Name} · {surface.VertexCount:N0} vertices · reference pose";
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
            return;
        }
        catch (Exception error)
        {
            Status = $"Could not load {character} from the selected game install: {error.Message}";
        }
        finally
        {
            if (!cancellation.IsCancellationRequested) IsBusy = false;
        }
    }

    private static ModelSurface ReadModel(string archivePath, string dataDirectory, string modelEntryName,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var archiveStream = File.OpenRead(archivePath);
        var reader = new ArcArchiveReader(archiveStream);
        ArcArchive archive = reader.Read("models.arc");
        ArcEntry[] matches = archive.Entries.Where(entry =>
            string.Equals(entry.Name, modelEntryName, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException(matches.Length == 0
                ? $"The mapped entry '{modelEntryName}' is not present in models.arc."
                : $"The mapped entry '{modelEntryName}' is ambiguous in models.arc.");

        using Stream payload = reader.OpenEntry(matches[0]);
        using var buffer = new MemoryStream();
        payload.CopyTo(buffer);
        cancellationToken.ThrowIfCancellationRequested();
        return ModelSurfaceReader.Load(buffer.ToArray(), dataDirectory, cancellationToken);
    }

    public void Dispose()
    {
        _loadCancellation?.Cancel();
        _loadCancellation?.Dispose();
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
}
