using System.Security.Cryptography;
using System.Diagnostics;
using System.Text.Json;
using SkiaSharp;
using SpriteStudio.Application;
using SpriteStudio.Cli;
using SpriteStudio.Core;
using SpriteStudio.Imaging;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class ExportAndCliTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "SpriteStudio-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SpriteService service = new();
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public ExportAndCliTests() => Directory.CreateDirectory(directory);
    private string Input(bool group = false, SpriteTextureFormat mode = SpriteTextureFormat.Normal)
    {
        var path = Path.Combine(directory, "日本語 sprite.spr"); File.WriteAllBytes(path, SpriteFixture.Create(mode, group)); return path;
    }

    [Fact]
    public async Task ExportWritesCorrectPngAndNeverChangesSourceOrExistingOutput()
    {
        var input = Input(); var before = SHA256.HashData(File.ReadAllBytes(input));
        var sprite = await service.OpenAsync(input, Token);
        var target = Path.Combine(directory, "one.png");
        await service.ExportAsync(sprite, 0, target, cancellationToken: Token);
        using (var png = SKBitmap.Decode(target))
        {
            Assert.Equal(2, png.Width); Assert.Equal(1, png.Height);
            Assert.Equal(new SKColor(0, 255, 0, 255), png.GetPixel(0, 0));
            Assert.Equal(new SKColor(255, 0, 127, 255), png.GetPixel(1, 0));
        }
        var originalPng = File.ReadAllBytes(target);
        await Assert.ThrowsAsync<IOException>(() => service.ExportAsync(sprite, 0, target, cancellationToken: Token));
        Assert.Equal(originalPng, File.ReadAllBytes(target));
        await Assert.ThrowsAsync<IOException>(() => service.ExportAsync(sprite, 0, input, overwrite: true, cancellationToken: Token));
        Assert.Equal(before, SHA256.HashData(File.ReadAllBytes(input)));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task ExportsAlphaAndAllFramesWithStableNamesAndPreflight()
    {
        var sprite = await service.OpenAsync(Input(group: true, mode: SpriteTextureFormat.AlphaTest), Token);
        var paths = await service.ExportAllAsync(sprite, Path.Combine(directory, "all"), cancellationToken: Token);
        Assert.Equal(new[] { "frame0000.png", "frame0001.png", "frame0002.png" }, paths.Select(Path.GetFileName));
        using var png = SKBitmap.Decode(paths[0]);
        Assert.Equal((byte)0, png.GetPixel(1, 0).Alpha);
        File.Delete(paths[0]);
        await Assert.ThrowsAsync<IOException>(() => service.ExportAllAsync(sprite, Path.Combine(directory, "all"), cancellationToken: Token));
        Assert.False(File.Exists(paths[0])); // No partial rewrite before discovering a collision.
        await service.ExportAllAsync(sprite, Path.Combine(directory, "all"), overwrite: true, cancellationToken: Token);
        Assert.True(File.Exists(paths[0]));
    }

    [Fact]
    public async Task CancelledExportLeavesNoOutputAndFailureKeepsExistingBytes()
    {
        var sprite = await service.OpenAsync(Input(), Token);
        var path = Path.Combine(directory, "cancelled.png");
        using var cts = new CancellationTokenSource(); cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.ExportAsync(sprite, 0, path, cancellationToken: cts.Token));
        Assert.False(File.Exists(path));
        Directory.CreateDirectory(path);
        await Assert.ThrowsAnyAsync<IOException>(() => service.ExportAsync(sprite, 0, path, overwrite: true, cancellationToken: Token));
        Assert.Empty(Directory.GetFiles(directory, "*.tmp"));
    }

    [Fact]
    public async Task InfoJsonKeepsStdoutMachineReadableAndSourceUnchanged()
    {
        var input = Input(group: true); var before = File.ReadAllBytes(input);
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(0, await CliRunner.RunAsync(["info", input, "--json"], output, error, Token));
        using var json = JsonDocument.Parse(output.ToString());
        Assert.Equal(2, json.RootElement.GetProperty("version").GetInt32());
        Assert.Equal(3, json.RootElement.GetProperty("frames").GetArrayLength());
        Assert.Equal(2, json.RootElement.GetProperty("entryCount").GetInt32());
        Assert.Equal("", error.ToString()); Assert.Equal(before, File.ReadAllBytes(input));
    }

    [Theory]
    [InlineData()]
    [InlineData("info")]
    [InlineData("unknown-command", "x.spr")]
    [InlineData("info", "x.spr", "--unknown")]
    [InlineData("export", "x.spr", "--frame", "-1", "--output", "x.png")]
    [InlineData("export", "x.spr", "--frame", "2147483648", "--output", "x.png")]
    [InlineData("export", "x.spr", "--all", "--frame", "0", "--output-dir", "out")]
    [InlineData("export", "x.spr", "--all", "--output-dir", "out", "--mode", "wrong")]
    public async Task UsageErrorsReturnTwoAndDoNotWriteStdout(params string[] args)
    {
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(2, await CliRunner.RunAsync(args, output, error, Token));
        Assert.Equal("", output.ToString()); Assert.NotEmpty(error.ToString());
    }

    [Fact]
    public async Task ExportCliHandlesCompositeModeFailureAndFrameRange()
    {
        var input = Input(mode: SpriteTextureFormat.Additive); var target = Path.Combine(directory, "cli.png");
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(0, await CliRunner.RunAsync(["export", input, "--frame", "0", "--output", target, "--mode", "composite", "--background", "#141E28"], output, error, Token));
        using var png = SKBitmap.Decode(target);
        Assert.Equal(new SKColor(20, 255, 40, 255), png.GetPixel(0, 0));
        Assert.Equal(1, await CliRunner.RunAsync(["export", input, "--frame", "0", "--output", target], output, error, Token));
        Assert.Equal(2, await CliRunner.RunAsync(["export", input, "--frame", "9", "--output", target], output, error, Token));
        Assert.Equal(1, await CliRunner.RunAsync(["info", Path.Combine(directory, "missing.spr")], output, error, Token));
    }

    [Fact]
    public async Task DirectoryAliasCannotBypassSourceOverwriteProtection()
    {
        var real = Path.Combine(directory, "real"); var alias = Path.Combine(directory, "alias");
        Directory.CreateDirectory(real);
        if (OperatingSystem.IsWindows())
        {
            var start = new ProcessStartInfo("cmd.exe") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            foreach (var argument in new[] { "/c", "mklink", "/J", alias, real }) start.ArgumentList.Add(argument);
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync(Token);
            Assert.True(process.ExitCode == 0, await process.StandardOutput.ReadToEndAsync(Token) + await process.StandardError.ReadToEndAsync(Token));
        }
        else Directory.CreateSymbolicLink(alias, real);
        try
        {
            var source = Path.Combine(real, "source.spr"); var original = SpriteFixture.Create();
            await File.WriteAllBytesAsync(source, original, Token);
            var sprite = await service.OpenAsync(Path.Combine(alias, "source.spr"), Token);
            await Assert.ThrowsAsync<IOException>(() => service.ExportAsync(sprite, 0, source, overwrite: true, cancellationToken: Token));
            Assert.Equal(original, await File.ReadAllBytesAsync(source, Token));
        }
        finally { Directory.Delete(alias); }
    }

    [Fact]
    public async Task ExplicitPngOverwriteCannotReplaceAnotherSprite()
    {
        var original = SpriteFixture.Create(); var target = Path.Combine(directory, "different.png");
        await File.WriteAllBytesAsync(target, original, Token);
        var sprite = await service.OpenAsync(Input(), Token);
        await Assert.ThrowsAsync<IOException>(() => service.ExportAsync(sprite, 0, target, overwrite: true, cancellationToken: Token));
        Assert.Equal(original, await File.ReadAllBytesAsync(target, Token));
    }

    public void Dispose() { Directory.Delete(directory, recursive: true); }
}
