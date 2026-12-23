namespace Compendium.Okf.Tests;

public class IntegrationMapTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

    private static string Concept(string type, string title, string extra = "", string body = "") =>
        $"---\ntype: {type}\ntitle: {title}\ndescription: {title} purpose\nstatus: stable\n{extra}---\n\n{body}\n";

    private static TestBundle Sample() => new(
        ("systems/orders.md", Concept("System", "OrdersDB")),
        ("systems/billing.md", Concept("System", "Billing")),
        ("systems/inventory.md", Concept("System", "Inventory")),
        ("systems/lonely.md", Concept("System", "Lonely")),
        ("data-maps/nightly.md", Concept("Data Map", "Nightly export",
            "source_systems: \"OrdersDB\"\ndestination_systems: \"FinanceDW, N/A\"\nsources:\n  - id: s\n    title: sales.csv\n")),
        ("integrations/orders-billing.md", Concept("Integration", "Orders to Billing", "from: systems/orders\nto: [Billing]\n")),
        ("integrations/billing-inventory.md", Concept("Integration", "Billing to Inventory", "",
            "When [Billing](../systems/billing.md) settles, [Inventory](../systems/inventory.md) releases stock. See [notes](../data-maps/nightly.md).")),
        ("integrations/vague.md", Concept("Integration", "Vague", "", "Talks to [Billing](../systems/billing.md) only.")));

    [Fact]
    public void EdgesComeOnlyFromWhatConceptsSay()
    {
        using var b = Sample();

        var map = IntegrationMap.Build(b.Load(), Now);

        Assert.Equal(
            ["data-maps/nightly: systems/orders > name:financedw", "integrations/billing-inventory: systems/billing > systems/inventory",
             "integrations/orders-billing: systems/orders > systems/billing"],
            map.Edges.Select(e => $"{e.Via}: {e.From} > {e.To}"));
        Assert.Equal(("FinanceDW", null), (map.Nodes["name:financedw"].Label, map.Nodes["name:financedw"].ConceptId));
        Assert.Contains("systems/lonely", map.Nodes.Keys);
        Assert.Equal(["sales.csv"], map.Edges[0].Evidence);
        Assert.Equal("Nightly export purpose", map.Edges[0].Purpose);
    }

    [Fact]
    public void OnlyIntegrationsAndDataMapsMoveDataAndNeverToThemselves()
    {
        using var b = new TestBundle(
            ("a.md", Concept("System", "A")), ("b.md", Concept("System", "B")),
            ("note.md", Concept("Process", "Note", "", "Mentions [A](a.md) and [B](b.md).")),
            ("loop.md", Concept("Integration", "Loop", "from: a\nto: [A, b]\n")));

        var map = IntegrationMap.Build(b.Load(), Now);

        Assert.Equal(["loop: a > b"], map.Edges.Select(e => $"{e.Via}: {e.From} > {e.To}"));
    }

    [Fact]
    public void PathsFollowTheDirectionDataMoves()
    {
        using var b = Sample();
        var map = IntegrationMap.Build(b.Load(), Now);

        var path = Assert.Single(map.Paths("systems/orders", "systems/inventory"));

        Assert.Equal(["integrations/orders-billing", "integrations/billing-inventory"], path.Select(e => e.Via));
        Assert.Empty(map.Paths("systems/inventory", "systems/orders"));
        Assert.Empty(map.Paths("systems/orders", "systems/orders"));
        Assert.Empty(map.Paths("systems/orders", "nowhere"));
    }

    [Fact]
    public void EveryRouteIsFoundShortestFirstWithoutLoops()
    {
        using var b = new TestBundle(
            ("a.md", Concept("System", "A")), ("b.md", Concept("System", "B")), ("c.md", Concept("System", "C")),
            ("ab.md", Concept("Integration", "AB", "from: a\nto: b\n")),
            ("bc.md", Concept("Integration", "BC", "from: b\nto: c\n")),
            ("ac.md", Concept("Integration", "AC", "from: a\nto: c\n")),
            ("ba.md", Concept("Integration", "BA", "from: b\nto: a\n")));
        var map = IntegrationMap.Build(b.Load(), Now);

        var paths = map.Paths("a", "c");

        Assert.Equal(["ac", "ab>bc"], paths.Select(p => string.Join(">", p.Select(e => e.Via))));
    }

    [Fact]
    public void FilteringKeepsAMatchAndItsNeighbours()
    {
        using var b = Sample();
        var map = IntegrationMap.Build(b.Load(), Now);

        var around = map.Around("inventory");

        Assert.Equal(["systems/billing", "systems/inventory"], around.Nodes.Keys.Order());
        Assert.Equal(["integrations/billing-inventory"], around.Edges.Select(e => e.Via));
        Assert.Same(map, map.Around("  "));
    }

    [Fact]
    public void ColumnsRunLeftToRightAndSurviveCycles()
    {
        using var b = new TestBundle(
            ("a.md", Concept("System", "A")), ("b.md", Concept("System", "B")), ("c.md", Concept("System", "C")),
            ("ab.md", Concept("Integration", "AB", "from: a\nto: b\n")),
            ("bc.md", Concept("Integration", "BC", "from: b\nto: c\n")),
            ("ca.md", Concept("Integration", "CA", "from: c\nto: a\n")));

        var columns = IntegrationMap.Build(b.Load(), Now).Columns();

        Assert.All(columns.Values, c => Assert.InRange(c, 0, 2));
        using var line = Sample();
        var lineColumns = IntegrationMap.Build(line.Load(), Now).Columns();
        Assert.Equal((0, 1, 2), (lineColumns["systems/orders"], lineColumns["systems/billing"], lineColumns["systems/inventory"]));
    }
}
