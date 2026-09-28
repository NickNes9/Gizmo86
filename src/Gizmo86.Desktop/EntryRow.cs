namespace Gizmo86.Desktop;

public sealed class EntryRow
{
    public EntryRow(string name, string sizeText, string offsetText, string crcText, string formatText)
    {
        Name = name;
        SizeText = sizeText;
        OffsetText = offsetText;
        CrcText = crcText;
        FormatText = formatText;
    }

    public string Name { get; }
    public string SizeText { get; }
    public string OffsetText { get; }
    public string CrcText { get; }
    public string FormatText { get; }
}
