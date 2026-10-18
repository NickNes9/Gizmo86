namespace Gizmo86.Core.Assets;

internal static class AssetTextPayload
{
    public static byte[] Read(Stream source, int maximumLength, string label, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        using var buffer = new MemoryStream();
        byte[] chunk = new byte[16 * 1024];
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int read = source.Read(chunk, 0, chunk.Length);
            if (read == 0) break;
            if (buffer.Length + read > maximumLength)
                throw new InvalidDataException($"{label} exceeds the {maximumLength:N0}-byte text-inspection limit.");
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    public static AssetInspection WithText(byte[] bytes, string text, CancellationToken cancellationToken) =>
        AssetInspection.Read(new MemoryStream(bytes, writable: false), cancellationToken) with { Text = text };
}
