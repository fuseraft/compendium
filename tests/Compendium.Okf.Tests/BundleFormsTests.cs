namespace Compendium.Okf.Tests;

public class BundleFormsTests : IDisposable
{
    private readonly TestBundle _bundle = new(
        (".compendium/forms/incident.json", """
            {
              "title": "Report an incident",
              "type": "Incident",
              "title_field": "summary",
              "fields": [
                { "name": "summary", "label": "Summary", "required": true },
                { "name": "severity", "kind": "select", "options": ["low", "high"], "required": true },
                { "name": "details", "kind": "textarea" }
              ]
            }
            """),
        (".compendium/forms/broken.json", "{ not json"),
        (".compendium/forms/memo.json", """
            { "title": "Memo", "template": "# {{ topic }}\n\n{{body}} ({{missing}})", "fields": [ { "name": "topic" }, { "name": "body" } ] }
            """));

    public void Dispose() => _bundle.Dispose();

    [Fact]
    public void FormsLoadByFileNameAndABrokenOneIsLeftOut()
    {
        Assert.Equal(["incident", "memo"], BundleForm.Load(_bundle.Root).Select(f => f.Id));
    }

    [Fact]
    public void RequiredFieldsAndChoicesAreChecked()
    {
        var form = BundleForm.Load(_bundle.Root)[0];

        Assert.Contains("Summary is required", form.Check(new Dictionary<string, string> { ["severity"] = "low" }));
        Assert.Contains("must be one of: low, high", form.Check(new Dictionary<string, string> { ["summary"] = "x", ["severity"] = "huge" }));
        Assert.Null(form.Check(new Dictionary<string, string> { ["summary"] = "x", ["severity"] = "high" }));
    }

    [Fact]
    public void AnswersBecomeAnItemTitledByTheTitleField()
    {
        var item = BundleForm.Load(_bundle.Root)[0].ToItem(new Dictionary<string, string> { ["summary"] = "Disk full", ["severity"] = "high", ["details"] = "" });

        Assert.Equal("Disk full", item.Title);
        Assert.Equal("**severity:** high", item.Content);
        Assert.Equal("high", item.Fields!["severity"]);
    }

    [Fact]
    public void ATemplateFillsInTheAnswers()
    {
        var item = BundleForm.Load(_bundle.Root)[1].ToItem(new Dictionary<string, string> { ["topic"] = "Holidays", ["body"] = "Office closed." });

        Assert.Equal(("Holidays", "# Holidays\n\nOffice closed. ()"), (item.Title, item.Content));
    }
}
