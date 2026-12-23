namespace Compendium.Okf.Tests;

public class ReleasesTests : IDisposable
{
    private static readonly DateTime AtUtc = new(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
    private const string Drafter = "human:dee@example.com";
    private const string Authority = "human:ra@example.com";
    private const string Source = "programs/falcon";

    private readonly TestBundle _restricted = new(
        ("programs/falcon.md", TestBundle.Concept("Falcon", "A restricted program.", "Falcon tracks objects over grid 7 using sensor X.", "status: stable\n")));

    private readonly TestBundle _open = new(("systems/billing.md", TestBundle.Concept("Billing")));

    public void Dispose()
    {
        _restricted.Dispose();
        _open.Dispose();
    }

    private Release Draft(string title = "Tracking program") =>
        Releases.Propose(_restricted.Root, Source, "open", "Program", title, "A tracking program.", "A program tracks objects.", "Grid and sensor removed.", Drafter, AtUtc).Release!;

    [Fact]
    public void ADraftStaysInTheSourceBundle()
    {
        var draft = Draft();

        Assert.Equal(ReleaseState.Pending, draft.State);
        Assert.Equal(["systems/billing"], _open.Load().Concepts.Keys);
        Assert.False(Directory.Exists(Path.Combine(_open.Root, ".compendium")));
        Assert.Equal(draft.Id, Assert.Single(Releases.All(_restricted.Root)).Id);
        Assert.Single(_restricted.Load().Concepts);
    }

    [Fact]
    public void ApprovingWritesOnlyTheSanitizedTextToTheTarget()
    {
        var draft = Draft();

        var result = Releases.Approve(_restricted.Root, _open.Root, draft.Id, Authority, AtUtc);

        Assert.True(result.Success, result.Message);
        var copy = _open.Load().Concepts[result.Release!.Released!];
        Assert.Equal(("Tracking program", "stable", "A program tracks objects."), (copy.Title, copy.Status, copy.Body.Trim()));
        Assert.Equal([Authority], ConceptTrust.Verifications(copy).Select(v => v.By));
        var released = Assert.IsAssignableFrom<IDictionary<object, object>>(copy.Frontmatter["released"]);
        Assert.Equal((draft.Id, Authority), (released["release"].ToString(), released["by"].ToString()));
        Assert.DoesNotContain("falcon", copy.RawText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("grid", copy.RawText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Falcon", _open.Read("log.md"));
        Assert.Contains($"a sanitized copy of `{Source}` was released to open as {draft.Id}", _restricted.Read("log.md"));
        Assert.Equal((ReleaseState.Approved, Authority), (Releases.Find(_restricted.Root, draft.Id)!.State, Releases.Find(_restricted.Root, draft.Id)!.DecidedBy));
    }

    [Fact]
    public void ADecidedReleaseIsNotDecidedAgain()
    {
        var draft = Draft();
        Releases.Reject(_restricted.Root, draft.Id, "Still names the sensor class.", Authority, AtUtc);

        var approve = Releases.Approve(_restricted.Root, _open.Root, draft.Id, Authority, AtUtc);

        Assert.False(approve.Success);
        Assert.Single(_open.Load().Concepts);
        Assert.Equal("Still names the sensor class.", Releases.Find(_restricted.Root, draft.Id)!.Reason);
    }

    [Fact]
    public void ATitleTakenInTheTargetIsRefusedAndTheReleaseStaysPending()
    {
        var draft = Releases.Propose(_restricted.Root, Source, "open", "System", "Billing", "", "Text.", null, Drafter, AtUtc).Release!;

        var result = Releases.Approve(_restricted.Root, _open.Root, draft.Id, Authority, AtUtc);

        Assert.False(result.Success);
        Assert.Contains("already has 'systems/billing'", result.Message);
        Assert.Equal(ReleaseState.Pending, Releases.Find(_restricted.Root, draft.Id)!.State);
    }

    [Fact]
    public void RejectingNeedsAReason()
    {
        Assert.Contains("Say why", Releases.Reject(_restricted.Root, Draft().Id, " ", Authority, AtUtc).Message);
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData("programs/nope")]
    public void OnlyAConceptInTheSourceCanBeReleased(string id)
    {
        Assert.False(Releases.Propose(_restricted.Root, id, "open", "Program", "T", "", "Body", null, Drafter, AtUtc).Success);
    }

    [Fact]
    public void ReleasesAreNotConcepts()
    {
        Draft();

        Assert.Equal([Source], _restricted.Load().Concepts.Keys);
        Assert.Null(Releases.Find(_restricted.Root, "../../x"));
    }

    [Fact]
    public void ApprovalsInOppositeDirectionsDoNotWaitOnEachOther()
    {
        _open.Write("notes/a.md", TestBundle.Concept("A", body: "a"));
        var one = Draft("One");
        var two = Releases.Propose(_open.Root, "notes/a", "restricted", "Note", "Two", "", "b", null, Drafter, AtUtc).Release!;

        var both = Task.WhenAll(
            Task.Run(() => Releases.Approve(_restricted.Root, _open.Root, one.Id, Authority, AtUtc)),
            Task.Run(() => Releases.Approve(_open.Root, _restricted.Root, two.Id, Authority, AtUtc)));

        Assert.True(both.Wait(TimeSpan.FromSeconds(20)));
        Assert.All(both.Result, r => Assert.True(r.Success, r.Message));
    }
}
