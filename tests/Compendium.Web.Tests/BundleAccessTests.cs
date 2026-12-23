using System.Net;
using System.Security.Claims;
using System.Text.Json;
using System.Text.RegularExpressions;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Compendium.Web.Tests;

/// <summary>A bundle the user can't read must be invisible everywhere: API, pages, cookie and selection form.</summary>
public partial class BundleAccessTests : IDisposable
{
    private static readonly string Sample = Path.GetFullPath(Path.Combine(
        AppContext.BaseDirectory, "..", "..", "..", "..", "..", "catalog", "sample"));

    private const string SecretTitle = "Project Nightjar";

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-access-").FullName;

    public BundleAccessTests()
    {
        foreach (var name in new[] { "open", "other", "secret" })
        {
            CopyDirectory(Sample, Path.Combine(_dir, name));
        }

        File.WriteAllText(Path.Combine(_dir, "secret", "systems", "nightjar.md"), $"""
            ---
            type: System
            title: {SecretTitle}
            description: Restricted system.
            ---
            # Overview

            Nightjar is restricted.
            """);
    }

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed class HideSecret : IBundleAccessPolicy
    {
        public BundleRole? RoleIn(ClaimsPrincipal user, BundleEntry bundle) => bundle.Id == "secret" ? null : BundleRole.Curator;

        public bool Has(ClaimsPrincipal user, GlobalRole role) => true;

        public bool IsReleaseAuthority(ClaimsPrincipal user, BundleEntry bundle) => true;
    }

    private WebApplicationFactory<Program> Factory(bool allowFolderAccess = false, bool withOther = true) =>
        new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Compendium:AllowFolderAccess", allowFolderAccess.ToString());
            builder.UseSetting("Compendium:Bundles:0:Id", "open");
            builder.UseSetting("Compendium:Bundles:0:Path", Path.Combine(_dir, "open"));
            builder.UseSetting("Compendium:Bundles:0:Marking", "CUI");
            builder.UseSetting("Compendium:Bundles:1:Id", "secret");
            builder.UseSetting("Compendium:Bundles:1:Name", "Secret Program");
            builder.UseSetting("Compendium:Bundles:1:Path", Path.Combine(_dir, "secret"));
            if (withOther)
            {
                builder.UseSetting("Compendium:Bundles:2:Id", "other");
                builder.UseSetting("Compendium:Bundles:2:Path", Path.Combine(_dir, "other"));
            }

            builder.ConfigureTestServices(services => services.AddSingleton<IBundleAccessPolicy, HideSecret>());
        });

    [Fact]
    public async Task BundleListLeavesOutHiddenBundlesAndFolderPaths()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var json = await client.GetStringAsync("/api/bundles");

        using var doc = JsonDocument.Parse(json);
        Assert.Equal(["open", "other"], doc.RootElement.EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        Assert.Equal("CUI", doc.RootElement[0].GetProperty("marking").GetString());
        Assert.DoesNotContain("secret", json, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_dir.Replace("\\", "\\\\"), json);
    }

    [Fact]
    public async Task HiddenBundleAnswersLikeOneThatDoesNotExist()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var hidden = await client.GetAsync("/api/concepts?bundle=secret");
        var missing = await client.GetAsync("/api/concepts?bundle=nothing-here");

        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(
            (await missing.Content.ReadAsStringAsync()).Replace("nothing-here", "X"),
            (await hidden.Content.ReadAsStringAsync()).Replace("secret", "X"));
    }

    [Fact]
    public async Task HiddenBundleCannotBeReadOrWritten()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var read = await client.GetAsync("/api/concepts/systems/nightjar?bundle=secret");
        var write = await client.PostAsync("/api/concepts?bundle=secret", new StringContent(
            """{"type":"Note","title":"Planted","body":"# x"}""", System.Text.Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.NotFound, read.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, write.StatusCode);
        Assert.False(Directory.EnumerateFiles(Path.Combine(_dir, "secret"), "planted*.md", SearchOption.AllDirectories).Any());
    }

    [Fact]
    public async Task SearchInAnotherBundleNeverReturnsHiddenContent()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        foreach (var bundle in new[] { "open", "other" })
        {
            var json = await client.GetStringAsync($"/api/concepts/search?q=Nightjar&bundle={bundle}");
            Assert.Contains("\"count\":0", json);
        }
    }

    [Fact]
    public async Task WithoutABundleIdTheCallersOnlyBundleIsUsed()
    {
        await using var factory = Factory(withOther: false);
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/concepts/search?q=Nightjar");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"count\":0", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task WithSeveralBundlesTheApiAsksWhichOne()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var response = await client.GetAsync("/api/concepts");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Missing required field: bundle", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CookieNamingAHiddenBundleFallsBackToOneTheUserMayRead()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", $"{BundleService.CookieName}=secret");

        var html = await (await client.SendAsync(request)).Content.ReadAsStringAsync();

        Assert.DoesNotContain(SecretTitle, html);
        Assert.DoesNotContain("Secret Program", html);
        Assert.Contains("Billing Service", html);
        Assert.Contains("bundle-marking", html);
    }

    [Fact]
    public async Task CookieNamingAReadableBundleSelectsIt()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/");
        request.Headers.Add("Cookie", $"{BundleService.CookieName}=other");

        var html = await (await client.SendAsync(request)).Content.ReadAsStringAsync();

        Assert.Contains("<strong>other</strong>", html);
        Assert.DoesNotContain("bundle-marking", html);
    }

    [Fact]
    public async Task BundlesPageListsOnlyReadableBundlesAndNoFolders()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/load-bundle");

        Assert.Contains("other", html);
        Assert.DoesNotContain("Secret Program", html);
        Assert.DoesNotContain("Open a Folder", html);
        Assert.DoesNotContain(_dir, html);
    }

    [Fact]
    public async Task NewBundlePageIsOffWithoutFolderAccess()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/new-bundle");

        Assert.Contains("only serves the bundles in its configuration", html);
        Assert.DoesNotContain("newBundlePath", html);
    }

    [Fact]
    public async Task SelectingAHiddenBundleIsRefused()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var token = await AntiforgeryToken(client);

        var hidden = await client.PostAsync("/bundles/select", Form(token, "secret"));
        var allowed = await client.PostAsync("/bundles/select", Form(token, "other"));

        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);
        Assert.False(hidden.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Redirect, allowed.StatusCode);
        Assert.Contains(allowed.Headers.GetValues("Set-Cookie"), c => c.StartsWith($"{BundleService.CookieName}=other;"));
    }

    [Fact]
    public async Task SelectingWithoutAnAntiforgeryTokenIsRefused()
    {
        await using var factory = Factory();
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var response = await client.PostAsync("/bundles/select", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["id"] = "other" }));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    private static async Task<string> AntiforgeryToken(HttpClient client)
    {
        var html = await client.GetStringAsync("/load-bundle");
        return TokenInput().Match(html).Groups[1].Value;
    }

    private static FormUrlEncodedContent Form(string token, string id) => new(new Dictionary<string, string>
    {
        ["__RequestVerificationToken"] = token,
        ["id"] = id,
    });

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
