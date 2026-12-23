using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Compendium.Web.Tests;

public class BookmarksControllerTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-bookmarks-api-").FullName;
    private readonly WebApplicationFactory<Program> _factory;
    private readonly HttpClient _client;

    public BookmarksControllerTests()
    {
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Compendium:BundlePath", Sample);
            builder.UseSetting("Compendium:DataPath", _dir);
            builder.UseSetting("Urls", "http://127.0.0.1");
        });
        _client = _factory.CreateClient();
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> Post(object body)
    {
        var response = await _client.PostAsync("/api/bookmarks", new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
        return (response.StatusCode, JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement);
    }

    [Fact]
    public async Task SavingAConceptShowsItWithItsTitle()
    {
        var (status, body) = await Post(new { action = "toggle", concept = "systems/billing-service" });

        Assert.Equal(HttpStatusCode.OK, status);
        var item = body.GetProperty("folders")[0].GetProperty("items")[0];
        Assert.Equal(("systems/billing-service", "Billing Service"), (item.GetProperty("concept").GetString(), item.GetProperty("title").GetString()));
        Assert.Equal(0, body.GetProperty("shared").GetArrayLength());
    }

    [Fact]
    public async Task BadRequestsAreRefused()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await Post(new { action = "toggle", concept = "nope/missing" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(new { action = "explode" })).Status);
        Assert.Equal(HttpStatusCode.BadRequest, (await Post(new { action = "create", name = " " })).Status);
        var (share, error) = await Post(new { action = "share", people = new[] { "bob" } });
        Assert.Equal(HttpStatusCode.BadRequest, share);
        Assert.Contains("needs sign-in", error.GetProperty("error").GetString());
    }
}
