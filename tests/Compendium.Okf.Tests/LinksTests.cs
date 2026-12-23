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
}
