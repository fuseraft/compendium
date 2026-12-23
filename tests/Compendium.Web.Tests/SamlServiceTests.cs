using System.Security.Claims;
using Compendium.Web.Services;
using ITfoxtec.Identity.Saml2.Schemas;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Primitives;

namespace Compendium.Web.Tests;

public class SamlServiceTests : IDisposable
{
    private const string Readers = "11111111-aaaa-4aaa-8aaa-111111111111";
    private const string Admins = "22222222-bbbb-4bbb-8bbb-222222222222";

    private readonly TestIdp _idp = new();
    private readonly string _bundle = Directory.CreateTempSubdirectory("compendium-saml-bundle-").FullName;
    private readonly SamlService _service;

    public SamlServiceTests()
    {
        var auth = new AuthSettings(
            AuthMode.Saml,
            new SamlSettings(_idp.MetadataPath, TestIdp.SpEntityId, null,
                ["http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name"],
                ["http://schemas.microsoft.com/ws/2008/06/identity/claims/groups"]),
            TimeSpan.FromHours(8),
            [Admins],
            []);
        var catalog = new BundleCatalog(
            [new BundleEntry("hr", "HR", _bundle, "CUI") { Roles = new BundleRoles([Readers], [], [], []) }],
            allowFolderAccess: false);
        _service = new SamlService(auth, catalog, new EphemeralDataProtectionProvider(),
            new MemoryCache(new MemoryCacheOptions()), NullLogger<SamlService>.Instance);
    }

    public void Dispose()
    {
        _idp.Dispose();
        Directory.Delete(_bundle, recursive: true);
    }

    private (string RequestId, string Relay) StartSignIn(string returnUrl = "/concept/x") =>
        TestIdp.ReadLoginRedirect(_service.LoginRedirect(new Uri("http://localhost/saml/acs"), returnUrl));

    private static HttpRequest Post(Dictionary<string, string> form)
    {
        var context = new DefaultHttpContext();
        context.Request.Method = "POST";
        context.Request.ContentType = "application/x-www-form-urlencoded";
        context.Request.Form = new FormCollection(form.ToDictionary(kv => kv.Key, kv => new StringValues(kv.Value)));
        return context.Request;
    }

    [Fact]
    public void LoginRedirectGoesToTheIdentityProvider()
    {
        var location = _service.LoginRedirect(new Uri("http://localhost/saml/acs"), "/");

        Assert.StartsWith("https://idp.test/sso?", location);
        Assert.Contains("SAMLRequest=", location);
        Assert.Contains("RelayState=", location);
    }

    [Fact]
    public void ValidResponseSignsInKeepingOnlyTheGroupsTheConfigurationNames()
    {
        var (id, relay) = StartSignIn();
        var form = _idp.Response(id, relay, groups: [Readers, Admins, "33333333-not-mentioned"]);

        var outcome = _service.HandleResponse(Post(form), DateTimeOffset.UtcNow);

        Assert.Null(outcome.Failure);
        Assert.Equal("/concept/x", outcome.ReturnUrl);
        var user = outcome.User!;
        Assert.Equal("jdoe@agency.gov", user.Identity!.Name);
        Assert.Equal("Jane Doe", user.FindFirst(AuthClaims.DisplayName)?.Value);
        Assert.Equal(new[] { Admins, Readers }.Order(), user.FindAll(AuthClaims.Member).Select(c => c.Value).Order());
        Assert.DoesNotContain(user.Claims, c => c.Value.Contains("not-mentioned"));
        Assert.False(AuthClaims.IsExpired(user, DateTimeOffset.UtcNow.AddHours(7)));
        Assert.True(AuthClaims.IsExpired(user, DateTimeOffset.UtcNow.AddHours(9)));
    }

    [Fact]
    public void ResponseSignedWithAnotherCertificateIsRejected()
    {
        var (id, relay) = StartSignIn();
        using var impostor = TestIdp.NewCertificate("CN=Impostor");

        var outcome = _service.HandleResponse(Post(_idp.Response(id, relay, signWith: impostor)), DateTimeOffset.UtcNow);

        Assert.Equal(SignInFailure.Invalid, outcome.Failure);
        Assert.Null(outcome.User);
    }

    [Fact]
    public void ResponseForAnotherApplicationIsRejected()
    {
        var (id, relay) = StartSignIn();

        var outcome = _service.HandleResponse(Post(_idp.Response(id, relay, audience: "https://other-app.test")), DateTimeOffset.UtcNow);

        Assert.Equal(SignInFailure.Invalid, outcome.Failure);
    }

    [Fact]
    public void ResponseToARequestThisServerDidNotSendIsRejected()
    {
        var (_, relay) = StartSignIn();

        var outcome = _service.HandleResponse(Post(_idp.Response("_someone-elses-request", relay)), DateTimeOffset.UtcNow);

        Assert.Equal(SignInFailure.Unsolicited, outcome.Failure);
    }

    [Fact]
    public void ForgedRelayStateIsRejected()
    {
        var (id, _) = StartSignIn();

        var outcome = _service.HandleResponse(Post(_idp.Response(id, "forged-relay-state")), DateTimeOffset.UtcNow);

        Assert.Equal(SignInFailure.Expired, outcome.Failure);
    }

    [Fact]
    public void TheSameResponseIsAcceptedOnlyOnce()
    {
        var (id, relay) = StartSignIn();
        var form = _idp.Response(id, relay, groups: [Readers]);

        var first = _service.HandleResponse(Post(form), DateTimeOffset.UtcNow);
        var replay = _service.HandleResponse(Post(form), DateTimeOffset.UtcNow);

        Assert.Null(first.Failure);
        Assert.Equal(SignInFailure.Invalid, replay.Failure);
    }

    [Fact]
    public void TooManyGroupsToListIsRefusedRatherThanGuessed()
    {
        var (id, relay) = StartSignIn();
        var overage = new Claim("http://schemas.microsoft.com/claims/groups.link", "https://graph.microsoft.us/v1.0/users/x/getMemberObjects");

        var outcome = _service.HandleResponse(Post(_idp.Response(id, relay, extraClaims: [overage])), DateTimeOffset.UtcNow);

        Assert.Equal(SignInFailure.TooManyGroups, outcome.Failure);
    }

    [Fact]
    public void IdentityProviderRefusalIsReported()
    {
        var (id, relay) = StartSignIn();

        var outcome = _service.HandleResponse(Post(_idp.Response(id, relay, status: Saml2StatusCodes.Requester)), DateTimeOffset.UtcNow);

        Assert.Equal(SignInFailure.Refused, outcome.Failure);
    }

    [Theory]
    [InlineData("/concept/systems/a", "/concept/systems/a")]
    [InlineData("https://evil.test/", "/")]
    [InlineData("//evil.test/", "/")]
    [InlineData("/\\evil.test", "/")]
    [InlineData("", "/")]
    [InlineData(null, "/")]
    public void ReturnUrlStaysOnThisSite(string? returnUrl, string expected) =>
        Assert.Equal(expected, SamlService.SafeReturnUrl(returnUrl));

    [Fact]
    public void MetadataNamesTheApplicationAndWhereToPost()
    {
        var xml = _service.Metadata(new Uri("https://compendium.test/saml/acs"));

        Assert.Contains($"entityID=\"{TestIdp.SpEntityId}\"", xml);
        Assert.Contains("Location=\"https://compendium.test/saml/acs\"", xml);
    }
}
