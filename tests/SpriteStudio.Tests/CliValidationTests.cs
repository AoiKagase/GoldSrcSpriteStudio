using System.Text.Json;
using System.Collections.Immutable;
using SpriteStudio.Cli;
using SpriteStudio.Core;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class CliValidationTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "SpriteStudio-validation-" + Guid.NewGuid().ToString("N"));
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public CliValidationTests() => Directory.CreateDirectory(directory);

    [Theory]
    [InlineData(false, 1, 1, 0, 2)]
    [InlineData(true, 2, 3, 1, 6)]
    public async Task ValidJsonReportsStructuralCountsWithoutPaths(bool group, int entries, int frames, int groups, int pixels)
    {
        var input = Input(SpriteFixture.Create(group: group));
        var original = File.ReadAllBytes(input);
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(0, await CliRunner.RunAsync(["validate", input, "--json"], output, error, Token));
        Assert.Empty(error.ToString());
        using var json = JsonDocument.Parse(output.ToString()); var root = json.RootElement;
        Assert.True(root.GetProperty("structuralValid").GetBoolean());
        Assert.Equal(2, root.GetProperty("version").GetInt32());
        Assert.Equal(entries, root.GetProperty("entryCount").GetInt32());
        Assert.Equal(frames, root.GetProperty("frameCount").GetInt32());
        Assert.Equal(groups, root.GetProperty("groupCount").GetInt32());
        Assert.Equal(pixels, root.GetProperty("totalPixels").GetInt64());
        Assert.Equal(256, root.GetProperty("paletteCount").GetInt32());
        Assert.Equal(0, root.GetProperty("warnings").GetArrayLength());
        Assert.DoesNotContain(input, output.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain(directory, output.ToString(), StringComparison.Ordinal);
        Assert.Equal(original, File.ReadAllBytes(input));
    }

    [Fact]
    public async Task ValidTextReportsOnlyStructuralValidity()
    {
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(0, await CliRunner.RunAsync(["validate", Input(SpriteFixture.Create())], output, error, Token));
        Assert.Equal("Structurally valid SPR v2. Entries: 1; frames: 1; groups: 0; palette: 256; pixels: 2." + Environment.NewLine, output.ToString());
        Assert.Empty(error.ToString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CorruptOrUnsupportedVersionReturnsOneWithoutJsonStdout(bool unsupportedVersion)
    {
        var bytes = unsupportedVersion ? SpriteFixture.WithInt(SpriteFixture.Create(), 4, 3) : new byte[] { 1, 2, 3 };
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(1, await CliRunner.RunAsync(["validate", Input(bytes), "--json"], output, error, Token));
        Assert.Empty(output.ToString()); Assert.NotEmpty(error.ToString());
        Assert.DoesNotContain(directory, error.ToString(), StringComparison.Ordinal);
        if (unsupportedVersion) Assert.Contains("UnsupportedVersion", error.ToString(), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("validate")]
    [InlineData("validate", "")]
    [InlineData("validate", "--json")]
    [InlineData("validate", "input.spr", "--unknown")]
    [InlineData("validate", "input.spr", "--frame", "0")]
    [InlineData("validate", "input.spr", "--json", "--json")]
    [InlineData("validate", "input.spr", "--json=true")]
    [InlineData("validate", "input.spr", "extra.spr")]
    public async Task InvalidArgumentsReturnTwoWithoutStdout(params string[] args)
    {
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(2, await CliRunner.RunAsync(args, output, error, Token));
        Assert.Empty(output.ToString()); Assert.NotEmpty(error.ToString());
    }

    [Fact]
    public async Task MissingInputReturnsOneWithoutExposingRuntimePaths()
    {
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(1, await CliRunner.RunAsync(["validate", Path.Combine(directory, "missing.spr"), "--json"], output, error, Token));
        Assert.Empty(output.ToString());
        Assert.Equal("Unable to read input sprite." + Environment.NewLine, error.ToString());
    }

    [Fact]
    public async Task CanceledValidationReturnsOneAndDoesNotWriteSuccess()
    {
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(1, await CliRunner.RunAsync(["validate", Input(SpriteFixture.Create()), "--json"], output, error, new CancellationToken(true)));
        Assert.Empty(output.ToString()); Assert.Equal("Cancelled." + Environment.NewLine, error.ToString());
    }

    [Fact]
    public async Task HeaderFrameMismatchIsRejected()
    {
        var bytes = SpriteFixture.WithInt(SpriteFixture.Create(), 20, 1);
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(1, await CliRunner.RunAsync(["validate", Input(bytes), "--json"], output, error, Token));
        Assert.Empty(output.ToString()); Assert.Contains("InvalidValue", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task StructurallyValidFramesAbove256PixelsAreAccepted()
    {
        using var source = new MemoryStream(SpriteFixture.Create());
        var document = SprDecoder.Read(source, cancellationToken: Token) with
        {
            MaxWidth = 300,
            FrameEntries = [new SingleFrame(new(-150, 0, 300, 1, new byte[300].ToImmutableArray()))]
        };
        using var encoded = new MemoryStream(); SprEncoder.Write(encoded, document, cancellationToken: Token);
        using var output = new StringWriter(); using var error = new StringWriter();
        Assert.Equal(0, await CliRunner.RunAsync(["validate", Input(encoded.ToArray()), "--json"], output, error, Token));
        using var json = JsonDocument.Parse(output.ToString());
        Assert.True(json.RootElement.GetProperty("structuralValid").GetBoolean());
        Assert.Equal(300, json.RootElement.GetProperty("totalPixels").GetInt64());
        Assert.Empty(error.ToString());
    }

    private string Input(byte[] bytes)
    {
        var path = Path.Combine(directory, "input.spr"); File.WriteAllBytes(path, bytes); return path;
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
