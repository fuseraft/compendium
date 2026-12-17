using Compendium.Ingest.Extractors;

namespace Compendium.Ingest.Tests.Extractors;

public class HtmlExtractorTests
{
    [Fact]
    public void ReadsThePageTextUnderItsTitle()
    {
        var record = Extract("""
            <html><head><title>Billing &amp; invoices</title><style>p{}</style></head>
            <body><nav><a href="/">Home</a></nav>
            <h1>Billing</h1><p>Handles <b>invoices</b>.</p>
            <ul><li>Daily run</li><li>Retries</li></ul>
            <table><tr><th>Role</th><th>Team</th></tr><tr><td>Owner</td><td>Team A</td></tr></table>
            <script>alert(1)</script></body></html>
            """, "page.html");

        Assert.Equal("Billing & invoices", record.Title);
        Assert.Equal(
            "# Billing\n\nHandles invoices.\n\n- Daily run\n- Retries\n\n| Role | Team |\n| --- | --- |\n| Owner | Team A |",
            record.Text);
    }

    // A page ending in a newline once came out empty: .NET's NonBacktracking regex drops a trailing capture there.
    [Theory]
    [InlineData("<html><body><p>Restart the job.</p></body></html>\n")]
    [InlineData("<html><body><main><p>Restart the job.</p></main></body></html>\n")]
    [InlineData("<html><body><article><p>Restart the job.</p></article></body></html>\n")]
    [InlineData("<p>Restart the job.</p>\n")]
    public void PageEndingInANewlineKeepsItsText(string html)
    {
        Assert.Equal("Restart the job.", Extract(html, "page.html").Text);
    }

    [Fact]
    public void MainContentLeavesTheRestOut()
    {
        var text = Extract("<body><p>Site banner</p><main><p>One</p><main>x</main><p>Two</p></main><p>Footer</p></body>\n", "p.html").Text;

        Assert.DoesNotContain("banner", text);
        Assert.DoesNotContain("Footer", text);
        Assert.Contains("Two", text);
    }

    [Fact]
    public void TableCellsKeepPipesAndShortRowsArePadded()
    {
        var text = Extract("<table><tr><th>Cmd</th><th>Note</th></tr><tr><td>a | b</td></tr></table>", "t.html").Text;

        Assert.Equal("| Cmd | Note |\n| --- | --- |\n| a \\| b |  |", text);
    }

    [Fact]
    public void FallsBackToTheFileName()
    {
        Assert.Equal("notes", Extract("<p>Hi</p>", "notes.htm").Title);
    }

    private static ExtractedRecord Extract(string html, string name)
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var path = Path.Combine(dir, name);
        File.WriteAllText(path, html);
        try
        {
            return Assert.Single(new HtmlExtractor().Extract(path));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}
