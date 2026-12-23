using Compendium.Web.Services;
using Microsoft.Extensions.Configuration;

namespace Compendium.Web.Tests;

public class BundleCatalogTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-catalog-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Folder(string relative) => Directory.CreateDirectory(Path.Combine(_dir, relative)).FullName;

    [Fact]
    public void BundleInsideAnotherIsRejected()
    {
        var outer = Folder("cui");
        var inner = Folder("cui/project-x");

        var error = Assert.Throws<InvalidOperationException>(() => new BundleCatalog(
            [new BundleEntry("cui", "CUI", outer, "CUI"), new BundleEntry("project-x", "Project X", inner, null)],
            allowFolderAccess: false));

        Assert.Contains("overlap", error.Message);
    }

    [Fact]
    public void BundleContainingAnotherIsRejected()
    {
        var inner = Folder("all/project-x");
        var outer = Path.Combine(_dir, "all");

        Assert.Throws<InvalidOperationException>(() => new BundleCatalog(
            [new BundleEntry("project-x", "Project X", inner, null), new BundleEntry("all", "All", outer, null)],
            allowFolderAccess: false));
    }

    [Fact]
    public void BundleLinkedIntoAnotherIsRejected()
    {
        // The link's target goes through another link (as /var does on macOS), so both must be followed.
        var restricted = Folder("real/restricted");
        var open = Folder("open");
        var alias = Path.Combine(_dir, "alias");
        var link = Path.Combine(open, "inner");
        try
        {
            Directory.CreateSymbolicLink(alias, Path.Combine(_dir, "real"));
            Directory.CreateSymbolicLink(link, Path.Combine(alias, "restricted"));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return;
        }

        Assert.Throws<InvalidOperationException>(() => new BundleCatalog(
            [new BundleEntry("restricted", "Restricted", restricted, null), new BundleEntry("linked", "Linked", link, null)],
            allowFolderAccess: false));
    }

    [Fact]
    public void SameIdTwiceIsRejected()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new BundleCatalog(
            [new BundleEntry("a", "A", Folder("a"), null), new BundleEntry("a", "B", Folder("b"), null)],
            allowFolderAccess: false));

        Assert.Contains("used twice", error.Message);
    }

    [Theory]
    [InlineData("Upper")]
    [InlineData("../up")]
    [InlineData("-dash")]
    [InlineData("")]
    public void IdThatIsNotASlugIsRejected(string id)
    {
        Assert.Throws<InvalidOperationException>(() => new BundleCatalog(
            [new BundleEntry(id, "A", Folder("a"), null)], allowFolderAccess: false));
    }

    [Fact]
    public void MissingFolderIsRejected()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new BundleCatalog(
            [new BundleEntry("gone", "Gone", Path.Combine(_dir, "gone"), null)], allowFolderAccess: false));

        Assert.Contains("not found", error.Message);
    }

    [Fact]
    public void OpenFolderIsRefusedWithoutFolderAccess()
    {
        var catalog = new BundleCatalog([], allowFolderAccess: false);

        var error = Assert.Throws<InvalidOperationException>(() => catalog.OpenFolder(Folder("a")));

        Assert.Contains("only serves the bundles in its configuration", error.Message);
        Assert.Empty(catalog.Entries);
    }

    [Fact]
    public void OpenFolderInsideAConfiguredBundleIsRefused()
    {
        var catalog = new BundleCatalog([new BundleEntry("cui", "CUI", Folder("cui"), "CUI")], allowFolderAccess: true);

        Assert.Throws<InvalidOperationException>(() => catalog.OpenFolder(Folder("cui/systems")));
    }

    [Fact]
    public void OpeningTheSameFolderTwiceReturnsOneBundle()
    {
        var catalog = new BundleCatalog([], allowFolderAccess: true);
        var folder = Folder("My Catalog");

        var first = catalog.OpenFolder(folder);
        var second = catalog.OpenFolder(folder + Path.DirectorySeparatorChar);

        Assert.Equal("my-catalog", first.Id);
        Assert.Same(first, second);
        Assert.Single(catalog.Entries);
    }

    [Fact]
    public void ConfigurationListsBundlesWithMarkings()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Compendium:AllowFolderAccess"] = "false",
            ["Compendium:Bundles:0:Id"] = "hr",
            ["Compendium:Bundles:0:Name"] = "HR",
            ["Compendium:Bundles:0:Path"] = Folder("hr"),
            ["Compendium:Bundles:0:Marking"] = "CUI",
            ["Compendium:Bundles:1:Path"] = Folder("Public Docs"),
            ["Compendium:BundlePath"] = Folder("ignored"),
        }).Build();

        var catalog = BundleCatalog.FromConfiguration(config);

        Assert.False(catalog.AllowFolderAccess);
        Assert.Equal(["hr", "public-docs"], catalog.Entries.Select(e => e.Id));
        Assert.Equal("CUI", catalog.Find("hr")!.Marking);
        Assert.Null(catalog.Find("public-docs")!.Marking);
    }
}
