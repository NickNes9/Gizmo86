using Gizmo86.Core.Archives;
using Gizmo86.Core.Assets;
using Gizmo86.Core.Previews;
using Gizmo86.Core.Textures;
using Gizmo86.Desktop;
using Gizmo86.Desktop.ViewModels;

namespace Gizmo86.Core.Tests.ViewModels;

// The two ends of the pane, with a real archive between them: a model entry the view model is asked
// to preview, and the pane the window binds. This is where the reported bug lived, so it is where
// the regression test belongs rather than in the provider - the provider was never given a bad
// argument by any test that existed.
//
// A texture is written alongside the model so that the second half of the fix - the caveat line -
// is proven to have not disturbed every other kind the pane shows.
public sealed class ModelPreviewPaneTests : IDisposable
{
    private readonly string _root;
    private readonly string _data;

    public ModelPreviewPaneTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "gizmo-modelpane-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "Game", "data");
        Directory.CreateDirectory(_data);

        WriteArchive("models.arc", ("a50", ModelPointPreviewTests.Model(
            (-10f, -10f, 0f, 0f, 0f), (10f, 10f, 0f, 1f, 1f),
            (10f, -10f, 0f, 1f, 0f), (-10f, 10f, 0f, 0f, 1f))));

        WriteArchive("textures.arc", ("meet", Texture(8)));
    }

    public void Dispose() { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); }

    // ---- the bug -------------------------------------------------------------------------------

    [Fact]
    public async Task SelectingAModelEntryProducesAPreview()
    {
        using var vm = await OpenAsync();

        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "a50"));

        // The reported symptom was an empty pane. The cause was not the detector and not the
        // provider: the details pane runs at TexturePreviewProvider.FullSizeEdge, which is
        // int.MaxValue, and ModelPointCloud treats that number as an image edge, so
        // Width * Height * 4 wrapped to 4 and the first point written landed past a four-byte
        // array. IndexOutOfRangeException is not in IsPayloadFailure, so the exception escaped a
        // discarded task and the pane stayed cleared with the status line still reading "Reading…".
        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.NotNull(vm.Preview.ImageBytes);
        Assert.True(vm.Preview.HasImage);
    }

    [Fact]
    public async Task ASampledModelStillReachesThePaneAndThePaneSaysIt()
    {
        // One chunk past the interactive budget but inside the reader's own per-chunk limit, so the
        // caption path with dropped points is exercised end to end rather than only on a model whose
        // points all fit.
        WriteArchive("models.arc", ("a50", ModelPointPreviewTests.Model(
            [.. Enumerable.Range(0, 99_000).Select(i => ((float)i, (float)(i % 101), (float)(i % 61), 0f, 0f))])));
        using var vm = await OpenAsync();

        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "a50"));

        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.True(vm.Preview.Rotation!.IsSampled);
        Assert.Contains("of 99,000", vm.Preview.Caption, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheCaveatStaysUpWhileTheModelIsTurned()
    {
        using var vm = await OpenAsync();
        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "a50"));

        string caption = vm.Preview.Caption!;
        Assert.Contains("Faces are not decoded", caption, StringComparison.Ordinal);

        // The turn itself, and the caption read again from the same pane afterwards. A control that
        // swapped the caption out for the duration of a drag - to make room for an angle readout, say
        // - would pass every other test here and fail this one.
        vm.Preview.Rotation!.Drag(400, 400);
        Assert.Equal(caption, vm.Preview.Caption);
        Assert.Contains("Faces are not decoded", vm.Preview.Caption, StringComparison.Ordinal);
        Assert.NotNull(vm.Preview.Hint);
    }

    [Fact]
    public async Task SelectingATextureStillProducesItsPreview()
    {
        using var vm = await OpenAsync("textures.arc");

        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "meet"));

        // A fix for models must not have cost the majority of the catalog. This entry is 8x8 and
        // renders at its own size whatever bound the pane holds.
        Assert.Equal(PreviewResultKind.Ready, vm.Preview.Kind);
        Assert.Equal(8, vm.Preview.Width);
        Assert.Equal(8, vm.Preview.Height);
    }

    // ---- the rotation source reaches the pane ---------------------------------------------------

    [Fact]
    public async Task ThePaneHandsTheModelBytesToTheRotatingView()
    {
        using var vm = await OpenAsync();

        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "a50"));

        // Rotation cannot be done with a rendered PNG - a drag redraws from the same vertices - so
        // the pane has to carry the bytes as well as the PNG, and the window has to be able to ask
        // which of the two the selection is.
        Assert.True(vm.Preview.CanRotate);
        Assert.NotNull(vm.Preview.Rotation);
        Assert.Equal(4, vm.Preview.Rotation!.DrawnCount);
    }

    [Fact]
    public async Task ATextureIsNotOfferedForRotation()
    {
        using var vm = await OpenAsync("textures.arc");

        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "meet"));

        Assert.False(vm.Preview.CanRotate);
        Assert.Null(vm.Preview.Rotation);
    }

    [Fact]
    public async Task MovingToAnotherEntryTakesTheRotationSourceWithIt()
    {
        using var vm = await OpenAsync();
        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "a50"));
        Assert.True(vm.Preview.CanRotate);

        // One archive's listing replacing another's is the case Preview.Clear exists for, and the
        // rotation source is points.
        await vm.SelectNodeAsync(vm.Roots.SelectMany(root => root.Children).Single(leaf => leaf.Name == "textures.arc"));
        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "meet"));

        Assert.False(vm.Preview.CanRotate);
        Assert.Null(vm.Preview.Rotation);
    }

    // ---- the caveat ----------------------------------------------------------------------------

    [Fact]
    public async Task ThePaneCarriesTheProvidersOwnCaveatForAModel()
    {
        using var vm = await OpenAsync();

        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "a50"));

        // ModelPointPreviewProvider.Render writes "Faces are not decoded, so this is not the model's
        // surface." and the whole reason it writes it is stated in that file's own comment. It
        // arrives here in result.Detail and it has to leave here as text a pane can show.
        Assert.NotNull(vm.Preview.Caption);
        Assert.Contains("Faces are not decoded", vm.Preview.Caption, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ATextureSaysNothingItHasNotReadAndTheMessageStillNamesIt()
    {
        using var vm = await OpenAsync("textures.arc");

        await vm.SelectEntryAsync(vm.Entries.Single(row => row.Name == "meet"));

        // TexturePreviewProvider returns a null Detail for a successful decode: it has nothing to
        // qualify, having stated what it drew in the image itself. So the caption line is empty and
        // the pane's message still carries the probe's own words. The caption is the provider's
        // caveat, not a summary rewritten here - there is nothing to add to a success.
        Assert.Null(vm.Preview.Caption);
        Assert.Null(vm.Preview.Hint);
        Assert.Contains("TXFL", vm.Preview.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyPaneHasNothingToShowAndSaysNothing()
    {
        var pane = new PreviewPane();

        Assert.False(pane.HasImage);
        Assert.False(pane.CanRotate);
        Assert.Null(pane.Caption);
        Assert.Null(pane.Hint);
        Assert.Null(pane.Rotation);
    }

    // ---- wiring -------------------------------------------------------------------------------

    private async Task<CatalogViewModel> OpenAsync(string archive = "models.arc")
    {
        var vm = new CatalogViewModel();
        await vm.LoadDataDirectoryAsync(_root, TestContext.Current.CancellationToken);
        var node = vm.Roots.SelectMany(root => root.Children).Single(leaf => leaf.Name == archive);
        await vm.SelectNodeAsync(node);
        return vm;
    }

    private void WriteArchive(string name, params (string Name, byte[] Payload)[] items)
    {
        var entries = items.Select(x => new ArcWriteEntry(x.Name, x.Payload.Length, 0, 0)).ToArray();
        using var destination = File.Create(Path.Combine(_data, name));
        ArcArchiveWriter.Write(destination, entries, blockSize: 1,
            entryName => new MemoryStream(items.Single(x => x.Name == entryName).Payload, writable: false));
    }

    // A complete 8x8 DXT1 texture written by this repository's own encoder, so the payload is real
    // rather than a plausible pile of bytes: the fixture for the majority of the catalog has to
    // decode, or a fix for models would look like it had broken everything else.
    private static byte[] Texture(int size)
    {
        var rgba = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = ((y * size) + x) * 4;
                rgba[i + 0] = (byte)(x * 7 + y * 3);
                rgba[i + 1] = (byte)(x ^ (y * 5));
                rgba[i + 2] = (byte)(x + y);
                rgba[i + 3] = 255;
            }
        return TxflCodec.EncodeDxt1(rgba, size, size, "meet");
    }
}
