using SpriteStudio.Application;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class BatchExportTests
{
    [Fact]
    public async Task ContinuesAfterFailureAndMatchesIndividualPng()
    {
        var token = TestContext.Current.CancellationToken;
        using var workspace = new ExportTestDirectory();
        var valid = Path.Combine(workspace.Path, "sample.spr");
        var source = SpriteFixture.Create(group: true);
        await File.WriteAllBytesAsync(valid, source, token);
        var root = Path.Combine(workspace.Path, "batch");
        var service = new BatchExportService();
        var observed = new List<BatchExportProgress>();
        var result = await service.ExportAsync([Path.Combine(workspace.Path, "missing.spr"), valid], root,
            progress: new CallbackProgress(observed.Add), cancellationToken: token);
        Assert.False(result.Canceled);
        Assert.False(result.Items[0].Success);
        Assert.DoesNotContain(workspace.Path, result.Items[0].ErrorCode!);
        Assert.False(Directory.Exists(Path.Combine(root, "item00001")));
        Assert.True(result.Items[1].Success);
        Assert.Equal(Path.Combine(root, "item00002"), result.Items[1].OutputDirectory);
        Assert.Equal(new BatchExportProgress(2, 2), observed[^1]);
        var sprites = new SpriteService();
        var individual = await sprites.ExportAllAsync(await sprites.OpenAsync(valid, token),
            Path.Combine(workspace.Path, "one"), cancellationToken: token);
        foreach (var path in individual)
            Assert.Equal(await File.ReadAllBytesAsync(path, token),
                await File.ReadAllBytesAsync(Path.Combine(root, "item00002", Path.GetFileName(path)), token));
        await Assert.ThrowsAnyAsync<IOException>(() => service.ExportAsync([valid], root, cancellationToken: token));
        Assert.Equal(source, await File.ReadAllBytesAsync(valid, token));
    }

    [Fact]
    public async Task CancellationKeepsCompletedItemOnly()
    {
        using var workspace = new ExportTestDirectory();
        var valid = Path.Combine(workspace.Path, "sample.spr");
        await File.WriteAllBytesAsync(valid, SpriteFixture.Create(), TestContext.Current.CancellationToken);
        var root = Path.Combine(workspace.Path, "batch");
        using var cancellation = new CancellationTokenSource();
        var result = await new BatchExportService().ExportAsync([valid, valid], root, sheets: true,
            progress: new CallbackProgress(value => { if (value.Completed == 1) cancellation.Cancel(); }),
            cancellationToken: cancellation.Token);
        Assert.True(result.Canceled);
        Assert.True(Assert.Single(result.Items).Success);
        Assert.Equal(Path.Combine(root, "item00001"), Assert.Single(Directory.GetDirectories(root)));
        Assert.True(File.Exists(Path.Combine(root, "item00001", "sheet.png")));
    }

    private sealed class CallbackProgress(Action<BatchExportProgress> callback) : IProgress<BatchExportProgress>
    {
        public void Report(BatchExportProgress value) => callback(value);
    }
}
