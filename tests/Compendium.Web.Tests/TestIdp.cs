using System.IO.Compression;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Web;
using ITfoxtec.Identity.Saml2;
using ITfoxtec.Identity.Saml2.Schemas;
using Microsoft.IdentityModel.Tokens.Saml2;

namespace Compendium.Web.Tests;

/// <summary>A SAML identity provider for tests: a throwaway signing certificate, a metadata file, and signed responses.</summary>
public sealed partial class TestIdp : IDisposable
{
    public const string EntityId = "https://idp.test/tenant";
    public const string SpEntityId = "https://compendium.test";

    private readonly string _dir = Directory.CreateTempSubdirectory("compendium-idp-").FullName;

    public TestIdp()
    {
        Certificate = NewCertificate("CN=Test IdP");
        MetadataPath = Path.Combine(_dir, "idp-metadata.xml");
        File.WriteAllText(MetadataPath, Metadata(Certificate));
    }

    public X509Certificate2 Certificate { get; }

    public string MetadataPath { get; }

    public void Dispose()
    {
        Certificate.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    public static X509Certificate2 NewCertificate(string subject)
    {
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest(subject, rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(1));
        // Re-imported so the private key can sign on every platform.
        return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);
    }

    /// <summary>Reads the request id and RelayState out of the redirect Compendium sends to the identity provider.</summary>
    public static (string RequestId, string RelayState) ReadLoginRedirect(string location)
    {
        var query = HttpUtility.ParseQueryString(new Uri(location).Query);
        var deflated = Convert.FromBase64String(query["SAMLRequest"]!);
        using var input = new DeflateStream(new MemoryStream(deflated), CompressionMode.Decompress);
        using var reader = new StreamReader(input, Encoding.UTF8);
        var xml = reader.ReadToEnd();
        return (RequestIdAttribute().Match(xml).Groups[1].Value, query["RelayState"]!);
    }

    /// <summary>A signed response, as the form fields a browser would post to the assertion consumer service.</summary>
    public Dictionary<string, string> Response(
        string inResponseTo,
        string relayState,
        string name = "jdoe@agency.gov",
        IEnumerable<string>? groups = null,
        IEnumerable<Claim>? extraClaims = null,
        string audience = SpEntityId,
        X509Certificate2? signWith = null,
        Saml2StatusCodes status = Saml2StatusCodes.Success,
        string acsUrl = "http://localhost/saml/acs")
    {
        var config = new Saml2Configuration
        {
            Issuer = EntityId,
            SigningCertificate = signWith ?? Certificate,
        };

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, name),
            new("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name", name),
            new("http://schemas.microsoft.com/identity/claims/displayname", "Jane Doe"),
        };
        claims.AddRange((groups ?? []).Select(g => new Claim("http://schemas.microsoft.com/ws/2008/06/identity/claims/groups", g)));
        claims.AddRange(extraClaims ?? []);

        var response = new Saml2AuthnResponse(config)
        {
            InResponseTo = new Saml2Id(inResponseTo),
            Status = status,
            Destination = new Uri(acsUrl),
            NameId = new Saml2NameIdentifier(name),
            ClaimsIdentity = new ClaimsIdentity(claims),
        };
        if (status == Saml2StatusCodes.Success)
        {
            response.CreateSecurityToken(audience, subjectConfirmationLifetime: 5, issuedTokenLifetime: 60);
        }

        var binding = new Saml2PostBinding { RelayState = relayState };
        binding.Bind(response);
        return new Dictionary<string, string>
        {
            ["SAMLResponse"] = FormField(binding.PostContent, "SAMLResponse"),
            ["RelayState"] = relayState,
        };
    }

    private static string FormField(string html, string name) =>
        HttpUtility.HtmlDecode(Regex.Match(html, $"name=\"{name}\" value=\"([^\"]*)\"").Groups[1].Value);

    private static string Metadata(X509Certificate2 certificate) => $"""
        <EntityDescriptor xmlns="urn:oasis:names:tc:SAML:2.0:metadata" entityID="{EntityId}">
          <IDPSSODescriptor protocolSupportEnumeration="urn:oasis:names:tc:SAML:2.0:protocol">
            <KeyDescriptor use="signing">
              <KeyInfo xmlns="http://www.w3.org/2000/09/xmldsig#">
                <X509Data><X509Certificate>{Convert.ToBase64String(certificate.Export(X509ContentType.Cert))}</X509Certificate></X509Data>
              </KeyInfo>
            </KeyDescriptor>
            <SingleSignOnService Binding="urn:oasis:names:tc:SAML:2.0:bindings:HTTP-Redirect" Location="https://idp.test/sso" />
          </IDPSSODescriptor>
        </EntityDescriptor>
        """;

    [GeneratedRegex("ID=\"([^\"]+)\"")]
    private static partial Regex RequestIdAttribute();
}
