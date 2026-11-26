using SpriteStudio.Application;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class LibraryTests
{
    [Fact]
    public async Task ScansSpriteNamesInOrderAndHonorsRecursiveOption()
    {
        using var directory = new LibraryTestDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "a"));
        directory.Write("z.SPR", [1, 2]);
        directory.Write(Path.Combine("a", "test.spr"), [1]);
        directory.Write("ignored.spr.txt", []);
        var service = new SpriteLibraryService();

        var recursive = await service.ScanAsync(directory.Path, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal([Path.Combine("a", "test.spr"), "z.SPR"], recursive.Assets.Select(asset => asset.RelativePath));
        Assert.Equal(2, recursive.Assets[1].Length);
        Assert.Equal(File.GetLastWriteTimeUtc(recursive.Assets[1].Path), recursive.Assets[1].LastWriteTimeUtc);
        var topLevel = await service.ScanAsync(directory.Path, recursive: false, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal("z.SPR", Assert.Single(topLevel.Assets).RelativePath);
    }

    [Fact]
    public async Task StopsAtTheAssetLimit()
    {
        using var directory = new LibraryTestDirectory();
        for (var index = 0; index <= 50_000; index++)
            directory.Write($"{index:D5}.spr", []);

        var result = await new SpriteLibraryService().ScanAsync(directory.Path, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(50_000, result.Assets.Length);
        Assert.True(result.LimitReached);
    }

    [Fact]
    public async Task CancelsDuringEnumeration()
    {
        using var directory = new LibraryTestDirectory();
        directory.Write("first.spr", []);
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new SpriteLibraryService().ScanAsync(
            directory.Path, progress: new ImmediateProgress(_ => cancellation.Cancel()), cancellationToken: cancellation.Token));
    }

    [Fact]
    public async Task ReportsMissingRoot()
    {
        using var directory = new LibraryTestDirectory();
        var result = await new SpriteLibraryService().ScanAsync(
            Path.Combine(directory.Path, "missing"), cancellationToken: TestContext.Current.CancellationToken);
        Assert.Empty(result.Assets);
        Assert.Equal(1, result.SkippedDirectories);
    }

    [Fact]
    public async Task DoesNotFollowChildDirectoryLinks()
    {
        using var directory = new LibraryTestDirectory();
        using var outside = new LibraryTestDirectory();
        outside.Write("outside.spr", []);
        var link = Path.Combine(directory.Path, "alias");
        if (OperatingSystem.IsWindows())
        {
            using var command = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/d /c mklink /J \"{link}\" \"{outside.Path}\"",
                UseShellExecute = false,
                RedirectStandardOutput = true,
                CreateNoWindow = true
            })!;
            await command.WaitForExitAsync(TestContext.Current.CancellationToken);
            Assert.Equal(0, command.ExitCode);
        }
        else
        {
            Directory.CreateSymbolicLink(link, outside.Path);
        }

        try
        {
            Assert.Empty((await new SpriteLibraryService().ScanAsync(
                directory.Path, cancellationToken: TestContext.Current.CancellationToken)).Assets);
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    private sealed class ImmediateProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }
}

internal sealed class LibraryTestDirectory : IDisposable
{
    public string Path { get; } = Directory.CreateTempSubdirectory().FullName;

    public string Write(string name, byte[] data)
    {
        var path = System.IO.Path.Combine(Path, name);
        File.WriteAllBytes(path, data);
        return path;
    }

    public void Dispose() => Directory.Delete(Path, recursive: true);
}
