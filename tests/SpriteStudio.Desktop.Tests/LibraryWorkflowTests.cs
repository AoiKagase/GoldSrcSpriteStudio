using Avalonia.Headless.XUnit;
using SpriteStudio.Application;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using SpriteStudio.Tests;
using Xunit;

namespace SpriteStudio.Desktop.Tests;

public sealed class LibraryWorkflowTests
{
    [AvaloniaFact]
    public async Task QuakeOpenWithPaletteCreatesAnUnsavedV2AndKeepsTheSource()
    {
        var root = Path.Combine(Path.GetTempPath(), "sprite-quake-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var source = Path.Combine(root, "quake.spr"); var palette = Path.Combine(root, "palette.lmp");
            using (var stream = File.Create(source))
            using (var writer = new BinaryWriter(stream))
            {
                writer.Write("IDSP"u8); writer.Write(1); writer.Write(2); writer.Write(2f);
                writer.Write(2); writer.Write(1); writer.Write(1); writer.Write(0f); writer.Write(0);
                writer.Write(0); writer.Write(-1); writer.Write(1); writer.Write(2); writer.Write(1); writer.Write(new byte[] { 7, 255 });
            }
            File.WriteAllBytes(palette, Enumerable.Range(0, 768).Select(i => (byte)(i / 3)).ToArray());
            var before = File.ReadAllBytes(source);
            using var model = new DesktopViewModel();
            await model.OpenPathAsync(source, TestContext.Current.CancellationToken, _ => Task.FromResult<string?>(palette));
            Assert.False(model.HasError); Assert.True(model.IsDirty);
            Assert.Equal(2, model.Current!.Document.Version); Assert.Equal("", model.Current.SourcePath);
            Assert.Equal(new byte[] { 7, 255 }, model.SelectedFrame!.Pixels.ToArray());
            Assert.Equal(before, File.ReadAllBytes(source));
        }
        finally
        {
            Assert.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar,
                Path.GetFullPath(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            Directory.Delete(root, true);
        }
    }
    [AvaloniaTheory]
    [InlineData("UnauthorizedAccessException", "BatchAccessDenied")]
    [InlineData("UnsupportedVersion", "BatchUnsupportedVersion")]
    [InlineData("LimitExceeded", "BatchLimitExceeded")]
    [InlineData("Truncated", "BatchCorruptInput")]
    [InlineData("InvalidDataException", "BatchInvalidSheet")]
    public void BatchFailureExplainsTheRecoveryAction(string code, string key)
    {
        using var model = new DesktopViewModel();
        Assert.Equal(model.Strings[key], model.DescribeBatchItem(new("example.spr", "item00001", false, code)));
    }

    [AvaloniaFact]
    public async Task HeaderProbeBlocksEditsAndAnOlderOpenCannotReplaceANewerDocument()
    {
        var root = Path.Combine(Path.GetTempPath(), "sprite-probe-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var probe = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            var first = Path.Combine(root, "first.spr"); var second = Path.Combine(root, "second.spr");
            File.WriteAllBytes(first, SpriteFixture.Create()); File.WriteAllBytes(second, SpriteFixture.Create(group: true));
            using var model = new DesktopViewModel(quakeDetector: (path, _) =>
            {
                if (path != first) return Task.FromResult(false);
                started.TrySetResult(); return probe.Task;
            });
            Assert.True(await model.NewDocumentAsync(TestContext.Current.CancellationToken));
            var original = model.Current;
            var opening = model.OpenPathAsync(first, TestContext.Current.CancellationToken, _ => Task.FromResult<string?>(null));
            await started.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            Assert.True(model.IsBusy);
            Assert.False(await model.EditAsync(doc => SpriteEdits.SetOrigin(doc, 0, 12, 34), TestContext.Current.CancellationToken));
            Assert.Same(original, model.Current);
            await model.OpenPathAsync(second, TestContext.Current.CancellationToken, _ => Task.FromResult<string?>(null));
            var latest = model.Current;
            probe.TrySetResult(false); await opening;
            Assert.Same(latest, model.Current); Assert.Equal(second, model.Current!.SourcePath);
            Assert.True(await model.EditAsync(doc => SpriteEdits.SetOrigin(doc, 0, 12, 34), TestContext.Current.CancellationToken));
            Assert.True(model.IsDirty); Assert.Equal(12, model.SelectedFrame!.OriginX);
        }
        finally
        {
            probe.TrySetCanceled();
            Assert.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar,
                Path.GetFullPath(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            Directory.Delete(root, true);
        }
    }
    [AvaloniaFact]
    public async Task SheetImportIsANewUnsavedDocumentAndFailedImportKeepsTheCurrentOne()
    {
        var root = Path.Combine(Path.GetTempPath(), "sprite-sheet-ui-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            using var model = new DesktopViewModel();
            Assert.True(await model.NewDocumentAsync(TestContext.Current.CancellationToken));
            var original = model.Current;
            Assert.False(await model.ImportSheetAsync(Path.Combine(root, "missing"), TestContext.Current.CancellationToken));
            Assert.Same(original, model.Current); Assert.True(model.IsDirty);
            var doc = SprDecoder.Read(new MemoryStream(SpriteFixture.Create(group: true)), cancellationToken: TestContext.Current.CancellationToken);
            var sheet = Path.Combine(root, "sheet");
            await new SpriteSheetService().ExportAsync(new("", doc), sheet, TestContext.Current.CancellationToken);
            Assert.True(await model.ImportSheetAsync(sheet, TestContext.Current.CancellationToken));
            Assert.Equal(doc.Flatten().Length, model.FrameCount);
            Assert.True(model.IsDirty); Assert.Equal("", model.Current!.SourcePath);
            Assert.False(model.CanUndo);
        }
        finally
        {
            Assert.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar,
                Path.GetFullPath(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
            Directory.Delete(root, true);
        }
    }
}
