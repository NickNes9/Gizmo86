namespace Gizmo86.Desktop;

public sealed class EntryRow
{
    public EntryRow(string name, string sizeText, string offsetText, string crcText, string formatText,
        string hashText = "", string textPreview = "", string hexPreview = "")
    {
        Name = name;
        SizeText = sizeText;
        OffsetText = offsetText;
        CrcText = crcText;
        FormatText = formatText;
        HashText = hashText;
        TextPreview = textPreview;
        HexPreview = hexPreview;
    }

    public string Name { get; }
    public string SizeText { get; }
    public string OffsetText { get; }
    public string CrcText { get; }
    public string FormatText { get; }
    public string HashText { get; }
    public string TextPreview { get; }
    public string HexPreview { get; }
}
