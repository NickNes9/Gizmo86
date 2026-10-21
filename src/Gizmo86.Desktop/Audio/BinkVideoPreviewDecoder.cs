using System.Diagnostics;
using System.Text;
using Gizmo86.Core.Media;

namespace Gizmo86.Desktop.Audio;

internal sealed record BinkVideoFrames(
    int Width,
    int Height,
    double FramesPerSecond,
    IReadOnlyList<byte[]> Frames,
    bool ReachedFrameLimit);

/// <summary>Creates a bounded, seekable frame strip for Bink video using the local FFmpeg install.</summary>
internal static class BinkVideoPreviewDecoder
{
    private const int MaxInputBytes = 128 * 1024 * 1024;
    private const int MaxFrames = 1200;
    private const int MaxEdge = 480;
    private const int MaxOutputBytes = 64 * 1024 * 1024;
    private const double PreviewFramesPerSecond = 15;
    private static readonly TimeSpan DecodeTimeout = TimeSpan.FromMinutes(2);

    public static async Task<BinkVideoFrames> DecodeAsync(ReadOnlyMemory<byte> input, CancellationToken cancellationToken)
    {
        if (input.Length > MaxInputBytes)
            throw new InvalidDataException("Bink file exceeds the 128 MiB preview limit.");

        BinkHeader header = BinkReader.Read(input.Span)
            ?? throw new InvalidDataException("The selected bytes do not contain a Bink header.");
        if (header.Width <= 0 || header.Height <= 0 || header.Width > 8192 || header.Height > 8192 || header.FrameCount == 0)
            throw new InvalidDataException("Bink reports invalid video dimensions or no frames.");

        string ffmpeg = FfmpegExecutableLocator.Find()
            ?? throw new FileNotFoundException("FFmpeg was not found. Install FFmpeg or place ffmpeg.exe in the application's tools folder.");
        string tempDirectory = Path.Combine(Path.GetTempPath(), "Gizmo86-BinkVideo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDirectory);
        string inputPath = Path.Combine(tempDirectory, "source.bik");
        string outputPath = Path.Combine(tempDirectory, "frames.mjpg");

        try
        {
            await File.WriteAllBytesAsync(inputPath, input.ToArray(), cancellationToken).ConfigureAwait(false);

            double scale = Math.Min(1d, MaxEdge / (double)Math.Max(header.Width, header.Height));
            int width = Math.Max(2, (int)Math.Floor(header.Width * scale / 2) * 2);
            int height = Math.Max(2, (int)Math.Floor(header.Height * scale / 2) * 2);

            using var process = new Process
            {
                StartInfo = new ProcessStartInfo
                {
                    FileName = ffmpeg,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardError = true,
                    RedirectStandardOutput = true,
                }
            };
            foreach (string arg in new[]
            {
                "-nostdin", "-hide_banner", "-loglevel", "error", "-xerror", "-i", inputPath,
                "-map", "0:v:0", "-an", "-vf", $"fps={PreviewFramesPerSecond.ToString(System.Globalization.CultureInfo.InvariantCulture)},scale={width}:{height}:flags=bilinear",
                "-frames:v", MaxFrames.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-q:v", "5", "-c:v", "mjpeg", "-fs", MaxOutputBytes.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "-f", "image2pipe", outputPath,
            })
                process.StartInfo.ArgumentList.Add(arg);

            if (!process.Start())
                throw new InvalidOperationException("FFmpeg could not be started.");

            Task<string> stderrTask = ReadBoundedAsync(process.StandardError, 16 * 1024);
            Task<string> stdoutTask = ReadBoundedAsync(process.StandardOutput, 4 * 1024);
            using var timeout = new CancellationTokenSource(DecodeTimeout);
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
                throw new TimeoutException("Bink video decoding exceeded the two minute preview limit.");
            }

            string error = await stderrTask.ConfigureAwait(false);
            _ = await stdoutTask.ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (process.ExitCode != 0)
                throw new InvalidDataException("FFmpeg could not decode video: " + (string.IsNullOrWhiteSpace(error) ? "no video stream or unsupported data" : error.Trim()));

            var info = new FileInfo(outputPath);
            if (!info.Exists || info.Length < 4)
                throw new InvalidDataException("FFmpeg produced no video frames.");
            if (info.Length > MaxOutputBytes + 4 * 1024 * 1024)
                throw new InvalidDataException("Bink preview exceeded its 64 MiB frame-data limit.");

            byte[] encodedFrames = await File.ReadAllBytesAsync(outputPath, cancellationToken).ConfigureAwait(false);
            IReadOnlyList<byte[]> frames = SplitJpegFrames(encodedFrames, MaxFrames);
            if (frames.Count == 0)
                throw new InvalidDataException("FFmpeg did not produce a complete video frame.");

            return new BinkVideoFrames(width, height, PreviewFramesPerSecond, frames, frames.Count == MaxFrames);
        }
        finally
        {
            try { Directory.Delete(tempDirectory, recursive: true); } catch { }
        }
    }

    private static IReadOnlyList<byte[]> SplitJpegFrames(ReadOnlySpan<byte> bytes, int maxFrames)
    {
        var frames = new List<byte[]>(Math.Min(maxFrames, 256));
        int position = 0;
        while (frames.Count < maxFrames && position + 1 < bytes.Length)
        {
            int start = FindMarker(bytes, position, 0xD8);
            if (start < 0) break;
            int end = FindMarker(bytes, start + 2, 0xD9);
            if (end < 0) break; // The output-size cap may truncate the final encoded frame.
            frames.Add(bytes[start..(end + 2)].ToArray());
            position = end + 2;
        }
        return frames;
    }

    private static int FindMarker(ReadOnlySpan<byte> bytes, int start, byte marker)
    {
        for (int i = Math.Max(0, start); i + 1 < bytes.Length; i++)
            if (bytes[i] == 0xFF && bytes[i + 1] == marker)
                return i;
        return -1;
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
}
