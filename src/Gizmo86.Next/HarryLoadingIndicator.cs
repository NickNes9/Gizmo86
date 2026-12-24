using System.Reflection;

namespace Gizmo86.Next;

/// <summary>Small animated status glyph using the supplied transparent Harry run cycle.</summary>
internal sealed class HarryLoadingIndicator : PictureBox
{
    readonly Stream? imageStream;

    public HarryLoadingIndicator()
    {
        SizeMode = PictureBoxSizeMode.Zoom;
        BackColor = Color.Transparent;
        TabStop = false;
        AccessibleName = "Loading";
        AccessibleDescription = "Harry running indicates that Gizmo is loading or exporting data.";

        Stream? stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Gizmo86.Loading.HarryRun");
        if (stream is null) return;
        try
        {
            Image = Image.FromStream(stream, useEmbeddedColorManagement: false, validateImageData: true);
            imageStream = stream;
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Image? image = Image;
            Image = null;
            image?.Dispose();
            imageStream?.Dispose();
        }
        base.Dispose(disposing);
    }
}
