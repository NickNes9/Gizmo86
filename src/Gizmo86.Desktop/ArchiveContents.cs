using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Gizmo86.Desktop;

public sealed class ArchiveContents : INotifyPropertyChanged
{
    private string _status = string.Empty;

    public ArchiveContents(string archiveName, int entryCount)
    {
        ArchiveName = archiveName;
        CountText = $"{entryCount:N0} entry{(entryCount == 1 ? "" : "ies")}";
    }

    public string ArchiveName { get; }
    public string CountText { get; set; }
    public ObservableCollection<EntryRow> Entries { get; } = [];

    public string Status
    {
        get => _status;
        set { if (_status != value) { _status = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
