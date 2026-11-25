using Avalonia.Headless.XUnit;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Desktop.Tests;

public sealed class EditorGuiTests
{
    [AvaloniaFact]
    public async Task NewEditUndoRedoSaveAndReloadKeepTheIndexedDocument()
    {
        using var model = new DesktopViewModel();
        Assert.True(await model.NewDocumentAsync(TestContext.Current.CancellationToken));
        Assert.True(model.IsDirty);
        var original = model.Current!.Document;
        Assert.True(await model.EditAsync(doc => SpriteEdits.SetOrigin(doc, 0, -17, 23), TestContext.Current.CancellationToken));
        Assert.True(model.CanUndo);
        model.UndoEdit(); Assert.Same(original, model.Current.Document);
        model.RedoEdit(); Assert.Equal(-17, model.SelectedFrame!.OriginX);
        var directory = Path.Combine(Path.GetTempPath(), "sprite-editor-gui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var target = Path.Combine(directory, "edited.spr");
            Assert.True(await model.SaveSpriteAsync(target, false, TestContext.Current.CancellationToken));
            Assert.False(model.IsDirty);
            using var reopened = new DesktopViewModel();
            await reopened.OpenPathAsync(target, TestContext.Current.CancellationToken);
            Assert.False(reopened.IsDirty);
            Assert.Equal(-17, reopened.SelectedFrame!.OriginX);
            Assert.Equal<byte>(model.SelectedFrame.Pixels, reopened.SelectedFrame.Pixels);
            model.UndoEdit(); Assert.True(model.IsDirty);
            model.RedoEdit(); Assert.False(model.IsDirty);
        }
        finally { Directory.Delete(directory, true); }
    }

    [AvaloniaFact]
    public async Task ImportThenInvalidEditPreservesTheCurrentDocumentAndHistory()
    {
        using var model = new DesktopViewModel();
        var image = new RgbaImage(2, 1, [255, 0, 0, 255, 0, 0, 0, 0]);
        Assert.True(await model.ImportImagesAsync([image], new(SpriteTextureFormat.AlphaTest, false, 128, new(255, 255, 255)), cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(1, model.FrameCount);
        Assert.True(model.IsDirty);
        Assert.Equal(255, model.SelectedFrame!.Pixels[1]);
        var before = model.Current!.Document;
        Assert.False(await model.EditAsync(doc => SpriteEdits.RemoveFrame(doc, 0), TestContext.Current.CancellationToken));
        Assert.Same(before, model.Current.Document);
        Assert.False(model.CanUndo);
        Assert.True(model.HasError);
        Assert.True(await model.EditAsync(doc => SpriteEdits.SetOrigin(doc, 0, 0, 0), TestContext.Current.CancellationToken));
        Assert.False(model.HasError);
    }
}
