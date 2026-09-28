using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace Gizmo86.Desktop;

public sealed class DirectoryNode : INotifyPropertyChanged
{
    public DirectoryNode(string name, string fullPath, bool isFolder, long size)
    {
        Name = name;
        FullPath = fullPath;
        IsFolder = isFolder;
        Size = size;
    }

    public string Name { get; }
    public string FullPath { get; }
    public bool IsFolder { get; }
    public long Size { get; }

    public string SizeText => IsFolder ? "" : $"{Size:N0} B";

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
