using System.Security.Claims;

namespace Compendium.Web.Services;

/// <summary>Decides whether a user may read a bundle. Everything a user sees or asks the agent about goes through it.</summary>
public interface IBundleAccessPolicy
{
    bool CanRead(ClaimsPrincipal user, BundleEntry bundle);
}

/// <summary>The policy for a single-user local server: whoever reaches it may read every bundle.</summary>
public sealed class OpenAccessPolicy : IBundleAccessPolicy
{
    public bool CanRead(ClaimsPrincipal user, BundleEntry bundle) => true;
}

/// <summary>The catalog as one user may see it. A bundle they can't read looks exactly like one that doesn't exist.</summary>
public sealed class BundleAccess(BundleCatalog catalog, IBundleAccessPolicy policy)
{
    public BundleCatalog Catalog => catalog;

    public IReadOnlyList<BundleEntry> Available(ClaimsPrincipal user) =>
        [.. catalog.Entries.Where(e => policy.CanRead(user, e))];

    public BundleEntry? Find(ClaimsPrincipal user, string? id) =>
        catalog.Find(id) is { } entry && policy.CanRead(user, entry) ? entry : null;
}
