namespace Compendium.Okf.Tests;

public class LinksTests
{
    [Fact]
    public void BacklinksListEveryConceptLinkingInOnce()
    {
        using var b = new TestBundle(
            ("systems/billing.md", TestBundle.Concept("Billing", body: "See [inventory](inventory.md) and [again](./inventory.md) and [self](billing.md).")),
            ("systems/inventory.md", TestBundle.Concept("Inventory", body: "Nothing.")),
            ("flows/order.md", TestBundle.Concept("Order", body: "Uses [inventory](../systems/inventory.md) and [web](https://example.com).")));
        var bundle = b.Load();

        Assert.Equal(["flows/order", "systems/billing"], Links.Backlinks(bundle, "systems/inventory"));
        Assert.Empty(Links.Backlinks(bundle, "systems/billing"));
        Assert.Empty(Links.Backlinks(bundle, "missing"));
    }

    [Fact]
    public void BrokenLinksAreLinksToConceptFilesThatDoNotExist()
    {
        using var b = new TestBundle(
            ("systems/billing.md", TestBundle.Concept("Billing",
                body: "[ok](inventory.md) [gone](ledger.md#top) [gone again](ledger.md) [web](https://x.test/a.md) [page](notes.txt) [mail](mailto:a.md)")),
            ("systems/inventory.md", TestBundle.Concept("Inventory")));
        var bundle = b.Load();

        Assert.Equal(["ledger.md#top", "ledger.md"], Links.BrokenLinks(bundle, "systems/billing"));
        Assert.Empty(Links.BrokenLinks(bundle, "systems/inventory"));
        Assert.Empty(Links.BrokenLinks(bundle, "missing"));
    }
}
