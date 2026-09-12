using System.Text.Json;
using Compendium.Cli;
using Compendium.Okf;

namespace Compendium.Cli.Tests;

public class ListCommandTests
{
    private static readonly string Sample = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample");

    private static Bundle LoadSample() => BundleLoader.LoadBundle(Sample);

    [Fact]
    public void FilterConcepts_ByType_IsCaseInsensitive()
    {
        var bundle = LoadSample();

        var matches = ListCommand.FilterConcepts(bundle.Concepts.Values, type: "system");

        Assert.Equal(2, matches.Count);
        Assert.All(matches, c => Assert.Equal("System", c.Type));
        Assert.Equal(
            new[] { "systems/billing-service", "systems/inventory-service" },
            matches.Select(c => c.Id));
    }

    [Fact]
    public void FilterConcepts_ByTag_IsCaseInsensitive()
    {
        var bundle = LoadSample();

        var matches = ListCommand.FilterConcepts(bundle.Concepts.Values, tag: "BILLING");

        Assert.Equal(2, matches.Count);
        Assert.Contains(matches, c => c.Id == "systems/billing-service");
        Assert.Contains(matches, c => c.Id == "integrations/billing-to-inventory");
    }

    [Fact]
    public void FilterConcepts_ByStatus_IsCaseInsensitive()
    {
        var bundle = LoadSample();

        var matches = ListCommand.FilterConcepts(bundle.Concepts.Values, status: "STABLE");

        Assert.Equal(4, matches.Count);
    }

    [Fact]
    public void FilterConcepts_CombinesFiltersWithAnd()
    {
        var bundle = LoadSample();

        var matches = ListCommand.FilterConcepts(
            bundle.Concepts.Values,
            type: "System",
            status: "stable",
            tag: "finance");

        Assert.Single(matches);
        Assert.Equal("systems/billing-service", matches[0].Id);
    }

    [Fact]
    public void FilterConcepts_EmptyWhenNoMatch()
    {
        var bundle = LoadSample();

        var matches = ListCommand.FilterConcepts(bundle.Concepts.Values, type: "DoesNotExist");

        Assert.Empty(matches);
    }

    [Fact]
    public void FormatText_MatchesAgentListFormatAndSortOrder()
    {
        var bundle = LoadSample();
        var matches = ListCommand.FilterConcepts(bundle.Concepts.Values);

        var text = ListCommand.FormatText(matches);
        var lines = text.Split('\n');

        Assert.Equal(5, lines.Length);
        Assert.Equal(
            "integrations/billing-to-inventory: Billing to Inventory: reservation release (status: stable)",
            lines[0]);
        Assert.Equal(
            "processes/order-fulfillment: Order Fulfillment (status: stable)",
            lines[1]);
        Assert.Equal(
            "systems/billing-service: Billing Service (status: stable)",
            lines[2]);
        Assert.Equal(
            "systems/inventory-service: Inventory Service (status: stable)",
            lines[3]);
        Assert.Equal("4 concept(s).", lines[4]);
    }

    [Fact]
    public void FormatText_EmptySet_ReturnsNoConceptsFound()
    {
        var text = ListCommand.FormatText(Array.Empty<Concept>());

        Assert.Equal("No concepts found.", text);
    }

    [Fact]
    public void FormatJson_IsValidAndPreservesCustomFrontmatterAndNestedObjects()
    {
        var bundle = LoadSample();
        var matches = ListCommand.FilterConcepts(bundle.Concepts.Values);

        var json = ListCommand.FormatJson(matches);
        using var doc = JsonDocument.Parse(json);

        Assert.Equal(JsonValueKind.Array, doc.RootElement.ValueKind);
        Assert.Equal(4, doc.RootElement.GetArrayLength());

        var billing = doc.RootElement.EnumerateArray()
            .Single(e => e.GetProperty("id").GetString() == "systems/billing-service");

        Assert.Equal("System", billing.GetProperty("type").GetString());
        Assert.Equal("Billing Service", billing.GetProperty("title").GetString());
        Assert.Equal("stable", billing.GetProperty("status").GetString());

        var tags = billing.GetProperty("tags").EnumerateArray()
            .Select(t => t.GetString())
            .ToArray();
        Assert.Equal(new[] { "billing", "finance" }, tags);

        var generated = billing.GetProperty("generated");
        Assert.Equal(JsonValueKind.Object, generated.ValueKind);
        Assert.Equal("human:compendium-team", generated.GetProperty("by").GetString());
        Assert.Equal("2026-08-16T00:00:00Z", generated.GetProperty("at").GetString());

        // Nested sequence of mappings (sources) must also serialize as objects.
        var integration = doc.RootElement.EnumerateArray()
            .Single(e => e.GetProperty("id").GetString() == "integrations/billing-to-inventory");
        var sources = integration.GetProperty("sources");
        Assert.Equal(JsonValueKind.Array, sources.ValueKind);
        Assert.Equal(1, sources.GetArrayLength());
        Assert.Equal("integration-adr", sources[0].GetProperty("id").GetString());
        Assert.Equal(
            "https://wiki.example.com/architecture/adr-014-billing-inventory",
            sources[0].GetProperty("resource").GetString());
    }

    [Fact]
    public void FormatJson_IdOverwritesFrontmatterId()
    {
        var concept = new Concept
        {
            Id = "systems/real-id",
            RawText = "---\nid: stale\ntitle: X\n---\n",
            Frontmatter = new Dictionary<string, object?>
            {
                ["id"] = "stale",
                ["title"] = "X",
            },
            Body = string.Empty,
        };

        var json = ListCommand.FormatJson(new[] { concept });
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("systems/real-id", doc.RootElement[0].GetProperty("id").GetString());
    }

    [Fact]
    public void ReadTags_SupportsListAndSingleString()
    {
        var listTags = ListCommand.ReadTags(new Dictionary<string, object?>
        {
            ["tags"] = new List<object?> { "a", "b" },
        });
        Assert.Equal(new[] { "a", "b" }, listTags);

        var stringTag = ListCommand.ReadTags(new Dictionary<string, object?>
        {
            ["tags"] = "solo",
        });
        Assert.Equal(new[] { "solo" }, stringTag);

        var missing = ListCommand.ReadTags(new Dictionary<string, object?>());
        Assert.Empty(missing);
    }

    [Fact]
    public async Task RunAsync_MissingBundle_ExitsOne()
    {
        var code = await ListCommand.RunAsync(new[] { "list" });
        Assert.Equal(1, code);
    }

    [Fact]
    public async Task RunAsync_MissingDirectory_ExitsOne()
    {
        var code = await ListCommand.RunAsync(new[]
        {
            "list",
            "--bundle",
            Path.Combine(Path.GetTempPath(), "compendium-no-such-bundle-" + Guid.NewGuid()),
        });
        Assert.Equal(1, code);
    }
}
