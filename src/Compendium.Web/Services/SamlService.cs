using System.Security.Claims;
using System.Security.Cryptography;
using System.ServiceModel.Security;
using System.Text.Json;
using ITfoxtec.Identity.Saml2;
using ITfoxtec.Identity.Saml2.MvcCore;
using ITfoxtec.Identity.Saml2.Schemas;
using ITfoxtec.Identity.Saml2.Schemas.Metadata;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.IdentityModel.Tokens;

namespace Compendium.Web.Services;

/// <summary>Why a sign-in was refused. The sign-in error page turns each into a message; nothing from the response is echoed.</summary>
public enum SignInFailure
{
    Refused,
    Invalid,
    Expired,
    Unsolicited,
    NoName,
    TooManyGroups,
    Unavailable,
}

/// <summary>Service-provider side of SAML 2.0 sign-in: the request to the identity provider and the checks on its answer.</summary>
public sealed class SamlService
{
    private const string GroupsOverageClaim = "http://schemas.microsoft.com/claims/groups.link";
    private const string DisplayNameClaim = "http://schemas.microsoft.com/identity/claims/displayname";
    private static readonly TimeSpan MetadataLifetime = TimeSpan.FromHours(12);
    private static readonly TimeSpan SignInWindow = TimeSpan.FromMinutes(10);

    private readonly AuthSettings _auth;
    private readonly SamlSettings _saml;
    private readonly IReadOnlySet<string> _mentioned;
    private readonly ITimeLimitedDataProtector _relayProtector;
    private readonly ITokenReplayCache _replayCache;
    private readonly ILogger<SamlService> _logger;
    private readonly Func<string, EntityDescriptor> _readMetadata;
    private readonly Lock _gate = new();
    private Saml2Configuration? _config;
    private DateTimeOffset _loadedAt;

    public SamlService(
        AuthSettings auth,
        BundleCatalog catalog,
        IDataProtectionProvider dataProtection,
        IMemoryCache cache,
        ILogger<SamlService> logger,
        Func<string, EntityDescriptor>? readMetadata = null)
    {
        _auth = auth;
        _saml = auth.Saml ?? throw new InvalidOperationException("SAML sign-in isn't configured.");
        _mentioned = auth.MentionedMemberships(catalog);
        _relayProtector = dataProtection.CreateProtector("Compendium.Saml.RelayState").ToTimeLimitedDataProtector();
        _replayCache = new MemoryReplayCache(cache);
        _logger = logger;
        _readMetadata = readMetadata ?? ReadMetadata;
    }

    public string EntityId => _saml.EntityId;

    /// <summary>The identity provider's URL for a new sign-in. The request id rides in a protected RelayState, so any instance can check the answer.</summary>
    public string LoginRedirect(Uri acsUrl, string returnUrl)
    {
        var config = Configuration();
        var request = new Saml2AuthnRequest(config) { AssertionConsumerServiceUrl = acsUrl };
        var binding = new Saml2RedirectBinding
        {
            RelayState = _relayProtector.Protect(
                JsonSerializer.Serialize(new Relay(request.IdAsString, SafeReturnUrl(returnUrl))), SignInWindow),
        };
        binding.Bind(request);
        return binding.RedirectLocation.OriginalString;
    }

    /// <summary>Checks the identity provider's answer and builds the session's user, keeping only the groups the configuration mentions.</summary>
    public SignInOutcome HandleResponse(HttpRequest httpRequest, DateTimeOffset now)
    {
        Saml2Configuration config;
        try
        {
            config = Configuration();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Couldn't read the identity provider's metadata.");
            return SignInOutcome.Fail(SignInFailure.Unavailable);
        }

        var generic = httpRequest.ToGenericHttpRequest(validate: true);
        var binding = new Saml2PostBinding();
        var response = new Saml2AuthnResponse(config);

        Relay? relay;
        try
        {
            binding.ReadSamlResponse(generic, response);
            relay = JsonSerializer.Deserialize<Relay>(_relayProtector.Unprotect(binding.RelayState ?? ""));
        }
        catch (CryptographicException)
        {
            return SignInOutcome.Fail(SignInFailure.Expired);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Unreadable SAML response.");
            return SignInOutcome.Fail(SignInFailure.Invalid);
        }

        if (relay is null || response.InResponseToAsString != relay.RequestId)
        {
            return SignInOutcome.Fail(SignInFailure.Unsolicited);
        }

        if (response.Status != Saml2StatusCodes.Success)
        {
            return SignInOutcome.Fail(SignInFailure.Refused, relay.ReturnUrl);
        }

        try
        {
            binding.Unbind(generic, response);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Signature, issuer, audience, validity window or replay: all mean the same to the user.
            _logger.LogWarning(ex, "Rejected SAML response.");
            return SignInOutcome.Fail(SignInFailure.Invalid, relay.ReturnUrl);
        }

        var source = response.ClaimsIdentity;
        if (source.HasClaim(c => c.Type == GroupsOverageClaim))
        {
            return SignInOutcome.Fail(SignInFailure.TooManyGroups, relay.ReturnUrl);
        }

        var name = _saml.NameClaims.Select(t => source.FindFirst(t)?.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
        if (name is null)
        {
            return SignInOutcome.Fail(SignInFailure.NoName, relay.ReturnUrl);
        }

        var identity = new ClaimsIdentity(CookieAuthenticationDefaults.AuthenticationScheme, ClaimTypes.Name, ClaimTypes.Role);
        identity.AddClaim(new Claim(ClaimTypes.Name, name.Trim()));
        if (source.FindFirst(DisplayNameClaim)?.Value is { Length: > 0 } display)
        {
            identity.AddClaim(new Claim(AuthClaims.DisplayName, display));
        }

        foreach (var membership in source.Claims
            .Where(c => _saml.MembershipClaims.Contains(c.Type) && _mentioned.Contains(c.Value))
            .Select(c => c.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            identity.AddClaim(new Claim(AuthClaims.Member, membership));
        }

        identity.AddClaim(new Claim(AuthClaims.Expires, now.Add(_auth.Session).ToUnixTimeSeconds().ToString()));
        return new SignInOutcome(new ClaimsPrincipal(identity), null, relay.ReturnUrl);
    }

    /// <summary>The service provider's metadata, to import into the identity provider.</summary>
    public string Metadata(Uri acsUrl)
    {
        var descriptor = new EntityDescriptor(new Saml2Configuration { Issuer = _saml.EntityId }, signMetadata: false)
        {
            SPSsoDescriptor = new SPSsoDescriptor
            {
                WantAssertionsSigned = true,
                AssertionConsumerServices = [new AssertionConsumerService { Binding = ProtocolBindings.HttpPost, Location = acsUrl }],
            },
        };
        return new Saml2Metadata(descriptor).CreateMetadata().ToXml();
    }

    /// <summary>Only a path on this site: anything else would make sign-in an open redirect.</summary>
    public static string SafeReturnUrl(string? returnUrl) =>
        returnUrl is { Length: > 0 } url && url[0] == '/' && !url.StartsWith("//", StringComparison.Ordinal)
            && !url.StartsWith("/\\", StringComparison.Ordinal) && !url.Contains('\n') && !url.Contains('\r')
            ? url
            : "/";

    // The identity provider's metadata, re-read twice a day so a signing certificate rollover is picked up.
    private Saml2Configuration Configuration()
    {
        lock (_gate)
        {
            if (_config is not null && DateTimeOffset.UtcNow - _loadedAt < MetadataLifetime)
            {
                return _config;
            }

            try
            {
                _config = Build(_readMetadata(_saml.IdpMetadata));
                _loadedAt = DateTimeOffset.UtcNow;
            }
            catch (Exception ex) when (_config is not null && ex is not OperationCanceledException)
            {
                _logger.LogWarning(ex, "Couldn't refresh the identity provider's metadata; keeping the copy from {LoadedAt}.", _loadedAt);
                _loadedAt = DateTimeOffset.UtcNow - MetadataLifetime + TimeSpan.FromMinutes(5);
            }

            return _config;
        }
    }

    private Saml2Configuration Build(EntityDescriptor metadata)
    {
        var idp = metadata.IdPSsoDescriptor ?? throw new InvalidOperationException("The metadata has no IdPSSODescriptor.");
        var certificates = idp.SigningCertificates?.ToList() ?? [];
        if (certificates.Count == 0)
        {
            throw new InvalidOperationException("The metadata has no signing certificate.");
        }

        var sso = idp.SingleSignOnServices?.FirstOrDefault(s => s.Binding == ProtocolBindings.HttpRedirect)
            ?? throw new InvalidOperationException("The metadata has no HTTP-Redirect single sign-on endpoint.");

        var config = new Saml2Configuration
        {
            Issuer = _saml.EntityId,
            SingleSignOnDestination = sso.Location,
            AllowedIssuer = metadata.EntityId,
            AudienceRestricted = true,
            // The certificates are pinned by the metadata, which is how Entra ID's self-signed ones are trusted.
            CertificateValidationMode = X509CertificateValidationMode.None,
            RevocationMode = System.Security.Cryptography.X509Certificates.X509RevocationMode.NoCheck,
            DetectReplayedTokens = true,
            TokenReplayCache = _replayCache,
        };
        config.AllowedAudienceUris.Add(_saml.EntityId);
        config.SignatureValidationCertificates.AddRange(certificates);
        return config;
    }

    private static EntityDescriptor ReadMetadata(string source) =>
        Uri.TryCreate(source, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp)
            ? new EntityDescriptor().ReadIdPSsoDescriptorFromUrl(uri)
            : new EntityDescriptor().ReadIdPSsoDescriptorFromFile(source);

    private sealed record Relay(string RequestId, string ReturnUrl);

    // Each assertion is accepted once; per instance, which covers a replay against the server that took it.
    private sealed class MemoryReplayCache(IMemoryCache cache) : ITokenReplayCache
    {
        public bool TryAdd(string securityToken, DateTime expiresOn)
        {
            var key = "saml-replay:" + securityToken;
            if (cache.TryGetValue(key, out _))
            {
                return false;
            }

            cache.Set(key, true, expiresOn.ToUniversalTime() > DateTime.UtcNow ? expiresOn.ToUniversalTime() : DateTime.UtcNow.AddMinutes(10));
            return true;
        }

        public bool TryFind(string securityToken) => cache.TryGetValue("saml-replay:" + securityToken, out _);
    }
}

/// <summary>A checked sign-in: the user to start a session for, or why there is none.</summary>
public sealed record SignInOutcome(ClaimsPrincipal? User, SignInFailure? Failure, string ReturnUrl)
{
    public static SignInOutcome Fail(SignInFailure failure, string returnUrl = "/") => new(null, failure, returnUrl);
}
