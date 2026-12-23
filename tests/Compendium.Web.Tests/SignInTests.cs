using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

/// <summary>The server with SAML sign-in on: who gets in, what each role may do, and what the audit log records.</summary>
public partial class SignInTests : IDisposable
{
    private const string HrReaders = "hr-readers";
    private const string HrContributors = "hr-contributors";
    private const string HrReviewers = "hr-reviewers";
    private const string EngReaders = "eng-readers";
    private const string Admins = "compendium-admins";
    private const string Auditors = "compendium-auditors";
    private const string HrRelease = "hr-release";

    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private readonly TestIdp _idp = new();
    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-signin-").FullName;

    public SignInTests()
    {
        CopyDirectory(Sample, Path.Combine(_dir, "hr"));
        CopyDirectory(Sample, Path.Combine(_dir, "eng"));
    }

    public void Dispose()
    {
        _idp.Dispose();
        TestGit.DeleteTree(_dir);
    }

    private string AuditDir => Path.Combine(_dir, "audit");

    private WebApplicationFactory<Program> Factory(Action<Microsoft.AspNetCore.Hosting.IWebHostBuilder>? extra = null) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Compendium:AllowFolderAccess", "false");
            builder.UseSetting("Compendium:Auth:Mode", "Saml");
            builder.UseSetting("Compendium:Auth:Saml:IdpMetadata", _idp.MetadataPath);
            builder.UseSetting("Compendium:Auth:Saml:EntityId", TestIdp.SpEntityId);
            builder.UseSetting("Compendium:Auth:Administrators:0", Admins);
            builder.UseSetting("Compendium:Auth:Auditors:0", Auditors);
            builder.UseSetting("Compendium:Audit:Path", AuditDir);
            builder.UseSetting("Compendium:Bundles:0:Id", "hr");
            builder.UseSetting("Compendium:Bundles:0:Path", Path.Combine(_dir, "hr"));
            builder.UseSetting("Compendium:Bundles:0:Marking", "CUI");
            builder.UseSetting("Compendium:Bundles:0:Readers:0", HrReaders);
            builder.UseSetting("Compendium:Bundles:0:Contributors:0", HrContributors);
            builder.UseSetting("Compendium:Bundles:0:Reviewers:0", HrReviewers);
            builder.UseSetting("Compendium:Bundles:1:Id", "eng");
            builder.UseSetting("Compendium:Bundles:1:Path", Path.Combine(_dir, "eng"));
            builder.UseSetting("Compendium:Bundles:1:Readers:0", EngReaders);
            builder.UseSetting("Compendium:DataPath", Path.Combine(_dir, "data"));
            builder.UseSetting("Compendium:Bundles:0:Level", "2");
            builder.UseSetting("Compendium:Bundles:0:ReleaseAuthorities:0", HrRelease);
            builder.UseSetting("Compendium:Bundles:1:Level", "1");
            extra?.Invoke(builder);
        });

    private static HttpClient Client(WebApplicationFactory<Program> factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private Task SignIn(HttpClient client, params string[] groups) => SignInAs(client, "jdoe@agency.gov", groups);

    private async Task SignInAs(HttpClient client, string name, params string[] groups)
    {
        var login = await client.GetAsync("/saml/login?returnUrl=/");
        Assert.Equal(HttpStatusCode.Redirect, login.StatusCode);
        var (requestId, relay) = TestIdp.ReadLoginRedirect(login.Headers.Location!.ToString());

        var acs = await client.PostAsync("/saml/acs", new FormUrlEncodedContent(_idp.Response(requestId, relay, name, groups: groups)));

        Assert.Equal(HttpStatusCode.Redirect, acs.StatusCode);
        Assert.Equal("/", acs.Headers.Location!.ToString());
    }

    private static async Task<string[]> BundleIds(HttpClient client)
    {
        using var doc = JsonDocument.Parse(await client.GetStringAsync("/api/bundles"));
        return [.. doc.RootElement.EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];
    }

    private static StringContent Json(string json) => new(json, Encoding.UTF8, "application/json");

    [Fact]
    public async Task PagesSendAnonymousVisitorsToSignIn()
    {
        await using var factory = Factory();
        using var client = Client(factory);

        var response = await client.GetAsync("/");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/saml/login", response.Headers.Location!.ToString());
    }

    [Fact]
    public async Task ApiAnswersAnonymousCallersWith401()
    {
        await using var factory = Factory();
        using var client = Client(factory);

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/bundles")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/concepts?bundle=hr")).StatusCode);
    }

    [Fact]
    public async Task SignInPagesAndMetadataAreOpen()
    {
        await using var factory = Factory();
        using var client = Client(factory);

        var metadata = await client.GetAsync("/saml/metadata");
        var signedOut = await client.GetAsync("/signed-out");
        var error = await client.GetAsync("/sign-in-error?reason=TooManyGroups");

        Assert.Equal(HttpStatusCode.OK, metadata.StatusCode);
        Assert.Contains(TestIdp.SpEntityId, await metadata.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, signedOut.StatusCode);
        Assert.Contains("too many groups", await error.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task SignInErrorShowsOnlyFixedMessages()
    {
        await using var factory = Factory();
        using var client = Client(factory);

        var html = await client.GetStringAsync("/sign-in-error?reason=%3Cscript%3Ealert(1)%3C/script%3E");

        Assert.DoesNotContain("alert(1)", html);
        Assert.Contains("be verified", html);
    }

    [Fact]
    public async Task ReaderSeesOnlyTheirBundles()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, HrReaders);

        Assert.Equal(["hr"], await BundleIds(client));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/concepts?bundle=hr")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/concepts?bundle=eng")).StatusCode);
    }

    [Fact]
    public async Task NoMatchingGroupMeansNoBundles()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, "some-other-group");

        Assert.Empty(await BundleIds(client));
        var home = await client.GetStringAsync("/");
        Assert.DoesNotContain("Billing Service", home);
    }

    [Fact]
    public async Task ReaderCannotWrite()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, HrReaders);

        var response = await client.PostAsync("/api/concepts?bundle=hr", Json("""{"type":"Note","title":"Mine","body":"# x"}"""));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("Contributor", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OnlyAContributorRestoresAndTheCommitIsTheirs()
    {
        var hr = Path.Combine(_dir, "hr");
        TestGit.KeepHistory(hr);
        var first = TestGit.Run(hr, "rev-parse", "HEAD").Trim();
        await using var factory = Factory();
        using var reader = Client(factory);
        using var contributor = Client(factory);
        await SignIn(reader, HrReaders);
        await SignIn(contributor, HrContributors);
        const string restore = """{"version":"VERSION"}""";

        var denied = await reader.PostAsync("/api/history/systems/billing-service?bundle=hr", Json(restore.Replace("VERSION", first)));
        await contributor.PutAsync("/api/concepts/systems/billing-service/body?bundle=hr", Json("""{"body":"Replaced."}"""));
        var restored = await contributor.PostAsync("/api/history/systems/billing-service?bundle=hr", Json(restore.Replace("VERSION", first)));

        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        Assert.Equal("human:jdoe@agency.gov <jdoe@agency.gov>|Compendium", TestGit.Run(hr, "log", "-1", "--format=%an <%ae>|%cn").Trim());
        Assert.Equal(HttpStatusCode.OK, (await reader.GetAsync("/api/history/systems/billing-service?bundle=hr")).StatusCode);
    }

    [Fact]
    public async Task AReaderCommentsButOnlyAContributorAcceptsACorrection()
    {
        await using var factory = Factory();
        using var reader = Client(factory);
        using var contributor = Client(factory);
        await SignIn(reader, HrReaders);
        await SignIn(contributor, HrContributors);
        const string url = "/api/comments/systems/billing-service?bundle=hr";

        var created = await reader.PostAsync(url, Json("""{"kind":"correction","quote":"issues invoices","suggestion":"issues and voids invoices"}"""));
        var id = System.Text.Json.JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString();
        var readerAccepts = await reader.PostAsync($"{url}&thread={id}", Json("""{"action":"accept"}"""));
        var contributorAccepts = await contributor.PostAsync($"{url}&thread={id}", Json("""{"action":"accept"}"""));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, readerAccepts.StatusCode);
        Assert.Equal(HttpStatusCode.OK, contributorAccepts.StatusCode);
        Assert.Contains("issues and voids invoices", await File.ReadAllTextAsync(Path.Combine(_dir, "hr", "systems", "billing-service.md")));
    }

    [Fact]
    public async Task OnlyItsAuthorOrAContributorClosesAComment()
    {
        await using var factory = Factory();
        using var author = Client(factory);
        using var other = Client(factory);
        await SignIn(author, HrReaders);
        await SignInAs(other, "ann@agency.gov", HrReaders);
        const string url = "/api/comments/systems/billing-service?bundle=hr";
        var created = await author.PostAsync(url, Json("""{"text":"Who owns this?"}"""));
        var id = System.Text.Json.JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString();

        var otherCloses = await other.PostAsync($"{url}&thread={id}", Json("""{"action":"close"}"""));
        var authorCloses = await author.PostAsync($"{url}&thread={id}", Json("""{"action":"close"}"""));

        Assert.Equal(HttpStatusCode.Forbidden, otherCloses.StatusCode);
        Assert.Equal(HttpStatusCode.OK, authorCloses.StatusCode);
    }

    [Fact]
    public async Task SubmittersSeeTheirOwnAndAnotherReviewerDecides()
    {
        await using var factory = Factory();
        using var sam = Client(factory);
        using var ann = Client(factory);
        using var rae = Client(factory);
        await SignInAs(sam, "sam@agency.gov", HrContributors);
        await SignInAs(ann, "ann@agency.gov", HrContributors);
        await SignInAs(rae, "rae@agency.gov", HrReviewers);
        using var reader = Client(factory);
        await SignIn(reader, HrReaders);

        var created = await sam.PostAsync("/api/submissions?bundle=hr", Json("""{"title":"Leave policy","items":[{"title":"Leave","content":"Two weeks."}]}"""));
        var id = System.Text.Json.JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString();
        const string decide = """{"action":"decide","item":"i1","outcome":"record"}""";

        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync("/api/submissions?bundle=hr", Json("""{"title":"x","items":[{"title":"a","content":"b"}]}"""))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ann.GetAsync($"/api/submissions/{id}?bundle=hr")).StatusCode);
        Assert.DoesNotContain(id!, await ann.GetStringAsync("/api/submissions?bundle=hr"));
        Assert.Equal(HttpStatusCode.Forbidden, (await sam.PostAsync($"/api/submissions/{id}?bundle=hr", Json(decide))).StatusCode);
        Assert.Contains(id!, await rae.GetStringAsync("/api/submissions?bundle=hr"));
        Assert.Equal(HttpStatusCode.OK, (await rae.PostAsync($"/api/submissions/{id}?bundle=hr", Json(decide))).StatusCode);
        Assert.Contains("\"by\":\"human:rae@agency.gov\"", await sam.GetStringAsync($"/api/submissions/{id}?bundle=hr"));
    }

    [Fact]
    public async Task AReviewerDoesNotDecideOnTheirOwnSubmission()
    {
        await using var factory = Factory();
        using var rae = Client(factory);
        await SignInAs(rae, "rae@agency.gov", HrReviewers);

        var created = await rae.PostAsync("/api/submissions?bundle=hr", Json("""{"title":"Mine","items":[{"title":"a","content":"b"}]}"""));
        var id = System.Text.Json.JsonDocument.Parse(await created.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString();
        var own = await rae.PostAsync($"/api/submissions/{id}?bundle=hr", Json("""{"action":"decide","item":"i1","outcome":"record"}"""));

        Assert.Equal(HttpStatusCode.Forbidden, own.StatusCode);
        Assert.Contains("Another reviewer", await own.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task AnotherReleaseAuthorityApprovesWhatLeavesTheBundle()
    {
        await using var factory = Factory();
        using var dee = Client(factory);
        using var ray = Client(factory);
        using var rev = Client(factory);
        using var engOnly = Client(factory);
        await SignInAs(dee, "dee@agency.gov", HrContributors, EngReaders, HrRelease);
        await SignInAs(ray, "ray@agency.gov", HrReaders, HrRelease);
        await SignInAs(rev, "rev@agency.gov", HrReviewers);
        await SignInAs(engOnly, "eve@agency.gov", EngReaders);

        var drafted = await dee.PostAsync("/api/releases?bundle=hr",
            Json("""{"concept":"systems/billing-service","target":"eng","type":"System","title":"Invoicing","body":"Sends invoices."}"""));
        Assert.Equal(HttpStatusCode.Created, drafted.StatusCode);
        var id = JsonDocument.Parse(await drafted.Content.ReadAsStringAsync()).RootElement.GetProperty("id").GetString();
        const string approve = """{"action":"approve"}""";

        Assert.Equal(HttpStatusCode.Forbidden, (await dee.PostAsync($"/api/releases/{id}?bundle=hr", Json(approve))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await rev.PostAsync($"/api/releases/{id}?bundle=hr", Json(approve))).StatusCode);
        Assert.DoesNotContain(id!, await rev.GetStringAsync("/api/releases?bundle=hr"));
        Assert.Equal(HttpStatusCode.Forbidden, (await ray.PostAsync("/api/releases?bundle=hr", Json("""{"concept":"x","target":"eng"}"""))).StatusCode);
        var approved = await ray.PostAsync($"/api/releases/{id}?bundle=hr", Json(approve));
        Assert.Equal(HttpStatusCode.OK, approved.StatusCode);

        var released = JsonDocument.Parse(await approved.Content.ReadAsStringAsync()).RootElement.GetProperty("released").GetString();
        Assert.Contains("Sends invoices.", await engOnly.GetStringAsync($"/api/concepts/{released}?bundle=eng"));
        Assert.Contains("\"verified\"", await engOnly.GetStringAsync($"/api/concepts/{released}?bundle=eng"));
    }

    [Fact]
    public async Task AReleaseOnlyGoesToABundleTheDrafterCanRead()
    {
        await using var factory = Factory();
        using var sam = Client(factory);
        await SignInAs(sam, "sam@agency.gov", HrContributors);

        var drafted = await sam.PostAsync("/api/releases?bundle=hr",
            Json("""{"concept":"systems/billing-service","target":"eng","type":"System","title":"Invoicing","body":"Sends invoices."}"""));

        Assert.Equal(HttpStatusCode.BadRequest, drafted.StatusCode);
    }

    [Fact]
    public async Task ASharedFolderReachesOnlyThoseNamedWhoCanReadTheBundle()
    {
        await using var factory = Factory();
        using var ann = Client(factory);
        using var bob = Client(factory);
        using var eve = Client(factory);
        await SignInAs(ann, "ann@agency.gov", HrReaders);
        await SignInAs(bob, "bob@agency.gov", HrReaders);
        await SignInAs(eve, "eve@agency.gov", EngReaders);

        await ann.PostAsync("/api/bookmarks?bundle=hr", Json("""{"action":"create","name":"Onboarding"}"""));
        var folders = JsonDocument.Parse(await ann.GetStringAsync("/api/bookmarks?bundle=hr")).RootElement.GetProperty("folders");
        var id = folders[1].GetProperty("id").GetString();
        await ann.PostAsync("/api/bookmarks?bundle=hr", Json($$"""{"action":"toggle","folder":"{{id}}","concept":"systems/billing-service"}"""));
        var share = await ann.PostAsync("/api/bookmarks?bundle=hr", Json($$"""{"action":"share","folder":"{{id}}","people":["bob@agency.gov","eve@agency.gov"]}"""));
        Assert.Equal(HttpStatusCode.OK, share.StatusCode);

        var bobs = JsonDocument.Parse(await bob.GetStringAsync("/api/bookmarks?bundle=hr")).RootElement.GetProperty("shared");
        Assert.Equal("Billing Service", bobs[0].GetProperty("items")[0].GetProperty("title").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await eve.GetAsync("/api/bookmarks?bundle=hr")).StatusCode);
        Assert.Equal(0, JsonDocument.Parse(await eve.GetStringAsync("/api/bookmarks?bundle=eng")).RootElement.GetProperty("shared").GetArrayLength());
        var toggleOthers = await bob.PostAsync("/api/bookmarks?bundle=hr", Json($$"""{"action":"toggle","folder":"{{id}}","concept":"systems/billing-service"}"""));
        Assert.Equal(HttpStatusCode.BadRequest, toggleOthers.StatusCode);
    }

    [Fact]
    public async Task OnlyACuratorSeesTheReportAndItNamesNobody()
    {
        await using var factory = Factory(b => b.UseSetting("Compendium:Bundles:0:Curators:0", "hr-curators"));
        using var reader = Client(factory);
        using var curator = Client(factory);
        await SignInAs(reader, "ann@agency.gov", HrReaders, HrReviewers);
        await SignInAs(curator, "cy@agency.gov", "hr-curators");

        await reader.GetStringAsync("/api/concepts/systems/billing-service?bundle=hr");
        await reader.GetStringAsync("/api/concepts/search?q=zzzz-nothing&bundle=hr");

        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/reports?bundle=hr")).StatusCode);
        var report = await curator.GetStringAsync("/api/reports?bundle=hr");
        var billing = JsonDocument.Parse(report).RootElement.GetProperty("concepts").EnumerateArray().Single(c => c.GetProperty("id").GetString() == "systems/billing-service");
        Assert.Equal((0, 1), (billing.GetProperty("views").GetInt32(), billing.GetProperty("apiReads").GetInt32()));
        Assert.Equal(1, JsonDocument.Parse(report).RootElement.GetProperty("searchesWithoutResults").GetInt32());
        Assert.DoesNotContain("ann@", report);
        Assert.DoesNotContain("zzzz", report);
    }

    [Fact]
    public async Task ContributorWritesDraftsAttributedToThem()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, HrContributors);

        var created = await client.PostAsync("/api/concepts?bundle=hr", Json("""{"type":"Note","title":"Payroll Calendar","body":"# Dates"}"""));
        var stable = await client.PostAsync("/api/concepts?bundle=hr", Json("""{"type":"Note","title":"Sneaky","body":"# x","status":"stable"}"""));

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var file = Directory.EnumerateFiles(Path.Combine(_dir, "hr"), "payroll-calendar.md", SearchOption.AllDirectories).Single();
        var text = await File.ReadAllTextAsync(file);
        Assert.Contains("by: human:jdoe@agency.gov", text);
        Assert.Contains("status: draft", text);
        Assert.Equal(HttpStatusCode.Forbidden, stable.StatusCode);
        Assert.Empty(Directory.EnumerateFiles(Path.Combine(_dir, "hr"), "sneaky.md", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task ReviewerCannotApproveTheirOwnDraft()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, HrReviewers);
        await client.PostAsync("/api/concepts?bundle=hr", Json("""{"type":"Note","title":"Own Work","body":"# x"}"""));
        var id = Directory.EnumerateFiles(Path.Combine(_dir, "hr"), "own-work.md", SearchOption.AllDirectories).Single();
        var conceptId = Path.GetRelativePath(Path.Combine(_dir, "hr"), id).Replace('\\', '/')[..^3];

        var page = await client.GetStringAsync($"/concept/{conceptId}");

        Assert.Contains("another reviewer approves it", page);
        Assert.DoesNotContain("Approve &amp; Mark Stable", page);
    }

    [Fact]
    public async Task SettingsAreForAdministratorsOnly()
    {
        await using var factory = Factory();
        using var reader = Client(factory);
        using var admin = Client(factory);
        await SignIn(reader, HrReaders);
        await SignIn(admin, Admins);

        var readerPage = await reader.GetStringAsync("/settings");
        var adminPage = await admin.GetStringAsync("/settings");

        Assert.Contains("Administrators change the server's settings", readerPage);
        Assert.DoesNotContain("Language Model Configuration", readerPage);
        Assert.Contains("Language Model Configuration", adminPage);
        Assert.DoesNotContain("not-needed", adminPage);
    }

    [Fact]
    public async Task AuditLogRecordsSignInsReadsAndRefusals()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, HrReaders);
        await client.GetAsync("/api/concepts/search?bundle=hr&q=invoice");
        await client.GetAsync("/api/concepts?bundle=eng");
        await client.PostAsync("/api/concepts?bundle=hr", Json("""{"type":"Note","title":"x","body":"# x"}"""));

        var log = string.Join("\n", Directory.GetFiles(AuditDir, "audit-*.jsonl").Select(File.ReadAllText));

        Assert.Contains("\"action\":\"sign-in\"", log);
        Assert.Contains("\"action\":\"search\",\"outcome\":\"ok\",\"bundle\":\"hr\"", log);
        Assert.Contains("\"detail\":\"invoice\"", log);
        Assert.Contains("\"bundle\":null", log.Replace("\"target\":\"eng\"", "\"bundle\":null"));
        Assert.Contains("\"outcome\":\"not-found\"", log);
        Assert.Contains("\"action\":\"create\",\"outcome\":\"denied\"", log);
        Assert.Contains("jdoe@agency.gov", log);
    }

    [Fact]
    public async Task AuditPageIsForAuditorsOnly()
    {
        await using var factory = Factory();
        using var reader = Client(factory);
        using var auditor = Client(factory);
        await SignIn(reader, HrReaders);
        await SignIn(auditor, Auditors);

        var readerPage = await reader.GetStringAsync("/audit");
        var auditorPage = await auditor.GetStringAsync("/audit");

        Assert.Contains("Auditors read the audit log", readerPage);
        Assert.Contains("sign-in", auditorPage);
        Assert.Contains("jdoe@agency.gov", auditorPage);
    }

    [Fact]
    public async Task AuditorAndAdministratorRolesGiveNoContent()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, Admins, Auditors);

        Assert.Empty(await BundleIds(client));
    }

    [Fact]
    public async Task SignOutEndsTheSession()
    {
        await using var factory = Factory();
        using var client = Client(factory);
        await SignIn(client, HrReaders);
        var home = await client.GetStringAsync("/");
        var token = TokenInput().Match(home).Groups[1].Value;

        var signOut = await client.PostAsync("/sign-out", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = token }));

        Assert.Equal("/signed-out", signOut.Headers.Location!.ToString());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/bundles")).StatusCode);
    }

    [Fact]
    public async Task SessionEndsWhenItsTimeIsUp()
    {
        await using var factory = Factory(b => b.UseSetting("Compendium:Auth:SessionHours", "0.0005"));
        using var client = Client(factory);
        await SignIn(client, HrReaders);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/bundles")).StatusCode);

        await Task.Delay(TimeSpan.FromSeconds(2.5));

        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/bundles")).StatusCode);
    }

    [Fact]
    public async Task SignInWithFolderAccessOnWontStart()
    {
        await using var factory = Factory(b => b.UseSetting("Compendium:AllowFolderAccess", "true"));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("AllowFolderAccess", error.Message);
    }

    [Fact]
    public async Task RolesWithoutSignInWontStart()
    {
        await using var factory = Factory(b => b.UseSetting("Compendium:Auth:Mode", "None"));

        var error = Assert.Throws<InvalidOperationException>(() => factory.CreateClient());

        Assert.Contains("sign-in is off", error.Message);
    }

    [GeneratedRegex("name=\"__RequestVerificationToken\" value=\"([^\"]+)\"")]
    private static partial Regex TokenInput();

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, dir)));
        }

        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)), overwrite: true);
        }
    }
}
