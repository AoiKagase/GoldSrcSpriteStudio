using System.Security.Cryptography;
using SpriteStudio.Application;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class SprSaveTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "sprite-save-test-" + Guid.NewGuid().ToString("N"));
    public SprSaveTests() => Directory.CreateDirectory(directory);
    public void Dispose() => Directory.Delete(directory, true);

    [Fact]
    public async Task UnchangedSaveAsIsByteExactAndLeavesOriginalUntouched()
    {
        var bytes = SpriteFixture.Create(group: true);
        var source = Path.Combine(directory, "source.spr");
        File.WriteAllBytes(source, bytes);
        var opened = await new SpriteService().OpenAsync(source, TestContext.Current.CancellationToken);
        var target = Path.Combine(directory, "copy.spr");
        var saved = await new SpriteSaveService().SaveAsync(opened, target, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(bytes, File.ReadAllBytes(source));
        Assert.Equal(bytes, File.ReadAllBytes(target));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(bytes)), saved.SourceHash);
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task ExplicitSaveReplacesOriginalOnlyAfterValidEncoding()
    {
        var source = Path.Combine(directory, "source.spr");
        File.WriteAllBytes(source, SpriteFixture.Create(group: true));
        var opened = await new SpriteService().OpenAsync(source, TestContext.Current.CancellationToken);
        var changed = opened with { Document = SpriteEdits.SetOrigin(opened.Document, 2, -77, 88) };
        await new SpriteSaveService().SaveAsync(changed, source, overwrite: true, cancellationToken: TestContext.Current.CancellationToken);
        using var stream = File.OpenRead(source);
        var decoded = SprDecoder.Read(stream, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(-77, decoded.Flatten()[2].Frame.OriginX);
        Assert.Equal(opened.Document.Palette, changed.Document.Palette);
        Assert.Equal<byte>(opened.Document.Flatten()[2].Frame.Pixels, decoded.Flatten()[2].Frame.Pixels);
    }

    [Fact]
    public async Task ExternalChangeAndNonSpriteOutputAreProtected()
    {
        var source = Path.Combine(directory, "source.spr");
        File.WriteAllBytes(source, SpriteFixture.Create());
        var opened = await new SpriteService().OpenAsync(source, TestContext.Current.CancellationToken);
        var external = SpriteFixture.WithInt(SpriteFixture.Create(), 814, -91);
        File.WriteAllBytes(source, external);
        await Assert.ThrowsAsync<IOException>(() => new SpriteSaveService().SaveAsync(opened, source, true, TestContext.Current.CancellationToken));
        Assert.Equal(external, File.ReadAllBytes(source));
        var unrelated = Path.Combine(directory, "unrelated.spr");
        File.WriteAllBytes(unrelated, [1, 2, 3, 4]);
        await Assert.ThrowsAnyAsync<IOException>(() => new SpriteSaveService().SaveAsync(opened, unrelated, true, TestContext.Current.CancellationToken));
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, File.ReadAllBytes(unrelated));
    }

    [Fact]
    public async Task InvalidModelAndCancellationNeverModifyDestination()
    {
        var source = Path.Combine(directory, "source.spr");
        var bytes = SpriteFixture.Create();
        File.WriteAllBytes(source, bytes);
        var opened = await new SpriteService().OpenAsync(source, TestContext.Current.CancellationToken);
        await Assert.ThrowsAnyAsync<Exception>(() => new SpriteSaveService().SaveAsync(opened with { Document = opened.Document with { MaxWidth = 0 } }, source, true, TestContext.Current.CancellationToken));
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SpriteSaveService().SaveAsync(opened, source, true, cancellation.Token));
        Assert.Equal(bytes, File.ReadAllBytes(source));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task ExistingDestinationRequiresExplicitOverwrite()
    {
        var source = Path.Combine(directory, "source.spr");
        var bytes = SpriteFixture.Create();
        File.WriteAllBytes(source, bytes);
        var opened = await new SpriteService().OpenAsync(source, TestContext.Current.CancellationToken);
        await Assert.ThrowsAsync<IOException>(() => new SpriteSaveService().SaveAsync(opened, source, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Equal(bytes, File.ReadAllBytes(source));
    }

    [Fact]
    public async Task ReadOnlyCommitFailureRetainsOriginalAndCleansTemporaryFile()
    {
        Assert.SkipWhen(!OperatingSystem.IsWindows(), "Windows replacement permissions are required for this test.");
        var source = Path.Combine(directory, "readonly.spr");
        var bytes = SpriteFixture.Create(); File.WriteAllBytes(source, bytes);
        var opened = await new SpriteService().OpenAsync(source, TestContext.Current.CancellationToken);
        File.SetAttributes(source, FileAttributes.ReadOnly);
        try
        {
            var error = await Record.ExceptionAsync(() => new SpriteSaveService().SaveAsync(opened, source, true, TestContext.Current.CancellationToken));
            Assert.True(error is IOException or UnauthorizedAccessException);
            Assert.Equal(bytes, File.ReadAllBytes(source));
            Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
        }
        finally { File.SetAttributes(source, FileAttributes.Normal); }
    }

    [Fact]
    public async Task SourceAliasCannotBypassExternalChangeDetection()
    {
        var actual = Path.Combine(directory, "actual"); Directory.CreateDirectory(actual);
        var alias = Path.Combine(directory, "alias");
        if (OperatingSystem.IsWindows())
        {
            var start = new System.Diagnostics.ProcessStartInfo("cmd.exe")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "/c", "mklink", "/J", alias, actual }) start.ArgumentList.Add(argument);
            using var process = System.Diagnostics.Process.Start(start)!;
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.True(process.ExitCode == 0, "Directory alias creation failed.");
        }
        else Directory.CreateSymbolicLink(alias, actual);
        try
        {
            var source = Path.Combine(actual, "source.spr"); File.WriteAllBytes(source, SpriteFixture.Create());
            var opened = await new SpriteService().OpenAsync(Path.Combine(alias, "source.spr"), TestContext.Current.CancellationToken);
            var external = SpriteFixture.WithInt(SpriteFixture.Create(), 814, -81); File.WriteAllBytes(source, external);
            await Assert.ThrowsAsync<IOException>(() => new SpriteSaveService().SaveAsync(opened, source, true, TestContext.Current.CancellationToken));
            Assert.Equal(external, File.ReadAllBytes(source));
        }
        finally { Directory.Delete(alias); }
    }
}
