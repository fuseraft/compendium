using System.Security.Claims;

namespace Compendium.Web.Services;

/// <summary>What a user may do in one bundle. Each role includes the ones below it.</summary>
public enum BundleRole
{
    /// <summary>Browse, search, read and chat.</summary>
    Reader = 1,

    /// <summary>Also submit: upload, create and edit drafts, link and flag.</summary>
    Contributor = 2,

    /// <summary>Also approve or reject drafts, but never their own.</summary>
    Reviewer = 3,

    /// <summary>Also delete reviewed concepts.</summary>
    Curator = 4,
}

/// <summary>Server-wide roles. Neither gives access to any bundle's content.</summary>
public enum GlobalRole
{
    /// <summary>Changes the server's settings, such as the model provider.</summary>
    Administrator,

    /// <summary>Reads the audit log.</summary>
    Auditor,
}

/// <summary>The groups (or app roles) that hold each role in a bundle.</summary>
public sealed record BundleRoles(
    IReadOnlyList<string> Readers,
    IReadOnlyList<string> Contributors,
    IReadOnlyList<string> Reviewers,
    IReadOnlyList<string> Curators)
{
    public static readonly BundleRoles None = new([], [], [], []);

    public bool IsEmpty => Readers.Count + Contributors.Count + Reviewers.Count + Curators.Count == 0;

    public IEnumerable<string> All => Readers.Concat(Contributors).Concat(Reviewers).Concat(Curators);

    /// <summary>The highest role any of <paramref name="memberships"/> holds, or null.</summary>
    public BundleRole? HighestFor(IReadOnlySet<string> memberships)
    {
        if (Curators.Any(memberships.Contains))
        {
            return BundleRole.Curator;
        }

        if (Reviewers.Any(memberships.Contains))
        {
            return BundleRole.Reviewer;
        }

        if (Contributors.Any(memberships.Contains))
        {
            return BundleRole.Contributor;
        }

        return Readers.Any(memberships.Contains) ? BundleRole.Reader : null;
    }
}

/// <summary>Decides what a user may do. Everything a user sees or asks the agent about goes through it.</summary>
public interface IBundleAccessPolicy
{
    /// <summary>The user's role in <paramref name="bundle"/>, or null when they may not read it at all.</summary>
    BundleRole? RoleIn(ClaimsPrincipal user, BundleEntry bundle);

    bool Has(ClaimsPrincipal user, GlobalRole role);

    /// <summary>Whether the user approves sanitized copies of <paramref name="bundle"/>'s content.</summary>
    bool IsReleaseAuthority(ClaimsPrincipal user, BundleEntry bundle);
}

/// <summary>The policy for a single-user local server: whoever reaches it may do everything.</summary>
public sealed class OpenAccessPolicy : IBundleAccessPolicy
{
    public BundleRole? RoleIn(ClaimsPrincipal user, BundleEntry bundle) => BundleRole.Curator;

    public bool Has(ClaimsPrincipal user, GlobalRole role) => true;

    public bool IsReleaseAuthority(ClaimsPrincipal user, BundleEntry bundle) => true;
}

/// <summary>Roles from the groups a signed-in user belongs to. Anyone not signed in may do nothing.</summary>
public sealed class MembershipAccessPolicy(AuthSettings settings) : IBundleAccessPolicy
{
    public BundleRole? RoleIn(ClaimsPrincipal user, BundleEntry bundle) =>
        user.Identity?.IsAuthenticated == true ? bundle.Roles.HighestFor(AuthClaims.Memberships(user)) : null;

    public bool Has(ClaimsPrincipal user, GlobalRole role)
    {
        if (user.Identity?.IsAuthenticated != true)
        {
            return false;
        }

        var holders = role == GlobalRole.Administrator ? settings.Administrators : settings.Auditors;
        var memberships = AuthClaims.Memberships(user);
        return holders.Any(memberships.Contains);
    }

    public bool IsReleaseAuthority(ClaimsPrincipal user, BundleEntry bundle) =>
        user.Identity?.IsAuthenticated == true && bundle.ReleaseAuthorities.Any(AuthClaims.Memberships(user).Contains);
}

/// <summary>The catalog as one user may see it. A bundle they can't read looks exactly like one that doesn't exist.</summary>
public sealed class BundleAccess(BundleCatalog catalog, IBundleAccessPolicy policy)
{
    public BundleCatalog Catalog => catalog;

    public IReadOnlyList<BundleEntry> Available(ClaimsPrincipal user) =>
        [.. catalog.Entries.Where(e => policy.RoleIn(user, e) is not null)];

    public BundleEntry? Find(ClaimsPrincipal user, string? id) =>
        catalog.Find(id) is { } entry && policy.RoleIn(user, entry) is not null ? entry : null;

    public BundleRole? RoleIn(ClaimsPrincipal user, BundleEntry bundle) => policy.RoleIn(user, bundle);

    public bool Has(ClaimsPrincipal user, GlobalRole role) => policy.Has(user, role);

    public bool IsReleaseAuthority(ClaimsPrincipal user, BundleEntry bundle) => policy.IsReleaseAuthority(user, bundle);

    /// <summary>The bundles, among those the user can read, that <paramref name="source"/>'s content may be released to.</summary>
    public IReadOnlyList<BundleEntry> ReleaseTargets(ClaimsPrincipal user, BundleEntry source) =>
        source.Level is { } level ? [.. Available(user).Where(e => e.Level < level)] : [];
}
