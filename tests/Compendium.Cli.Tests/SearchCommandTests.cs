using System.Text.Json;
using Compendium.Cli;
using Compendium.Okf;

namespace Compendium.Cli.Tests;

public class SearchCommandTests
{
    private static readonly string Sample = Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample");

    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TextListsBestMatchFirstWithTrust()
    {
        var hits = ConceptSearch.Search(BundleLoader.LoadBundle(Sample), "reservation", Now);

        var text = SearchCommand.FormatText(hits, "reservation", Now);

        Assert.StartsWith("1. ", text);
        Assert.Contains("[stable, unverified]", text);
    }

    [Fact]
    public void JsonCarriesTrustAndScore()
    {
        var hits = ConceptSearch.Search(BundleLoader.LoadBundle(Sample), "billing", Now);

        using var doc = JsonDocument.Parse(SearchCommand.FormatJson(hits, Now));
        var first = doc.RootElement[0];

        Assert.Equal("unverified", first.GetProperty("trust").GetString());
        Assert.True(first.GetProperty("score").GetDouble() > 0);
    }

    [Fact]
    public void NoMatchSaysSo() =>
        Assert.Contains("No concepts matched", SearchCommand.FormatText([], "zebra", Now));

    [Fact]
    public async Task MissingWordsPrintsUsage() =>
        Assert.Equal(1, await SearchCommand.RunAsync(["search", "--bundle", Sample]));
}
