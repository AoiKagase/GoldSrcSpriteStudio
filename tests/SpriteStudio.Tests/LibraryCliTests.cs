using System.Text.Json;
using SpriteStudio.Cli;
using SpriteStudio.Formats;
using Xunit;

namespace SpriteStudio.Tests;

public sealed class LibraryCliTests
{
    [Fact]
    public async Task SheetCommandsRoundTripAndRefuseExistingOutputs()
    {
        var root = Scratch();
        try
        {
            var input = Path.Combine(root, "input.spr"); File.WriteAllBytes(input, SpriteFixture.Create(group: true));
            var sheet = Path.Combine(root, "sheet"); var output = Path.Combine(root, "output.spr");
            Assert.Equal(0, await Run(["sheet-export", input, "--output-dir", sheet]));
            Assert.True(File.Exists(Path.Combine(sheet, "sheet.json")));
            Assert.Equal(1, await Run(["sheet-export", input, "--output-dir", sheet]));
            Assert.Equal(0, await Run(["sheet-import", sheet, "--output", output]));
            using var stream = File.OpenRead(output);
            var doc = SprDecoder.Read(stream, cancellationToken: TestContext.Current.CancellationToken);
            Assert.IsType<SpriteStudio.Core.FrameGroup>(doc.FrameEntries[1]);
            Assert.Equal(1, await Run(["sheet-import", sheet, "--output", input]));
            Assert.Equal(SpriteFixture.Create(group: true), File.ReadAllBytes(input));
        }
        finally { Remove(root); }
    }
    [Fact]
    public async Task BatchReportsPartialFailuresAndPreservesInputs()
    {
        var root = Scratch();
        try
        {
            var input = Path.Combine(root, "input"); Directory.CreateDirectory(input);
            File.WriteAllBytes(Path.Combine(input, "good.spr"), SpriteFixture.Create());
            File.WriteAllBytes(Path.Combine(input, "bad.spr"), [1, 2, 3]);
            var output = new StringWriter(); var error = new StringWriter();
            var code = await CliRunner.RunAsync(["batch-export", input, "--output-dir", Path.Combine(root, "batch"), "--json"], output, error, TestContext.Current.CancellationToken);
            Assert.Equal(1, code);
            using var report = JsonDocument.Parse(output.ToString());
            Assert.Equal(1, report.RootElement.GetProperty("succeeded").GetInt32());
            Assert.Equal(1, report.RootElement.GetProperty("failed").GetInt32());
            Assert.DoesNotContain(root, output.ToString());
            Assert.Equal(new byte[] { 1, 2, 3 }, File.ReadAllBytes(Path.Combine(input, "bad.spr")));
        }
        finally { Remove(root); }
    }
    [Theory]
    [InlineData("sheet-export")]
    [InlineData("sheet-import")]
    [InlineData("batch-export")]
    [InlineData("convert-quake")]
    public async Task LibraryCommandsRejectMissingAndUnknownArguments(string command)
    {
        Assert.Equal(2, await Run([command]));
        Assert.Equal(2, await Run([command, "example.spr", "--unknown", "value"]));
    }
    [Fact]
    public async Task QuakeConversionRequiresPaletteAndWritesOnlyANewGoldSrcFile()
    {
        var root = Scratch();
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
            var output = Path.Combine(root, "goldsrc.spr");
            Assert.Equal(0, await Run(["convert-quake", source, "--palette", palette, "--output", output]));
            using var input = File.OpenRead(output);
            var doc = SprDecoder.Read(input, cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(2, doc.Version); Assert.Equal(new byte[] { 7, 255 }, doc.Flatten()[0].Frame.Pixels.ToArray());
            Assert.Equal(1, await Run(["convert-quake", source, "--palette", palette, "--output", source]));
            Assert.Equal(before, File.ReadAllBytes(source));
        }
        finally { Remove(root); }
    }
    private static Task<int> Run(string[] args) => CliRunner.RunAsync(args, new StringWriter(), new StringWriter(), TestContext.Current.CancellationToken);
    private static string Scratch()
    {
        var root = Path.Combine(Path.GetTempPath(), "sprite-library-cli-" + Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); return root;
    }
    private static void Remove(string root)
    {
        Assert.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath())) + Path.DirectorySeparatorChar,
            Path.GetFullPath(root), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        Directory.Delete(root, true);
    }
}
