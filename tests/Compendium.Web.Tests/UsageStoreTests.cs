using Compendium.Web.Services;

namespace Compendium.Web.Tests;

public class UsageStoreTests : IDisposable
{
    private static readonly DateTime December = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime November = new(2026, 11, 2, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-usage-").FullName;
    private readonly BundleEntry _hr = new("hr", "HR", "/srv/hr", null);
    private readonly BundleEntry _eng = new("eng", "Eng", "/srv/eng", null);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void EachKindIsCountedApartAndMonthsAddUp()
    {
        var store = new UsageStore(_dir, keepSearchText: false);
        store.Count(_hr, UsageKind.View, ["a", "a"], November);
        store.Count(_hr, UsageKind.View, ["a"], December);
        store.Count(_hr, UsageKind.ApiRead, ["a"], December);
        store.Count(_hr, UsageKind.AssistantRead, ["a", "b"], December);
        store.Count(_hr, UsageKind.AssistantCited, ["b"], December);

        var both = store.Between(_hr, November, December);
        var december = store.Between(_hr, December, December);

        Assert.Equal(new ConceptUsage { Views = 2, ApiReads = 1, AssistantReads = 1 }, both.Concepts["a"]);
        Assert.Equal(new ConceptUsage { AssistantReads = 1, AssistantCited = 1 }, both.Concepts["b"]);
        Assert.Equal(1, december.Concepts["a"].Views);
        Assert.Empty(store.Between(_eng, November, December).Concepts);
    }

    [Fact]
    public void SearchTextIsOnlyKeptWhenTheServerIsSetTo()
    {
        var counting = new UsageStore(Path.Combine(_dir, "counts"), keepSearchText: false);
        var keeping = new UsageStore(Path.Combine(_dir, "text"), keepSearchText: true);
        foreach (var store in new[] { counting, keeping })
        {
            store.Search(_hr, "Payroll Dates ", hits: 0, December);
            store.Search(_hr, "payroll dates", hits: 0, December);
            store.Search(_hr, "billing", hits: 3, December);
        }

        var counted = counting.Between(_hr, December, December);
        var kept = keeping.Between(_hr, December, December);

        Assert.Equal((3, 2), (counted.Searches, counted.SearchesWithoutResults));
        Assert.Empty(counted.Unanswered);
        Assert.Equal(new Dictionary<string, int> { ["payroll dates"] = 2 }, kept.Unanswered);
        Assert.DoesNotContain("payroll", string.Join("", Directory.GetFiles(Path.Combine(_dir, "counts"), "*", SearchOption.AllDirectories).Select(File.ReadAllText)));
    }

    [Fact]
    public void NothingSaysWho()
    {
        var store = new UsageStore(_dir, keepSearchText: true);
        store.Count(_hr, UsageKind.View, ["a"], December);

        var file = Assert.Single(Directory.GetFiles(_dir, "*", SearchOption.AllDirectories));
        Assert.EndsWith(Path.Combine("hr", "2026-12.json"), file);
        Assert.DoesNotContain("human:", File.ReadAllText(file));
    }

    [Fact]
    public void OffCountsNothing()
    {
        var off = new UsageStore(null, keepSearchText: true);
        off.Count(_hr, UsageKind.View, ["a"], December);
        off.Search(_hr, "x", 0, December);

        Assert.False(off.Enabled);
        Assert.Empty(off.Between(_hr, December, December).Concepts);
    }
}
