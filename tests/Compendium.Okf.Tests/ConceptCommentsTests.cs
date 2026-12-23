namespace Compendium.Okf.Tests;

public class ConceptCommentsTests : IDisposable
{
    private static readonly DateTime AtUtc = new(2026, 8, 16, 0, 0, 0, DateTimeKind.Utc);
    private const string Id = "systems/billing";
    private const string Reader = "human:rita@example.com";
    private const string Editor = "human:ed@example.com";

    private readonly TestBundle _bundle = new(
        ("systems/billing.md", TestBundle.Concept("Billing", "Bills customers.", "Invoices go out monthly.\n\nPayments settle in two days.",
            "status: stable\nverified: { by: human:ann, at: 2026-01-01T00:00:00Z }\n")));

    public void Dispose() => _bundle.Dispose();

    [Fact]
    public void ACommentIsKeptBesideTheConceptAndLeavesItAlone()
    {
        var before = _bundle.Read("systems/billing.md");

        var result = ConceptComments.Add(_bundle.Root, Id, CommentKind.Comment, "Is this still true?", "Payments settle in two days.", null, Reader, AtUtc);

        Assert.True(result.Success);
        Assert.Equal(before, _bundle.Read("systems/billing.md"));
        var thread = Assert.Single(ConceptComments.For(_bundle.Root, Id));
        Assert.Equal((CommentKind.Comment, Reader, "Is this still true?", "Payments settle in two days.", ThreadState.Open),
            (thread.Kind, thread.By, thread.Text, thread.Quote, thread.State));
        Assert.Contains("\"kind\": \"comment\"", _bundle.Read(".compendium/comments/systems/billing.json"));
    }

    [Fact]
    public void CommentsAreNotConcepts()
    {
        ConceptComments.Add(_bundle.Root, Id, CommentKind.Comment, "Hello", null, null, Reader, AtUtc);

        Assert.Equal([Id], _bundle.Load().Concepts.Keys);
    }

    [Fact]
    public void AcceptingACorrectionEditsThePassageAndTheConceptNeedsReviewAgain()
    {
        var thread = ConceptComments.Add(_bundle.Root, Id, CommentKind.Correction, "It's weekly now.",
            "Invoices go out monthly.", "Invoices go out weekly.", Reader, AtUtc).Thread!;

        var result = ConceptComments.Accept(_bundle.Root, Id, thread.Id, Editor, AtUtc);

        Assert.True(result.Success, result.Message);
        var concept = _bundle.Load().Concepts[Id];
        Assert.Equal("Invoices go out weekly.\n\nPayments settle in two days.", concept.Body.Trim());
        Assert.Equal("draft", concept.Status);
        Assert.Equal(TrustTier.Unverified, ConceptTrust.Tier(concept));
        var closed = Assert.Single(ConceptComments.For(_bundle.Root, Id));
        Assert.Equal((ThreadState.Accepted, Editor), (closed.State, closed.ClosedBy));
    }

    [Fact]
    public void ACorrectionWhosePassageChangedIsNotApplied()
    {
        var thread = ConceptComments.Add(_bundle.Root, Id, CommentKind.Correction, "",
            "Invoices go out monthly.", "Invoices go out weekly.", Reader, AtUtc).Thread!;
        ConceptWriter.UpdateBody(_bundle.Root, Id, "Invoices go out quarterly.", Editor, AtUtc);

        var result = ConceptComments.Accept(_bundle.Root, Id, thread.Id, Editor, AtUtc);

        Assert.False(result.Success);
        Assert.Contains("isn't in the concept", result.Message);
        Assert.Equal("Invoices go out quarterly.", _bundle.Load().Concepts[Id].Body.Trim());
        Assert.Equal(ThreadState.Open, ConceptComments.For(_bundle.Root, Id)[0].State);
    }

    [Fact]
    public void APassageThatAppearsTwiceIsNotGuessedAt()
    {
        ConceptWriter.UpdateBody(_bundle.Root, Id, "Monthly. Monthly.", Editor, AtUtc);
        var thread = ConceptComments.Add(_bundle.Root, Id, CommentKind.Correction, "", "Monthly.", "Weekly.", Reader, AtUtc).Thread!;

        var result = ConceptComments.Accept(_bundle.Root, Id, thread.Id, Editor, AtUtc);

        Assert.False(result.Success);
        Assert.Contains("more than once", result.Message);
    }

    [Fact]
    public void ClosingACorrectionDeclinesIt()
    {
        var thread = ConceptComments.Add(_bundle.Root, Id, CommentKind.Correction, "", "Invoices go out monthly.", "Weekly.", Reader, AtUtc).Thread!;

        var result = ConceptComments.Close(_bundle.Root, Id, thread.Id, "Monthly is right.", Editor, AtUtc);

        var closed = result.Thread!;
        Assert.Equal(ThreadState.Declined, closed.State);
        Assert.Equal("Monthly is right.", closed.Replies.Single().Text);
        Assert.Contains("Invoices go out monthly.", _bundle.Read("systems/billing.md"));
        Assert.False(ConceptComments.Accept(_bundle.Root, Id, thread.Id, Editor, AtUtc).Success);
    }

    [Fact]
    public void RepliesAddToTheThread()
    {
        var thread = ConceptComments.Add(_bundle.Root, Id, CommentKind.Comment, "Owner?", null, null, Reader, AtUtc).Thread!;

        ConceptComments.Reply(_bundle.Root, Id, thread.Id, "The billing team.", Editor, AtUtc);
        ConceptComments.Close(_bundle.Root, Id, thread.Id, null, Reader, AtUtc);

        var saved = ConceptComments.For(_bundle.Root, Id).Single();
        Assert.Equal([(Editor, "The billing team.")], saved.Replies.Select(r => (r.By, r.Text)));
        Assert.Equal(ThreadState.Resolved, saved.State);
    }

    [Fact]
    public void AReviewRequestIsAlsoAFlag()
    {
        ConceptComments.Add(_bundle.Root, Id, CommentKind.ReviewRequest, "Prices\nchanged.", null, null, Reader, AtUtc);

        Assert.Contains($"**Flag** — `{Id}` flagged for review by {Reader}: Prices changed.", _bundle.Read("log.md"));
    }

    [Fact]
    public void OpenListsOnlyOpenThreadsAcrossTheBundle()
    {
        _bundle.Write("systems/inventory.md", TestBundle.Concept("Inventory"));
        var done = ConceptComments.Add(_bundle.Root, Id, CommentKind.Comment, "One", null, null, Reader, AtUtc).Thread!;
        ConceptComments.Add(_bundle.Root, "systems/inventory", CommentKind.ReviewRequest, "Two", null, null, Reader, AtUtc.AddMinutes(1));
        ConceptComments.Close(_bundle.Root, Id, done.Id, null, Editor, AtUtc);

        var open = ConceptComments.Open(_bundle.Root);

        Assert.Equal([("systems/inventory", "Two")], open.Select(t => (t.Concept, t.Text)));
    }

    [Theory]
    [InlineData("../outside")]
    [InlineData(".compendium/config")]
    [InlineData("/etc/passwd")]
    public void IdsOutsideTheBundleAreRefused(string id)
    {
        Assert.False(ConceptComments.Add(_bundle.Root, id, CommentKind.Comment, "x", null, null, Reader, AtUtc).Success);
        Assert.False(Directory.Exists(Path.Combine(_bundle.Root, ".compendium", "comments")));
    }

    [Fact]
    public void ACommentNeedsAConceptAndACorrectionNeedsBothParts()
    {
        Assert.Contains("No concept", ConceptComments.Add(_bundle.Root, "systems/nope", CommentKind.Comment, "x", null, null, Reader, AtUtc).Message);
        Assert.Contains("needs the passage", ConceptComments.Add(_bundle.Root, Id, CommentKind.Correction, "x", null, "y", Reader, AtUtc).Message);
        Assert.Contains("Write a comment", ConceptComments.Add(_bundle.Root, Id, CommentKind.Comment, " ", null, null, Reader, AtUtc).Message);
        Assert.Contains("under", ConceptComments.Add(_bundle.Root, Id, CommentKind.Comment, new string('x', 10_001), null, null, Reader, AtUtc).Message);
    }

    [Fact]
    public void WithHistoryOnEachCommentIsACommit()
    {
        _bundle.Write(".compendium/config.json", """{ "history": "git" }""");
        Git("init", "-q");
        Git("add", "-A");
        Git("-c", "user.name=Setup", "-c", "user.email=setup@example.com", "-c", "commit.gpgsign=false", "commit", "-qm", "Start");

        var thread = ConceptComments.Add(_bundle.Root, Id, CommentKind.Correction, "Weekly.", "Invoices go out monthly.", "Invoices go out weekly.", Reader, AtUtc).Thread!;
        ConceptComments.Accept(_bundle.Root, Id, thread.Id, Editor, AtUtc);

        Assert.Equal(
            [$"Accept a correction to {Id}", $"Edit {Id}", $"Suggest a correction to {Id}", "Start"],
            BundleHistory.Log(_bundle.Root, Id).Select(e => e.Summary));
        Assert.Equal("", Git("status", "--porcelain"));
    }

    private string Git(params string[] arguments)
    {
        var start = new System.Diagnostics.ProcessStartInfo("git") { WorkingDirectory = _bundle.Root, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = System.Diagnostics.Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.StandardError.ReadToEnd();
        process.WaitForExit();
        Assert.Equal(0, process.ExitCode);
        return output;
    }
}
