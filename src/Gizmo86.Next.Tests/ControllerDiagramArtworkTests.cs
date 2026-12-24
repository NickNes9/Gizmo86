using Gizmo86.Core.GameSettings;
using Xunit;

namespace Gizmo86.Next.Tests;

public sealed class ControllerDiagramArtworkTests
{
    [Theory]
    [InlineData(280)]
    [InlineData(400)]
    public async Task EmbeddedShellAndButtonHighlightRenderTogetherAtBothWidths(int width)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                using var diagram = new ControllerInputDiagram { Size = new Size(width, 168) };
                diagram.SetInputs([new("button1", "Button", "Button 1", "Pressed", true,
                    GameInputBindings.GamepadButtonCodeFirst, null, null)], null);
                using var bitmap = new Bitmap(diagram.Width, diagram.Height);
                diagram.DrawToBitmap(bitmap, diagram.ClientRectangle);

                float scale = Math.Min((width - 12f) / 400f, (168f - 12) / 168f);
                int X(float x) => (int)Math.Round((width - 400 * scale) / 2 + x * scale);
                int Y(float y) => (int)Math.Round((168 - 168 * scale) / 2 + y * scale);
                Assert.Equal(V3UiTheme.Panel.ToArgb(), bitmap.GetPixel(X(195), Y(57)).ToArgb());
                Assert.Contains(Enumerable.Range(Y(62), Y(66) - Y(62) + 1),
                    y => bitmap.GetPixel(X(248), y).ToArgb() == V3UiTheme.Good.ToArgb());
                done.SetResult();
            }
            catch (Exception error) { done.SetException(error); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    }
}
