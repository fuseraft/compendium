using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

public class ReleasesControllerTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private const string Source = "systems/billing-service";

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-releases-api-").FullName;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public ReleasesControllerTests()
    {
        foreach (var name in new[] { "secret", "open", "peer", "plain" })
        {
            foreach (var file in Directory.GetFiles(Sample, "*", SearchOption.AllDirectories))
            {
                var target = Path.Combine(_dir, name, Path.GetRelativePath(Sample, file));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(file, target);
            }
        }

        _factory = Factory(openLevel: "1");
        _client = _factory.CreateClient();
    }

    private WebApplicationFactory<Program> Factory(string openLevel) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Urls", "http://127.0.0.1");
            var bundles = new (string Id, string? Level)[] { ("secret", "2"), ("open", openLevel), ("peer", "2"), ("plain", null) };
            for (var i = 0; i < bundles.Length; i++)
            {
                builder.UseSetting($"Compendium:Bundles:{i}:Id", bundles[i].Id);
                builder.UseSetting($"Compendium:Bundles:{i}:Path", Path.Combine(_dir, bundles[i].Id));
                if (bundles[i].Level is { } level)
                {
                    builder.UseSetting($"Compendium:Bundles:{i}:Level", level);
                }
            }
        });

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        TestGit.DeleteTree(_dir);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> Post(string url, object body)
    {
        var response = await _client.PostAsync(url, new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    private Task<(HttpStatusCode Status, JsonElement Body)> Draft(string from = "secret", string to = "open", string title = "Invoicing") =>
        Post($"/api/releases?bundle={from}", new { concept = Source, target = to, type = "System", title, body = "A service sends invoices.", note = "Hosts removed." });

    [Fact]
    public async Task AnApprovedReleaseIsWrittenToTheLowerBundleOnly()
    {
        var (drafted, release) = await Draft();
        var id = release.GetProperty("id").GetString();
        Assert.Equal((HttpStatusCode.Created, "pending"), (drafted, release.GetProperty("state").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/concepts/system/invoicing?bundle=open")).StatusCode);

        var (approved, decided) = await Post($"/api/releases/{id}?bundle=secret", new { action = "approve" });

        Assert.Equal(HttpStatusCode.OK, approved);
        var released = decided.GetProperty("released").GetString();
        var copy = JsonDocument.Parse(await _client.GetStringAsync($"/api/concepts/{released}?bundle=open")).RootElement;
        Assert.Equal(("Invoicing", "stable"), (copy.GetProperty("title").GetString(), copy.GetProperty("status").GetString()));
        Assert.DoesNotContain(Source, copy.GetRawText());
        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/releases/{id}?bundle=secret", new { action = "approve" })).Status);
        Assert.Contains(id!, await _client.GetStringAsync("/api/releases?bundle=secret"));
    }

    [Theory]
    [InlineData("secret", "peer")]
    [InlineData("open", "secret")]
    [InlineData("plain", "open")]
    [InlineData("secret", "plain")]
    [InlineData("secret", "nowhere")]
    public async Task OnlyALowerLevelIsATarget(string from, string to)
    {
        var (status, body) = await Draft(from, to);

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Contains("lower level", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task RejectingNeedsAReasonAndKeepsItOutOfTheTarget()
    {
        var id = (await Draft()).Body.GetProperty("id").GetString();

        var (noReason, _) = await Post($"/api/releases/{id}?bundle=secret", new { action = "reject" });
        var (rejected, decided) = await Post($"/api/releases/{id}?bundle=secret", new { action = "reject", reason = "Still names the host." });

        Assert.Equal((HttpStatusCode.BadRequest, HttpStatusCode.OK), (noReason, rejected));
        Assert.Equal(("rejected", "Still names the host."), (decided.GetProperty("state").GetString(), decided.GetProperty("reason").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/concepts/system/invoicing?bundle=open")).StatusCode);
    }

    [Fact]
    public async Task ATargetNoLongerLowerIsNotReleasedTo()
    {
        var id = (await Draft()).Body.GetProperty("id").GetString();
        await using var raised = Factory(openLevel: "2");
        using var client = raised.CreateClient();

        var approve = await client.PostAsync($"/api/releases/{id}?bundle=secret", new StringContent("""{"action":"approve"}""", Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, approve.StatusCode);
        Assert.Contains("lower level any more", await approve.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/api/concepts/system/invoicing?bundle=open")).StatusCode);
    }

    [Fact]
    public async Task BadRequestsAreRefused()
    {
        var id = (await Draft()).Body.GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.BadRequest, (await Post($"/api/releases/{id}?bundle=secret", new { action = "publish" })).Status);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/releases/r-000000000000?bundle=secret")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync($"/api/releases/{id}?bundle=open")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/releases?bundle=secret", new { concept = "../x", target = "open", type = "T", title = "T", body = "B" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post("/api/releases?bundle=secret", new { concept = Source, target = "open", type = "T", title = "T", body = " " })).Status);
    }
}
