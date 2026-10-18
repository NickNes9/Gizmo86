using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Gizmo86.Core.Media;

public sealed record BinkVideoExportProgress(int Completed, int Total, string RelativePath);

public sealed record BinkVideoExportFile(
    string Source,
    string Output,
    int Width,
    int Height,
    uint Frames,
    long SourceBytes,
    long OutputBytes,
    string SourceSha256,
    string OutputSha256);

public sealed record BinkVideoExportResult(string OutputDirectory, IReadOnlyList<BinkVideoExportFile> Files);

/// <summary>
/// Converts the game's loose Bink 1 cinematic files to an editor-friendly, lossless Matroska
/// package. FFmpeg is discovered locally and is never copied into the game or Gizmo install.
/// </summary>
public static class BinkVideoExporter
{
    private static readonly TimeSpan ProcessTimeout = TimeSpan.FromMinutes(10);
    private const int MaxDiagnosticCharacters = 24 * 1024;

    public static async Task<BinkVideoExportResult> ExportSmoVideosAsync(
        string gameDataDirectory,
        string outputDirectory,
        CancellationToken cancellationToken = default,
        Action<BinkVideoExportProgress>? progress = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(gameDataDirectory);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputDirectory);
        cancellationToken.ThrowIfCancellationRequested();

        string sourceRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(gameDataDirectory));
        if (!Directory.Exists(sourceRoot))
            throw new DirectoryNotFoundException($"Pitfall data folder was not found: {sourceRoot}");

        string destination = Path.TrimEndingDirectorySeparator(Path.GetFullPath(outputDirectory));
        if (IsWithin(destination, sourceRoot))
            throw new ArgumentException("Choose an export folder outside Pitfall's data folder so the installed files stay untouched.", nameof(outputDirectory));
        if (File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("The video export folder already exists. Choose a new, empty destination.");

        string ffmpeg = FfmpegExecutableLocator.Find()
            ?? throw new FileNotFoundException("FFmpeg was not found. Install FFmpeg or place ffmpeg.exe in Gizmo's tools folder.");

        string[] sources = Directory.EnumerateFiles(sourceRoot, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetExtension(path).Equals(".smo", StringComparison.OrdinalIgnoreCase))
            .OrderBy(path => Path.GetRelativePath(sourceRoot, path), StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (sources.Length == 0)
            throw new InvalidDataException("No .smo cinematic files were found under the selected Pitfall data folder.");

        string parent = Path.GetDirectoryName(destination)
            ?? throw new ArgumentException("Choose a destination folder, not a drive root.", nameof(outputDirectory));
        Directory.CreateDirectory(parent);
        string staging = Path.Combine(parent, $".gizmo-video-export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            var files = new List<BinkVideoExportFile>(sources.Length);
            for (int index = 0; index < sources.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string sourcePath = sources[index];
                string relativeSource = Path.GetRelativePath(sourceRoot, sourcePath);
                progress?.Invoke(new BinkVideoExportProgress(index, sources.Length, relativeSource.Replace('\\', '/')));

                BinkHeader header = await ReadHeaderAsync(sourcePath, cancellationToken).ConfigureAwait(false)
                    ?? throw new InvalidDataException($"{relativeSource} has a .smo extension but is not a supported Bink 1 file.");
                if (header.Width is <= 0 or > 4095 || header.Height is <= 0 or > 4095)
                    throw new InvalidDataException($"{relativeSource} reports an invalid frame size ({header.Width}x{header.Height}).");

                string outputRelative = Path.ChangeExtension(relativeSource, ".mkv");
                string stagedOutput = Path.Combine(staging, outputRelative);
                Directory.CreateDirectory(Path.GetDirectoryName(stagedOutput)!);
                string sourceHash = await HashFileAsync(sourcePath, cancellationToken).ConfigureAwait(false);
                await ConvertAndVerifyAsync(ffmpeg, sourcePath, stagedOutput, relativeSource, cancellationToken).ConfigureAwait(false);
                string outputHash = await HashFileAsync(stagedOutput, cancellationToken).ConfigureAwait(false);

                files.Add(new BinkVideoExportFile(
                    relativeSource.Replace('\\', '/'), outputRelative.Replace('\\', '/'),
                    header.Width, header.Height, header.FrameCount,
                    new FileInfo(sourcePath).Length, new FileInfo(stagedOutput).Length,
                    sourceHash, outputHash));
            }

            cancellationToken.ThrowIfCancellationRequested();
            WriteManifest(staging, files);
            cancellationToken.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            progress?.Invoke(new BinkVideoExportProgress(sources.Length, sources.Length, "complete"));
            return new BinkVideoExportResult(destination, files);
        }
        finally
        {
            if (Directory.Exists(staging))
                Directory.Delete(staging, recursive: true);
        }
    }

    private static async Task<BinkHeader?> ReadHeaderAsync(string path, CancellationToken cancellationToken)
    {
        byte[] bytes = new byte[BinkReader.HeaderLength];
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: bytes.Length, FileOptions.Asynchronous | FileOptions.SequentialScan);
        int read = 0;
        while (read < bytes.Length)
        {
            int count = await stream.ReadAsync(bytes.AsMemory(read), cancellationToken).ConfigureAwait(false);
            if (count == 0) break;
            read += count;
        }
        return BinkReader.Read(bytes.AsSpan(0, read));
    }

    private static async Task ConvertAndVerifyAsync(
        string ffmpeg, string input, string output, string relativeSource, CancellationToken cancellationToken)
    {
        var convertArgs = new[]
        {
            "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-i", input,
            "-map", "0:v:0", "-map", "0:a?", "-map_metadata", "0",
            "-c:v", "ffv1", "-level", "3", "-coder", "1", "-context", "1", "-slicecrc", "1",
            "-fps_mode", "passthrough", "-c:a", "pcm_f32le", "-f", "matroska", "-n", output
        };
        await RunFfmpegAsync(ffmpeg, convertArgs, relativeSource, cancellationToken).ConfigureAwait(false);
        var info = new FileInfo(output);
        if (!info.Exists || info.Length < 1024)
            throw new InvalidDataException($"FFmpeg produced no complete video for {relativeSource}.");

        // Decode the result once before publication. This catches a failed mux or a broken FFmpeg
        // build while the output is still in the private staging directory.
        var verifyArgs = new[]
        {
            "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-i", output,
            "-map", "0:v:0", "-map", "0:a?", "-f", "null", "-"
        };
        await RunFfmpegAsync(ffmpeg, verifyArgs, relativeSource, cancellationToken).ConfigureAwait(false);
    }

    private static async Task RunFfmpegAsync(
        string executable, IReadOnlyList<string> arguments, string sourceName, CancellationToken cancellationToken)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = executable,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
            }
        };
        foreach (string argument in arguments)
            process.StartInfo.ArgumentList.Add(argument);

        try
        {
            if (!process.Start()) throw new InvalidOperationException("FFmpeg could not be started.");
        }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException)
        {
            throw new InvalidOperationException($"Could not start FFmpeg while converting {sourceName}: {error.Message}", error);
        }

        Task<string> stderrTask = ReadBoundedAsync(process.StandardError, MaxDiagnosticCharacters);
        Task<string> stdoutTask = ReadBoundedAsync(process.StandardOutput, MaxDiagnosticCharacters);
        using var timeout = new CancellationTokenSource(ProcessTimeout);
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
        try
        {
            await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            if (cancellationToken.IsCancellationRequested) throw;
            throw new TimeoutException($"FFmpeg took over ten minutes while processing {sourceName}; the incomplete export was discarded.");
        }

        string errorText = await stderrTask.ConfigureAwait(false);
        _ = await stdoutTask.ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (process.ExitCode != 0)
            throw new InvalidDataException($"FFmpeg failed on {sourceName}: {TrimDiagnostic(errorText)}");
    }

    private static async Task<string> ReadBoundedAsync(StreamReader reader, int limit)
    {
        var result = new StringBuilder(Math.Min(limit, 4096));
        char[] buffer = new char[1024];
        while (true)
        {
            int count = await reader.ReadAsync(buffer).ConfigureAwait(false);
            if (count == 0) break;
            int copy = Math.Min(count, Math.Max(0, limit - result.Length));
            if (copy > 0) result.Append(buffer, 0, copy);
        }
        return result.ToString();
    }

    private static async Task<string> HashFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            bufferSize: 128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        byte[] hash = await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false);
        return Convert.ToHexString(hash);
    }

    private static void WriteManifest(string directory, IReadOnlyList<BinkVideoExportFile> files)
    {
        var manifest = new
        {
            schemaVersion = 1,
            sourceFormat = "Bink 1",
            outputContainer = "Matroska (.mkv)",
            videoCodec = "FFV1 level 3 (lossless relative to decoded Bink frames)",
            audioCodec = "32-bit float PCM (lossless relative to decoded Bink audio, when present)",
            note = "Bink itself is lossy; this export preserves the decoded frames and audio samples and cannot restore information already discarded by the source codec.",
            files
        };
        File.WriteAllBytes(Path.Combine(directory, "video-manifest.json"),
            JsonSerializer.SerializeToUtf8Bytes(manifest, new JsonSerializerOptions { WriteIndented = true }));
        File.WriteAllText(Path.Combine(directory, "README.txt"),
            "Pitfall cinematic video export\n\n" +
            "The .smo Bink 1 cinematics were decoded to Matroska (.mkv) using FFV1 level 3 for video and 32-bit float PCM for audio. " +
            "Both output codecs preserve the decoded samples losslessly. Bink is already a lossy source codec, so this cannot recover detail that was removed before the game shipped.\n\n" +
            "The original .smo files were read-only inputs and were not changed. These MKVs are for playback, editing and upscaling; they are not game replacement files. " +
            "See video-manifest.json for source/output hashes and frame dimensions.\n");
    }

    private static bool IsWithin(string candidatePath, string rootPath)
    {
        string candidate = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidatePath));
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(rootPath));
        StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return candidate.Equals(root, comparison) || candidate.StartsWith(root + Path.DirectorySeparatorChar, comparison);
    }

    private static string TrimDiagnostic(string diagnostic)
    {
        string trimmed = diagnostic.Trim();
        return trimmed.Length == 0 ? "no diagnostic text was reported" : trimmed;
    }
}
