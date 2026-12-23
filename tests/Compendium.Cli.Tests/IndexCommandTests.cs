using Compendium.Cli;
using Compendium.Okf;

namespace Compendium.Cli.Tests;

public class IndexCommandTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("compendium-index-cli-").FullName;

    public IndexCommandTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "systems"));
        File.WriteAllText(Path.Combine(_root, "systems", "a.md"), "---\ntype: System\ntitle: A\ndescription: First.\n---\n\nBody\n");
        File.WriteAllText(Path.Combine(_root, "index.md"), "# Mine\n\n* [A](systems/a.md)\n");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    [Fact]
    public async Task WriteAddsMissingIndexesOnly()
    {
        Assert.Equal(0, await IndexCommand.RunAsync(["index", "--bundle", _root, "--write"]));

        Assert.Equal("# Mine\n\n* [A](systems/a.md)\n", File.ReadAllText(Path.Combine(_root, "index.md")));
        Assert.StartsWith(BundleIndex.GeneratedMarker, File.ReadAllText(Path.Combine(_root, "systems", "index.md")));
    }

    [Fact]
    public async Task UnknownFolderFails() =>
        Assert.Equal(1, await IndexCommand.RunAsync(["index", "--bundle", _root, "--folder", "nope"]));
}
