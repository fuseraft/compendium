namespace Compendium.Okf.Tests;

public class SubmissionsTests : IDisposable
{
    private static readonly DateTime AtUtc = new(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
    private const string Submitter = "human:sam@example.com";
    private const string Reviewer = "human:rae@example.com";

    private readonly TestBundle _bundle = new(
        ("systems/billing.md", TestBundle.Concept("Billing", "Bills customers.", "Invoices go out monthly.",
            "status: stable\nverified: { by: human:ann, at: 2026-01-01T00:00:00Z }\n")),
        ("systems/inventory.md", TestBundle.Concept("Inventory", "Tracks stock.", "Counts things.", "status: draft\n")));

    public void Dispose() => _bundle.Dispose();

    private Submission Submit(params NewItem[] items) =>
        Submissions.Submit(_bundle.Root, "Q3 notes", "From the ops review.", items, null, Submitter, AtUtc).Submission!;

    [Fact]
    public void ASubmissionChangesNothingUntilItIsDecided()
    {
        var before = Directory.GetFiles(_bundle.Root, "*.md", SearchOption.AllDirectories).Select(File.ReadAllText).ToList();

        var submission = Submit(new NewItem("Payroll", "Runs on the 25th."), new NewItem("Ledger", "The general ledger."));

        Assert.Equal(before, Directory.GetFiles(_bundle.Root, "*.md", SearchOption.AllDirectories).Select(File.ReadAllText));
        Assert.Equal(["systems/billing", "systems/inventory"], _bundle.Load().Concepts.Keys.Order());
        Assert.Equal(SubmissionState.Open, submission.State);
        Assert.Equal(["i1", "i2"], Submissions.Find(_bundle.Root, submission.Id)!.Items.Select(i => i.Id));
    }

    [Fact]
    public void AnItemAcceptedAsANewConceptIsTheSubmittersWorkApprovedByTheReviewer()
    {
        var submission = Submit(new NewItem("Payroll", "Runs on the 25th."));

        var result = Submissions.Decide(_bundle.Root, submission.Id, "i1",
            new DecisionRequest(ItemOutcome.NewConcept) { Type = "Process", Title = "Payroll run", Description = "Monthly pay." }, Reviewer, AtUtc);

        Assert.True(result.Success, result.Message);
        var decided = result.Submission!.Items[0].Decision!;
        Assert.Equal((ItemOutcome.NewConcept, Reviewer), (decided.Outcome, decided.By));
        var concept = _bundle.Load().Concepts[decided.Concept!];
        Assert.Equal(("Payroll run", "stable", "Runs on the 25th."), (concept.Title, concept.Status, concept.Body.Trim()));
        Assert.Equal(Submitter, Services.GeneratedBy(concept));
        Assert.Equal([Reviewer], ConceptTrust.Verifications(concept).Select(v => v.By));
        Assert.Equal(SubmissionState.Closed, result.Submission.State);
    }

    [Fact]
    public void EachItemIsDecidedOnItsOwn()
    {
        var submission = Submit(new NewItem("Payroll", "Runs on the 25th."), new NewItem("Rumour", "Billing is moving."), new NewItem("Audit", "Seen by audit."));

        Submissions.Decide(_bundle.Root, submission.Id, "i2", new DecisionRequest(ItemOutcome.Rejected, "Not confirmed."), Reviewer, AtUtc);
        var afterOne = Submissions.Find(_bundle.Root, submission.Id)!;
        Submissions.Decide(_bundle.Root, submission.Id, "i3", new DecisionRequest(ItemOutcome.Record), Reviewer, AtUtc);
        Submissions.Decide(_bundle.Root, submission.Id, "i1", new DecisionRequest(ItemOutcome.ChangesRequested, "Which team runs it?"), Reviewer, AtUtc);

        Assert.Equal(SubmissionState.Open, afterOne.State);
        var final = Submissions.Find(_bundle.Root, submission.Id)!;
        Assert.Equal([ItemOutcome.ChangesRequested, ItemOutcome.Rejected, ItemOutcome.Record], final.Items.Select(i => i.Decision!.Outcome));
        Assert.Equal("Not confirmed.", final.Items[1].Decision!.Reason);
        Assert.Equal(SubmissionState.ChangesRequested, final.State);
        Assert.Equal(2, _bundle.Load().Concepts.Count);
        Assert.Contains($"kept item i3 of submission {submission.Id} (Audit) on record (by {Reviewer})", _bundle.Read("log.md"));
    }

    [Fact]
    public void UpdatingAnApprovedConceptKeepsItApprovedByTheReviewer()
    {
        var submission = Submit(new NewItem("Weekly invoices", "Invoices go out weekly now."));

        var result = Submissions.Decide(_bundle.Root, submission.Id, "i1",
            new DecisionRequest(ItemOutcome.UpdateConcept) { Concept = "systems/billing", Body = "Invoices go out weekly." }, Reviewer, AtUtc);

        Assert.True(result.Success, result.Message);
        var concept = _bundle.Load().Concepts["systems/billing"];
        Assert.Equal(("stable", "Invoices go out weekly."), (concept.Status, concept.Body.Trim()));
        Assert.Equal([Reviewer], ConceptTrust.Verifications(concept).Select(v => v.By));
        Assert.Equal(Submitter, Services.GeneratedBy(concept));
    }

    [Fact]
    public void ChangingADraftLeavesItADraftSoNothingUnreviewedIsApproved()
    {
        var submission = Submit(new NewItem("Link", "Inventory feeds billing."));

        Submissions.Decide(_bundle.Root, submission.Id, "i1",
            new DecisionRequest(ItemOutcome.Link) { Concept = "systems/inventory", LinkTo = "systems/billing", LinkText = "Billing", Section = "Feeds" }, Reviewer, AtUtc);

        var concept = _bundle.Load().Concepts["systems/inventory"];
        Assert.Equal("draft", concept.Status);
        Assert.Contains("- [Billing](/systems/billing.md)", concept.Body);
    }

    [Fact]
    public void RejectingOrAskingForChangesNeedsAReason()
    {
        var submission = Submit(new NewItem("Payroll", "Runs on the 25th."));

        var result = Submissions.Decide(_bundle.Root, submission.Id, "i1", new DecisionRequest(ItemOutcome.Rejected, " "), Reviewer, AtUtc);

        Assert.False(result.Success);
        Assert.Contains("Say why", result.Message);
    }

    [Fact]
    public void TheSubmitterRevisesAnItemAndItWaitsForReviewAgain()
    {
        var submission = Submit(new NewItem("Payroll", "Runs on the 25th."));
        Submissions.Decide(_bundle.Root, submission.Id, "i1", new DecisionRequest(ItemOutcome.ChangesRequested, "Which team?"), Reviewer, AtUtc);

        Assert.False(Submissions.Revise(_bundle.Root, submission.Id, "i1", "Payroll", "x", Reviewer, AtUtc).Success);
        var result = Submissions.Revise(_bundle.Root, submission.Id, "i1", "Payroll", "HR runs it on the 25th.", Submitter, AtUtc);

        Assert.True(result.Success, result.Message);
        var item = result.Submission!.Items[0];
        Assert.Equal(("HR runs it on the 25th.", true), (item.Content, item.IsWaiting));
        Assert.Equal(SubmissionState.Open, result.Submission.State);
        Assert.Contains("Which team?", result.Submission.Messages.Single().Text);
    }

    [Fact]
    public void ADecidedItemOrAWithdrawnSubmissionCannotBeDecidedAgain()
    {
        var submission = Submit(new NewItem("Payroll", "Runs on the 25th."), new NewItem("Ledger", "GL."));
        Submissions.Decide(_bundle.Root, submission.Id, "i1", new DecisionRequest(ItemOutcome.Record), Reviewer, AtUtc);

        Assert.Contains("already decided", Submissions.Decide(_bundle.Root, submission.Id, "i1", new DecisionRequest(ItemOutcome.Record), Reviewer, AtUtc).Message);
        Assert.False(Submissions.Withdraw(_bundle.Root, submission.Id, Reviewer, AtUtc).Success);
        Assert.True(Submissions.Withdraw(_bundle.Root, submission.Id, Submitter, AtUtc).Success);
        Assert.Contains("withdrew", Submissions.Decide(_bundle.Root, submission.Id, "i2", new DecisionRequest(ItemOutcome.Record), Reviewer, AtUtc).Message);
        Assert.Equal(SubmissionState.Withdrawn, Submissions.Find(_bundle.Root, submission.Id)!.State);
    }

    [Fact]
    public void ANewConceptThatWouldReplaceOneIsRefused()
    {
        var submission = Submit(new NewItem("Billing", "Another billing."));

        var result = Submissions.Decide(_bundle.Root, submission.Id, "i1",
            new DecisionRequest(ItemOutcome.NewConcept) { Type = "System", Title = "Billing" }, Reviewer, AtUtc);

        Assert.False(result.Success);
        Assert.Contains("'systems/billing' already exists", result.Message);
        Assert.Equal("Invoices go out monthly.", _bundle.Load().Concepts["systems/billing"].Body.Trim());
        Assert.True(Submissions.Find(_bundle.Root, submission.Id)!.Items[0].IsWaiting);
    }

    [Fact]
    public void SimilarConceptsAreSuggestedFromTheBundlesOwnSearch()
    {
        var submission = Submit(new NewItem("Monthly invoices", "When do invoices go out to customers?"));

        var similar = Submissions.Similar(_bundle.Load(), submission.Items[0], DateTimeOffset.UtcNow);

        Assert.Equal("systems/billing", similar[0].Concept.Id);
        Assert.Equal("System", Submissions.SuggestedType(similar));
    }

    [Theory]
    [InlineData("../../etc/passwd")]
    [InlineData("s-zzzzzzzzzzzz")]
    [InlineData("s-123")]
    public void OnlySubmissionIdsAreLookedUp(string id) => Assert.Null(Submissions.Find(_bundle.Root, id));

    [Fact]
    public void SubmissionsAreNotConcepts()
    {
        Submit(new NewItem("Payroll", "Runs on the 25th."));

        Assert.Equal(2, _bundle.Load().Concepts.Count);
        Assert.Single(Submissions.All(_bundle.Root));
    }

    private static class Services
    {
        public static string? GeneratedBy(Concept concept) =>
            concept.Frontmatter.TryGetValue("generated", out var generated) && generated is IDictionary<object, object> map
                && map.TryGetValue("by", out var by) ? by?.ToString() : null;
    }
}
