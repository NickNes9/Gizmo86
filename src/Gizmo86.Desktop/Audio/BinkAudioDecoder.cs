using System.Diagnostics;
using System.Text;

namespace Gizmo86.Desktop.Audio;

/// <summary>Decodes the first audio stream of Bink or compressed WAVE with a locally installed FFmpeg.</summary>
internal static class BinkAudioDecoder
{
    private const int MaxInputBytes = 128 * 1024 * 1024;
    private const long MaxOutputBytes = 256L * 1024 * 1024;
    private static readonly TimeSpan DecodeTimeout = TimeSpan.FromMinutes(2);

    public static async Task<byte[]> DecodeAsync(ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        if (input.Length > MaxInputBytes) throw new InvalidDataException("Audio file exceeds the 128 MiB preview limit.");
        string ffmpeg = FindFfmpeg() ?? throw new FileNotFoundException("FFmpeg was not found. Install FFmpeg or place ffmpeg.exe in the application's tools folder.");
        string tempDirectory = Path.Combine(Path.GetTempPath(), "Gizmo86-Bink-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        string inputPath = Path.Combine(tempDirectory, "source.bik");
        string outputPath = Path.Combine(tempDirectory, "audio.wav");
        try
        {
            await File.WriteAllBytesAsync(inputPath, input.ToArray(), cancellationToken).ConfigureAwait(false);
            using var process = new Process { StartInfo = new ProcessStartInfo
            {
                FileName = ffmpeg,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardError = true,
                RedirectStandardOutput = true
            }};
            foreach (string arg in new[] { "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-i", inputPath, "-map", "0:a:0", "-vn", "-fs", MaxOutputBytes.ToString(System.Globalization.CultureInfo.InvariantCulture), "-c:a", "pcm_s16le", "-f", "wav", outputPath })
                process.StartInfo.ArgumentList.Add(arg);
            if (!process.Start()) throw new InvalidOperationException("FFmpeg could not be started.");

            Task<string> stderrTask = ReadBoundedAsync(process.StandardError, 16 * 1024);
            Task<string> stdoutTask = ReadBoundedAsync(process.StandardOutput, 4 * 1024);
            using var timeout = new CancellationTokenSource(DecodeTimeout);
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            try { await process.WaitForExitAsync(linked.Token).ConfigureAwait(false); }
            catch (OperationCanceledException)
            {
                try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch { }
                await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
                if (cancellationToken.IsCancellationRequested) throw;
                throw new TimeoutException("Bink audio decoding exceeded the two minute preview limit.");
            }
            string error = await stderrTask.ConfigureAwait(false);
            _ = await stdoutTask.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (process.ExitCode != 0) throw new InvalidDataException("FFmpeg could not decode audio: " + (string.IsNullOrWhiteSpace(error) ? "no audio stream or unsupported data" : error.Trim()));
            var info = new FileInfo(outputPath);
            if (!info.Exists || info.Length < 44) throw new InvalidDataException("FFmpeg produced no complete WAV audio stream.");
            if (info.Length >= MaxOutputBytes - 1024 * 1024) throw new InvalidDataException("Decoded audio approached the 256 MiB output limit; preview was rejected rather than risk truncation.");
            return await File.ReadAllBytesAsync(outputPath, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            try { Directory.Delete(tempDirectory, recursive: true); } catch { }
        }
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

    private static string? FindFfmpeg()
    {
        string appPath = Path.Combine(AppContext.BaseDirectory, "tools", "ffmpeg.exe");
        if (File.Exists(appPath)) return appPath;
        string? path = Environment.GetEnvironmentVariable("PATH");
        if (!string.IsNullOrWhiteSpace(path))
            foreach (string dir in path.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                try { string candidate = Path.Combine(dir, "ffmpeg.exe"); if (File.Exists(candidate)) return candidate; } catch { }
            }
        string? local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (string.IsNullOrWhiteSpace(local)) return null;
        string packages = Path.Combine(local, "Microsoft", "WinGet", "Packages");
        try
        {
            foreach (string package in Directory.EnumerateDirectories(packages, "Gyan.FFmpeg*"))
                foreach (string install in Directory.EnumerateDirectories(package, "ffmpeg*"))
                {
                    string candidate = Path.Combine(install, "bin", "ffmpeg.exe");
                    if (File.Exists(candidate)) return candidate;
                    foreach (string nested in Directory.EnumerateDirectories(install, "ffmpeg*"))
                    {
                        candidate = Path.Combine(nested, "bin", "ffmpeg.exe");
                        if (File.Exists(candidate)) return candidate;
                    }
                }
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }
}
