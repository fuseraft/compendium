using Compendium.Okf;
using Compendium.Web.Services;

namespace Compendium.Web.Tests;

public class ContentReportTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-report-").FullName;
    private readonly BundleEntry _entry;
    private readonly UsageStore _usage;
    private readonly BookmarkStore _bookmarks;

    public ContentReportTests()
    {
        var root = Path.Combine(_dir, "bundle");
        Write(root, "systems/billing.md", "stable", "verified: { by: human:rae, at: 2026-01-01T00:00:00Z }\nstale_after: 2026-06-01\n", "See [gone](ledger.md).");
        Write(root, "systems/inventory.md", "stable", "", "Fine.");
        Write(root, "notes/idea.md", "draft", "", "Maybe.");
        Write(root, "notes/kept.md", "stable", "verified: { by: human:rae, at: 2026-12-01T00:00:00Z }\n", "Good.");
        _entry = new BundleEntry("hr", "HR", root, null);
        _usage = new UsageStore(Path.Combine(_dir, "data", "usage"), keepSearchText: true);
        _bookmarks = new BookmarkStore(Path.Combine(_dir, "data", "bookmarks"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static void Write(string root, string path, string status, string extra, string body)
    {
        var full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, $"---\ntype: Note\ntitle: {Path.GetFileNameWithoutExtension(path)}\nstatus: {status}\n{extra}---\n\n{body}\n");
    }

    private ContentReport Build(int months = 1) => ContentReport.Build(_entry, BundleLoader.LoadBundle(_entry.Root), _usage, _bookmarks, months, Now);

    private static ConceptReport Row(ContentReport report, string id) => report.Concepts.Single(c => c.Id == id);

    [Fact]
    public void EachConceptSaysWhatMayNeedAttention()
    {
        ConceptComments.Add(_entry.Root, "notes/kept", CommentKind.Correction, "Typo.", "Good", "Great", "human:sam", Now);
        _usage.Count(_entry, UsageKind.View, ["notes/kept", "systems/billing", "systems/inventory", "notes/idea"], Now);

        var report = Build();

        Assert.Equal(["Past its review date (2026-06-01)", "Links that lead nowhere: ledger.md"], Row(report, "systems/billing").Attention);
        Assert.Equal(["Stable but nobody has verified it"], Row(report, "systems/inventory").Attention);
        Assert.Equal(["Draft, waiting for review"], Row(report, "notes/idea").Attention);
        Assert.Equal(["1 open comment, 1 suggesting a correction"], Row(report, "notes/kept").Attention);
        Assert.Equal("systems/billing", report.Concepts[0].Id);
    }

    [Fact]
    public void UnusedIsAReasonToLookNotAVerdict()
    {
        _usage.Count(_entry, UsageKind.AssistantRead, ["systems/billing"], Now);

        var report = Build();

        Assert.DoesNotContain(Row(report, "systems/billing").Attention, a => a.StartsWith("Nobody opened"));
        Assert.Contains("Nobody opened it in this period: worth a look, not proof it's out of date", Row(report, "notes/kept").Attention);
    }

    [Fact]
    public void ThePeriodCoversWholeMonthsBack()
    {
        _usage.Count(_entry, UsageKind.View, ["notes/kept"], Now.AddMonths(-2));
        _usage.Search(_entry, "payroll", 0, Now.AddMonths(-2));

        Assert.Equal(0, Row(Build(1), "notes/kept").Usage.Views);
        var three = Build(3);
        Assert.Equal((1, new DateTime(2026, 10, 1)), (Row(three, "notes/kept").Usage.Views, three.From));
        Assert.Equal([("payroll", 1)], three.Unanswered);
        Assert.Equal(new DateTime(2026, 1, 1), Build(99).From);
    }

    [Fact]
    public void BookmarksCountPeopleNotFolders()
    {
        _bookmarks.Toggle(_entry, "human:ann", "saved", "notes/kept", Now);
        _bookmarks.CreateFolder(_entry, "human:ann", "Mine", out var folder);
        _bookmarks.Toggle(_entry, "human:ann", folder!, "notes/kept", Now);
        _bookmarks.Toggle(_entry, "human:bob", "saved", "notes/kept", Now);

        Assert.Equal(2, Row(Build(), "notes/kept").SavedBy);
    }
}
