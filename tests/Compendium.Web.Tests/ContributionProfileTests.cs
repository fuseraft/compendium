using Compendium.Okf;
using Compendium.Web.Services;

namespace Compendium.Web.Tests;

public class ContributionProfileTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 12, 23, 0, 0, 0, DateTimeKind.Utc);
    private const string Ann = "human:ann@agency.gov";
    private const string Rae = "human:rae@agency.gov";

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-profile-").FullName;
    private readonly BundleEntry _entry;
    private readonly UsageStore _usage;
    private readonly BookmarkStore _bookmarks;

    public ContributionProfileTests()
    {
        var root = Path.Combine(_dir, "bundle");
        Write(root, "notes/payroll.md", "stable", $"generated: {{ by: {Ann}, at: 2026-01-01T00:00:00Z }}\nverified: {{ by: {Rae}, at: 2026-01-02T00:00:00Z }}\n");
        Write(root, "notes/leave.md", "draft", $"generated: {{ by: {Ann}, at: 2026-01-01T00:00:00Z }}\n");
        Write(root, "notes/rae.md", "stable", $"generated: {{ by: {Rae}, at: 2026-01-01T00:00:00Z }}\nverified: {{ by: {Rae}, at: 2026-01-02T00:00:00Z }}\n");
        _entry = new BundleEntry("hr", "HR", root, null);
        _usage = new UsageStore(Path.Combine(_dir, "data", "usage"), keepSearchText: false);
        _bookmarks = new BookmarkStore(Path.Combine(_dir, "data", "bookmarks"));
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static void Write(string root, string path, string status, string extra)
    {
        var full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, $"---\ntype: Note\ntitle: {Path.GetFileNameWithoutExtension(path)}\nstatus: {status}\n{extra}---\n\nPayroll runs on the 25th.\n");
    }

    private ContributionProfile Build(string actor, bool recognize = true) =>
        ContributionProfile.Build(_entry, BundleLoader.LoadBundle(_entry.Root), actor, _usage, _bookmarks, recognize, Now);

    [Fact]
    public void WritingAndReviewingAreReadFromTheConcepts()
    {
        var ann = Build(Ann);
        var rae = Build(Rae);

        Assert.Equal(["notes/leave", "notes/payroll"], ann.Wrote.Select(c => c.Id));
        Assert.Empty(ann.Verified);
        Assert.Equal(["notes/rae"], rae.Wrote.Select(c => c.Id));
        Assert.Equal(["notes/payroll"], rae.Verified.Select(c => c.Id));
    }

    [Fact]
    public void ApprovingALotEarnsNothing()
    {
        Assert.Empty(Build(Rae).Recognitions);
    }

    [Fact]
    public void RecognitionIsForWorkOthersRelyOnAndIsOptional()
    {
        ConceptComments.Add(_entry.Root, "notes/rae", CommentKind.Correction, "Typo.", "25th", "26th", Ann, Now);
        ConceptComments.Accept(_entry.Root, "notes/rae", ConceptComments.For(_entry.Root, "notes/rae")[0].Id, Rae, Now);
        for (var i = 0; i < ContributionProfile.ReliedOnCitations; i++)
        {
            _usage.Count(_entry, UsageKind.AssistantCited, ["notes/payroll", "notes/leave"], Now);
        }

        var ann = Build(Ann);

        Assert.Equal(["Relied on", "Sharp eye"], ann.Recognitions.Select(r => r.Name));
        Assert.Equal("1 concept they wrote is cited or bookmarked often this year.", ann.Recognitions[0].Why);
        Assert.Equal((1, 1), (ann.CorrectionsAccepted, ann.Comments));
        Assert.Empty(Build(Ann, recognize: false).Recognitions);
    }

    [Fact]
    public void ACorrectionCountsOnceItIsAccepted()
    {
        ConceptComments.Add(_entry.Root, "notes/rae", CommentKind.Correction, "Typo.", "25th", "26th", Ann, Now);

        Assert.Equal(0, Build(Ann).CorrectionsAccepted);
        Assert.DoesNotContain(Build(Ann).Recognitions, r => r.Name == "Sharp eye");
    }

    [Fact]
    public void AConstructiveReviewerExplainsTheirDecisions()
    {
        var items = Enumerable.Range(1, ContributionProfile.ConstructiveReviews + 1).Select(i => new NewItem($"Item {i}", "Text")).ToList();
        var submission = Submissions.Submit(_entry.Root, "Notes", null, items, null, Ann, Now).Submission!;
        Submissions.Decide(_entry.Root, submission.Id, "i1", new DecisionRequest(ItemOutcome.Rejected, "Already covered by payroll."), Rae, Now);
        Submissions.Decide(_entry.Root, submission.Id, "i2", new DecisionRequest(ItemOutcome.ChangesRequested, "Which team?"), Rae, Now);
        Submissions.Decide(_entry.Root, submission.Id, "i3", new DecisionRequest(ItemOutcome.Record, null), Rae, Now);
        Assert.DoesNotContain(Build(Rae).Recognitions, r => r.Name == "Constructive reviewer");

        Submissions.Decide(_entry.Root, submission.Id, "i4", new DecisionRequest(ItemOutcome.Rejected, "Out of scope."), Rae, Now);

        Assert.Equal(3, Build(Rae).ReviewsWithReasons);
        Assert.Contains(Build(Rae).Recognitions, r => r.Name == "Constructive reviewer");
        Assert.Equal(1, Build(Ann).ItemsAccepted);
        Assert.Contains(Build(Ann).Recognitions, r => r.Name == "Shares what they know");
    }

    [Fact]
    public void BookmarksByEnoughPeopleCountAsReliedOn()
    {
        foreach (var person in new[] { "human:a", "human:b", "human:c" })
        {
            _bookmarks.Toggle(_entry, person, "saved", "notes/payroll", Now);
            _bookmarks.Toggle(_entry, person, "saved", "notes/leave", Now);
        }

        var relied = Assert.Single(Build(Ann).Recognitions);
        Assert.Equal("Relied on", relied.Name);
        Assert.StartsWith("1 concept", relied.Why);
    }
}
