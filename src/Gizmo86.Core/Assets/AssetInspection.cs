using System.Security.Cryptography;
using System.Text;

namespace Gizmo86.Core.Assets;

public sealed record AssetInspection(string Sha256, string Hex, string Text)
{
    public const int PrefixLimit = 4096;

    // Keep only the inspection prefix in memory; hash the payload in bounded chunks.
    public static AssetInspection Read(Stream source, CancellationToken cancellationToken = default)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[64 * 1024];
        using var prefix = new MemoryStream(PrefixLimit);
        long size = 0;
        int count;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            count = source.Read(buffer);
            if (count == 0) break;
            hash.AppendData(buffer, 0, count);
            int keep = Math.Min(count, PrefixLimit - (int)prefix.Length);
            if (keep > 0) prefix.Write(buffer, 0, keep);
            size += count;
        }
        byte[] bytes = prefix.ToArray();
        var hex = new StringBuilder();
        for (int offset = 0; offset < bytes.Length; offset += 16)
        {
            var line = bytes.AsSpan(offset, Math.Min(16, bytes.Length - offset));
            hex.Append(offset.ToString("X8")).Append("  ");
            foreach (byte value in line) hex.Append(value.ToString("X2")).Append(' ');
            hex.Append(' ', (16 - line.Length) * 3).Append(" | ");
            foreach (byte value in line) hex.Append(value is >= 32 and <= 126 ? (char)value : '.');
            hex.AppendLine();
        }
        if (size > bytes.Length) hex.AppendLine($"Showing first {PrefixLimit:N0} of {size:N0} bytes.");
        var strings = new StringBuilder("Binary data — no format-specific text view is registered.\nPrintable ASCII strings from the inspection prefix (possible data, not source code):\n\n");
        int stringCount = 0;
        for (int start = 0; start < bytes.Length;)
        {
            if (bytes[start] is < 32 or > 126) { start++; continue; }
            int end = start + 1;
            while (end < bytes.Length && bytes[end] is >= 32 and <= 126) end++;
            if (end - start >= 4)
            {
                strings.Append(start.ToString("X8")).Append("  ").AppendLine(Encoding.ASCII.GetString(bytes, start, end - start));
                stringCount++;
            }
            start = end;
        }
        if (stringCount == 0) strings.AppendLine("No printable strings of at least four characters found.");
        if (size > bytes.Length) strings.AppendLine($"\nShowing first {PrefixLimit:N0} of {size:N0} bytes. Export original for the complete payload.");
        string text = strings.ToString();
        try
        {
            // Decode incrementally so a multibyte character cut by the prefix limit is held back.
            var decoder = new UTF8Encoding(false, true).GetDecoder();
            var chars = new char[PrefixLimit];
            int length = decoder.GetChars(bytes, chars, flush: size <= PrefixLimit);
            string candidate = new(chars, 0, length);
            if (candidate.All(c => !char.IsControl(c) || c is '\r' or '\n' or '\t'))
                text = candidate + (size > PrefixLimit ? $"\n[Showing first {PrefixLimit:N0} bytes.]" : "");
        }
        catch (DecoderFallbackException) { }
        return new AssetInspection(Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), hex.ToString(), text);
    }
}
