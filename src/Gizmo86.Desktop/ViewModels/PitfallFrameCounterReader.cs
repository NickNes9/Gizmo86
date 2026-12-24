using System.IO.MemoryMappedFiles;

namespace Gizmo86.Desktop.ViewModels;

/// <summary>Reads successful D3D Present totals exposed by the game helper.</summary>
internal sealed class PitfallFrameCounterReader : IDisposable
{
    private int? _processId;
    private MemoryMappedFile? _mapping;
    private MemoryMappedViewAccessor? _view;

    public bool TryRead(int processId, out long frameCount)
    {
        frameCount = 0;
        if (!OperatingSystem.IsWindows()) return false;
        if (_processId != processId || _view is null)
        {
            Close();
            string name = $"Local\\Gizmo86-Pitfall-Frames-{processId}";
            try
            {
                _mapping = MemoryMappedFile.OpenExisting(name, MemoryMappedFileRights.Read);
                _view = _mapping.CreateViewAccessor(0, 0, MemoryMappedFileAccess.Read);
                _processId = processId;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
            {
                Close();
                return false;
            }
        }

        try
        {
            frameCount = Math.Max(0, _view.ReadInt64(0));
            return true;
        }
        catch (Exception error) when (error is IOException or ObjectDisposedException or ArgumentOutOfRangeException)
        {
            Close();
            return false;
        }
    }

    // The optional second slot packs the QPC edge and the visible book bit.
    public long ReadBookEdge() => _view is { Capacity: >= 16 } view ? view.ReadInt64(8) : 0;

    private void Close()
    {
        _view?.Dispose();
        _view = null;
        _mapping?.Dispose();
        _mapping = null;
        _processId = null;
    }

    public void Dispose() => Close();
}
