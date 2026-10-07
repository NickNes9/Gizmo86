using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Gizmo86.Desktop;

public sealed class DirectoryNode : INotifyPropertyChanged
{
    public DirectoryNode(string name, string fullPath, bool isFolder, long size) : this(name, fullPath, isFolder, size, isPlaceholder: false)
    {
    }

    public DirectoryNode(string name, string fullPath, bool isFolder, long size, bool isPlaceholder)
    {
        Name = name;
        FullPath = fullPath;
        IsFolder = isFolder;
        Size = size;
        IsPlaceholder = isPlaceholder;
    }

    public string Name { get; }
    public string DisplayName => IsFolder || IsPlaceholder ? Name :
        Gizmo86.Core.Audio.PcAudioResources.DisplayAlias(FullPath) is { } alias ? $"{alias} · {Name}" : Name;
    public string FullPath { get; }
    public bool IsFolder { get; }
    public long Size { get; }

    // Placeholders only exist to make Avalonia render the expand arrow for a folder whose
    // children have not been read yet (a TreeViewItem hides its chevron when it has no
    // item children). They are replaced by real children on expand and never themselves
    // contain placeholders.
    public bool IsPlaceholder { get; }

    public string SizeText => IsFolder ? "" : (IsPlaceholder ? "…" : $"{Size:N0} B");

    public ObservableCollection<DirectoryNode> Children { get; } = [];

    private bool _isExpanded;
    public bool IsExpanded
    {
        get => _isExpanded;
        set { if (_isExpanded != value) { _isExpanded = value; OnPropertyChanged(); } }
    }

    private bool _isSelected;
    public bool IsSelected
    {
        get => _isSelected;
        set { if (_isSelected != value) { _isSelected = value; OnPropertyChanged(); } }
    }

    private bool _hasLoadedChildren;
    public bool HasLoadedChildren
    {
        get => _hasLoadedChildren;
        set { if (_hasLoadedChildren != value) { _hasLoadedChildren = value; OnPropertyChanged(); } }
    }

    private string? _errorMessage;
    public string? ErrorMessage
    {
        get => _errorMessage;
        set { if (_errorMessage != value) { _errorMessage = value; OnPropertyChanged(); } }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
