using System.Globalization;

internal sealed record ManualSpeedrunReference(long ElapsedTicks, bool PrecisionMode)
{
    internal const long MaximumElapsedTicks = 7L * 24 * TimeSpan.TicksPerHour;

    internal static bool TryParse(string? text, bool precisionMode, out ManualSpeedrunReference? reference)
    {
        reference = null;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string[] clock = text.Trim().Split(':');
        if (clock.Length != 3 || clock[0].Length is < 1 or > 3 ||
            !long.TryParse(clock[0], NumberStyles.None, CultureInfo.InvariantCulture, out long hours) ||
            !int.TryParse(clock[1], NumberStyles.None, CultureInfo.InvariantCulture, out int minutes) ||
            !TryParseSeconds(clock[2], out int seconds, out long fractionTicks) || minutes > 59 || seconds > 59)
            return false;

        try
        {
            long ticks = checked(hours * TimeSpan.TicksPerHour + minutes * TimeSpan.TicksPerMinute +
                seconds * TimeSpan.TicksPerSecond + fractionTicks);
            if (ticks is <= 0 or > MaximumElapsedTicks) return false;
            reference = new(ticks, precisionMode);
            return true;
        }
        catch (OverflowException) { return false; }
    }

    internal static string Format(long ticks)
    {
        if (ticks < 0) throw new ArgumentOutOfRangeException(nameof(ticks));
        long hours = ticks / TimeSpan.TicksPerHour;
        long remainder = ticks % TimeSpan.TicksPerHour;
        int minutes = (int)(remainder / TimeSpan.TicksPerMinute);
        remainder %= TimeSpan.TicksPerMinute;
        int seconds = (int)(remainder / TimeSpan.TicksPerSecond);
        long fraction = remainder % TimeSpan.TicksPerSecond;
        return string.Create(CultureInfo.InvariantCulture, $"{hours:00}:{minutes:00}:{seconds:00}.{fraction:D7}");
    }

    private static bool TryParseSeconds(string value, out int seconds, out long fractionTicks)
    {
        seconds = 0;
        fractionTicks = 0;
        string[] parts = value.Split('.');
        if (parts.Length > 2 || parts[0].Length != 2 ||
            !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out seconds)) return false;
        if (parts.Length == 1) return true;
        string fraction = parts[1];
        if (fraction.Length is < 1 or > 7 || fraction.Any(character => character is < '0' or > '9')) return false;
        if (!long.TryParse(fraction.PadRight(7, '0'), NumberStyles.None, CultureInfo.InvariantCulture, out fractionTicks))
            return false;
        return true;
    }
}
