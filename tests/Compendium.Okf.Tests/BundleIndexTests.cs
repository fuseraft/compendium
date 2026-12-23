namespace Compendium.Okf.Tests;

public class BundleIndexTests
{
    private static TestBundle Sample() => new(
        ("systems/billing.md", TestBundle.Concept("Billing", "Owns invoices.")),
        ("systems/inventory.md", TestBundle.Concept("Inventory", "Tracks stock.")),
        ("systems/legacy/mainframe.md", TestBundle.Concept("Mainframe", "The old one.")),
        ("processes/fulfillment.md", "---\ntype: Process\ntitle: Fulfillment\ndescription: Order to shipment.\n---\n\nSteps\n"),
        ("overview.md", TestBundle.Concept("Overview", "Start here.")));

    [Fact]
    public void WithoutIndexMdTheRootListsFoldersAndConcepts()
    {
        using var b = Sample();

        var index = BundleIndex.For(b.Load(), "")!;

        Assert.False(index.HandWritten);
        var text = BundleIndex.Render(index);
        Assert.Contains("# Folders", text);
        Assert.Contains("* [processes](processes/) - 1 concept", text);
        Assert.Contains("* [systems](systems/) - 3 concepts", text);
        Assert.Contains("* [Overview](overview.md) - Start here.", text);
    }

    [Fact]
    public void SubfolderLinksAreRelativeToIt()
    {
        using var b = Sample();

        var text = BundleIndex.Render(BundleIndex.For(b.Load(), "systems/")!);

        Assert.Contains("* [legacy](legacy/) - 1 concept", text);
        Assert.Contains("* [Billing](billing.md) - Owns invoices.", text);
        Assert.DoesNotContain("Mainframe", text);
    }

    [Theory]
    [InlineData("../")]
    [InlineData("nowhere")]
    [InlineData("systems/../..")]
    public void UnknownFoldersHaveNoIndex(string folder)
    {
        using var b = Sample();

        Assert.Null(BundleIndex.For(b.Load(), folder));
    }

    [Fact]
    public void HandWrittenIndexKeepsItsSectionsAndListsWhatItLeftOut()
    {
        using var b = Sample();
        b.Write("index.md", "# Core\n\n* [Billing](systems/billing.md) - The money system\n* [Gone](systems/gone.md) - deleted\n");

        var index = BundleIndex.For(b.Load(), "")!;

        Assert.True(index.HandWritten);
        Assert.Equal(["Core", BundleIndex.UnlistedHeading], index.Sections.Select(s => s.Heading));
        var core = index.Sections[0].Entries.Single();
        Assert.Equal(("systems/billing", "The money system"), (core.ConceptId, core.Description));
        var unlisted = index.Sections[1].Entries;
        Assert.Contains(unlisted, e => e.Directory == "processes");
        Assert.Contains(unlisted, e => e.ConceptId == "overview");
        Assert.DoesNotContain(unlisted, e => e.Directory == "systems");
    }

    [Fact]
    public void EntryWithoutDescriptionTakesTheConcepts()
    {
        using var b = Sample();
        b.Write("systems/index.md", "# Systems\n\n* [Billing](billing.md)\n* [Legacy](legacy/)\n* [Inventory](inventory.md)\n");

        var entries = BundleIndex.For(b.Load(), "systems")!.Sections.Single().Entries;

        Assert.Equal("Owns invoices.", entries[0].Description);
        Assert.Equal("systems/legacy", entries[1].Directory);
    }

    [Fact]
    public void WriteFillsMissingIndexesAndLeavesHandWrittenOnesAlone()
    {
        using var b = Sample();
        b.Write("systems/index.md", "# Mine\n\n* [Billing](billing.md)\n");

        var written = BundleIndex.Write(b.Load());

        Assert.Equal(["index.md", "processes/index.md", "systems/legacy/index.md"], written);
        Assert.Equal("# Mine\n\n* [Billing](billing.md)\n", b.Read("systems/index.md"));
        Assert.StartsWith(BundleIndex.GeneratedMarker, b.Read("index.md"));
        Assert.Empty(BundleIndex.Write(b.Load()));
    }

    [Fact]
    public void GeneratedIndexIsRebuiltNotTrusted()
    {
        using var b = Sample();
        BundleIndex.Write(b.Load());
        b.Write("systems/payments.md", TestBundle.Concept("Payments", "New."));

        var index = BundleIndex.For(b.Load(), "systems")!;

        Assert.False(index.HandWritten);
        Assert.Contains(index.Sections.SelectMany(s => s.Entries), e => e.ConceptId == "systems/payments");
        Assert.Equal(["index.md", "systems/index.md"], BundleIndex.Write(b.Load()));
    }

    [Fact]
    public void RootIndexFrontmatterIsNotAnEntry()
    {
        using var b = Sample();
        b.Write("index.md", "---\n# the format version\nokf_version: 0.2\n---\n# Start\n\n* [Overview](overview.md)\n");

        var index = BundleIndex.For(b.Load(), "")!;

        Assert.Equal(["Start", BundleIndex.UnlistedHeading], index.Sections.Select(s => s.Heading));
    }

    [Fact]
    public void AnnotationFollowsConceptEntries()
    {
        using var b = Sample();

        var text = BundleIndex.Render(BundleIndex.For(b.Load(), "processes")!, id => $"note for {id}");

        Assert.Contains("* [Fulfillment](fulfillment.md) - Order to shipment. [note for processes/fulfillment]", text);
    }
}
