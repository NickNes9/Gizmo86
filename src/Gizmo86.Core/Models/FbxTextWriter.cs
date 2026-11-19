using System.Globalization;
using System.Text;

namespace Gizmo86.Core.Models;

/// <summary>
/// Writes ASCII FBX incrementally to a sibling temporary file and replaces the destination
/// only after a complete export. Line endings are normalized to LF as text is written.
/// </summary>
internal sealed class FbxTextWriter : IDisposable
{
    private readonly string _destinationPath;
    private readonly string _temporaryPath;
    private StreamWriter? _writer;
    private bool _completed;

    public FbxTextWriter(string destinationPath)
    {
        _destinationPath = Path.GetFullPath(destinationPath);
        string directory = Path.GetDirectoryName(_destinationPath)
            ?? throw new ArgumentException("FBX output must be a file path.", nameof(destinationPath));
        Directory.CreateDirectory(directory);
        _temporaryPath = Path.Combine(directory, $".{Path.GetFileName(destinationPath)}.{Guid.NewGuid():N}.tmp");
        _writer = new StreamWriter(new FileStream(_temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 64 * 1024);
    }

    public FbxTextWriter Append(string? value)
    {
        Writer.Write(value);
        return this;
    }

    public FbxTextWriter Append(char value)
    {
        Writer.Write(value == '\r' ? '\n' : value);
        return this;
    }

    public FbxTextWriter Append(int value) => Append(value.ToString(CultureInfo.InvariantCulture));
    public FbxTextWriter Append(long value) => Append(value.ToString(CultureInfo.InvariantCulture));

    public FbxTextWriter Append(StringBuilder value)
    {
        ArgumentNullException.ThrowIfNull(value);
        bool previousWasCarriageReturn = false;
        foreach (ReadOnlyMemory<char> memory in value.GetChunks())
        {
            ReadOnlySpan<char> chunk = memory.Span;
            for (int index = 0; index < chunk.Length; index++)
            {
                char character = chunk[index];
                if (previousWasCarriageReturn)
                {
                    Writer.Write('\n');
                    previousWasCarriageReturn = false;
                    if (character == '\n') continue;
                }

                if (character == '\r') previousWasCarriageReturn = true;
                else if (character == '\n') Writer.Write('\n');
                else Writer.Write(character);
            }
        }
        if (previousWasCarriageReturn) Writer.Write('\n');
        return this;
    }

    /// <summary>Copies an already-written UTF-8 FBX fragment without loading it into memory.</summary>
    public FbxTextWriter AppendFileContents(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        StreamWriter writer = Writer;
        writer.Flush();
        using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            64 * 1024, FileOptions.SequentialScan);
        source.CopyTo(writer.BaseStream, 64 * 1024);
        return this;
    }

    public FbxTextWriter AppendLine() => Append('\n');

    public FbxTextWriter AppendLine(string? value)
    {
        Append(value);
        return Append('\n');
    }

    public void Complete()
    {
        if (_completed) throw new InvalidOperationException("The FBX output has already been committed.");
        StreamWriter writer = Writer;
        _writer = null;
        writer.Dispose();
        File.Move(_temporaryPath, _destinationPath, overwrite: true);
        _completed = true;
    }

    public void Dispose()
    {
        _writer?.Dispose();
        _writer = null;
        if (!_completed && File.Exists(_temporaryPath)) File.Delete(_temporaryPath);
    }

    private StreamWriter Writer => _writer ?? throw new ObjectDisposedException(nameof(FbxTextWriter));
}
