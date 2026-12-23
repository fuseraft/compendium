namespace Compendium.Okf.Tests;

public class ConceptSearchTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TitleMatchOutranksABodyMention()
    {
        using var b = new TestBundle(
            ("a.md", TestBundle.Concept("Order Service", "Takes orders.", "Mentions payments once.")),
            ("b.md", TestBundle.Concept("Payments", "Moves money.", "Settles card payments.")));

        var hits = ConceptSearch.Search(b.Load(), "payments", Now);

        Assert.Equal(["b", "a"], hits.Select(h => h.Concept.Id));
    }

    [Fact]
    public void MoreOfTheQueryOutranksLess()
    {
        using var b = new TestBundle(
            ("a.md", TestBundle.Concept("Billing", "Invoices customers.")),
            ("b.md", TestBundle.Concept("Billing Reconciliation", "Matches invoices to bank deposits.")));

        var hits = ConceptSearch.Search(b.Load(), "billing reconciliation", Now);

        Assert.Equal("b", hits[0].Concept.Id);
        Assert.Equal(["billing", "reconciliation"], hits[0].MatchedTerms);
        Assert.Equal(["billing"], hits[1].MatchedTerms);
    }

    [Fact]
    public void MatchingEveryWordBeatsMatchingOneWordStrongly()
    {
        using var b = new TestBundle(
            ("one.md", TestBundle.Concept("Billing", "Billing.", "billing billing billing billing billing", "tags: [billing]\n")),
            ("both.md", TestBundle.Concept("Ledger", "Books.", "Month end covers billing. Later comes reconciliation.")));

        var hits = ConceptSearch.Search(b.Load(), "billing reconciliation", Now);

        Assert.Equal(["both", "one"], hits.Select(h => h.Concept.Id));
    }

    [Fact]
    public void TermsDropCommonWordsUnlessThatIsAllThereIs()
    {
        Assert.Equal(["invoice", "process"], ConceptSearch.Terms("What is the invoice process?"));
        Assert.Equal(["what", "is"], ConceptSearch.Terms("What is?"));
    }

    [Fact]
    public void QuestionWordsAreIgnoredAndWordFormsMatch()
    {
        using var b = new TestBundle(("a.md", TestBundle.Concept("Invoicing", "Sends invoices.")));

        var hit = Assert.Single(ConceptSearch.Search(b.Load(), "What is the invoice process?", Now));

        Assert.DoesNotContain("what", hit.MatchedTerms);
        Assert.Contains("invoice", hit.MatchedTerms);
    }

    [Fact]
    public void TagsAreSearched()
    {
        using var b = new TestBundle(("a.md", TestBundle.Concept("Ledger", "Books.", extra: "tags: [finance, gl]\n")));

        Assert.Single(ConceptSearch.Search(b.Load(), "finance", Now));
    }

    [Fact]
    public void ReviewedOutranksDraftAndStaleOrDeprecatedSinkButStay()
    {
        const string body = "Handles refunds.";
        using var b = new TestBundle(
            ("draft.md", TestBundle.Concept("Refunds", "R.", body, "status: draft\n")),
            ("reviewed.md", TestBundle.Concept("Refunds", "R.", body, "verified: { by: human:jdoe, at: 2026-01-01T00:00:00Z }\n")),
            ("plain.md", TestBundle.Concept("Refunds", "R.", body)),
            ("stale.md", TestBundle.Concept("Refunds", "R.", body, "stale_after: 2026-06-01T00:00:00Z\n")),
            ("old.md", TestBundle.Concept("Refunds", "R.", body, "status: deprecated\n")));

        var order = ConceptSearch.Search(b.Load(), "refunds", Now).Select(h => h.Concept.Id).ToList();

        Assert.Equal(["reviewed", "plain", "draft", "stale", "old"], order);
    }

    [Fact]
    public void SnippetIsTheMatchingParagraphWithoutLinkSyntax()
    {
        using var b = new TestBundle(("a.md", TestBundle.Concept("Billing", "B.",
            "# Overview\n\nIntro text.\n\nOnce payment settles, Billing tells\n[Inventory](inventory.md) to release stock.")));

        var hit = Assert.Single(ConceptSearch.Search(b.Load(), "inventory", Now));

        Assert.Equal("Once payment settles, Billing tells Inventory to release stock.", hit.Snippet);
    }

    [Fact]
    public void FilterAndLimitApply()
    {
        using var b = new TestBundle(
            ("a.md", TestBundle.Concept("Alpha Queue", "Q.")),
            ("b.md", TestBundle.Concept("Beta Queue", "Q.")),
            ("c.md", TestBundle.Concept("Gamma Queue", "Q.")));

        Assert.Equal(2, ConceptSearch.Search(b.Load(), "queue", Now, limit: 2).Count);
        Assert.Equal(["b"], ConceptSearch.Search(b.Load(), "queue", Now, filter: c => c.Id == "b").Select(h => h.Concept.Id));
    }

    [Fact]
    public void NothingMatchesNothing()
    {
        using var b = new TestBundle(("a.md", TestBundle.Concept("Alpha", "A.")));

        Assert.Empty(ConceptSearch.Search(b.Load(), "zebra", Now));
        Assert.Empty(ConceptSearch.Search(b.Load(), "  ?! ", Now));
    }
}
