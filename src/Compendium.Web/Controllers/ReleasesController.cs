using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>
/// Sanitized copies of a bundle's content for a bundle with a lower level. A contributor drafts one; a release
/// authority for the source bundle approves it, and only then is it written to the other bundle. An authority
/// needs only to read the bundle: what they hold is the release group, not a role for writing.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class ReleasesController(BundleAccess access, AuditLog audit, AuthSettings auth) : BundleApiController(access, audit, auth)
{
    [HttpGet]
    public ActionResult<IReadOnlyList<ReleaseDto>> List([FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "releases", out var entry, out var error))
        {
            return error!;
        }

        Audit("releases", entry);
        return Ok(Releases.All(entry.Root).Where(r => MaySee(entry, r)).Select(ReleaseDto.From).ToList());
    }

    [HttpGet("{id}")]
    public ActionResult<ReleaseDto> Get(string id, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "release", out var entry, out var error))
        {
            return error!;
        }

        if (Releases.Find(entry.Root, id) is not { } release || !MaySee(entry, release))
        {
            Audit("release", entry, id, outcome: "not-found");
            return NotFound(new ApiErrorResponse { Error = "Release not found", Id = id });
        }

        Audit("release", entry, id);
        return Ok(ReleaseDto.From(release));
    }

    [HttpPost]
    public ActionResult<ReleaseDto> Propose([FromBody] NewReleaseRequest request, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "release-draft", out var entry, out var error))
        {
            return error!;
        }

        // A bundle the caller can't read, or that isn't lower, looks the same: not a place this can go.
        var target = _access.ReleaseTargets(User, entry).FirstOrDefault(e => e.Id == request.Target?.Trim());
        if (target is null)
        {
            Audit("release-draft", entry, request.Concept, detail: request.Target, outcome: "denied");
            return BadRequest(new ApiErrorResponse
            {
                Error = "target must be a bundle with a lower level than this one",
                Details = entry.Level is null ? "This bundle has no Level, so nothing is released from it" : null,
            });
        }

        var result = Releases.Propose(
            entry.Root, NormalizeId(request.Concept), target.Id, request.Type ?? "", request.Title ?? "", request.Description, request.Body ?? "",
            request.Note, Actor, DateTime.UtcNow);
        Audit("release-draft", entry, result.Release?.Id ?? request.Concept, detail: target.Id, outcome: result.Success ? "ok" : "failed");
        return result.Success
            ? StatusCode(StatusCodes.Status201Created, ReleaseDto.From(result.Release!))
            : BadRequest(new ApiErrorResponse { Error = result.Message });
    }

    [HttpPost("{id}")]
    public ActionResult<ReleaseDto> Decide(string id, [FromBody] ReleaseDecisionRequest request, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "release-decide", out var entry, out var error))
        {
            return error!;
        }

        if (Releases.Find(entry.Root, id) is not { } release || !MaySee(entry, release))
        {
            return NotFound(new ApiErrorResponse { Error = "Release not found", Id = id });
        }

        var action = request.Action?.Trim().ToLowerInvariant();
        if (action is not ("approve" or "reject"))
        {
            return BadRequest(new ApiErrorResponse { Error = "action must be approve or reject" });
        }

        if (!_access.IsReleaseAuthority(User, entry) || (_auth.SignInRequired && release.By == Actor))
        {
            Audit("release-" + action, entry, id, outcome: "denied");
            return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
            {
                Error = release.By == Actor && _access.IsReleaseAuthority(User, entry)
                    ? "Another release authority decides on a release you drafted"
                    : "Only a release authority for this bundle decides on releases",
                Id = id,
            });
        }

        ReleaseResult result;
        if (action == "approve")
        {
            if (_access.Catalog.Find(release.Target) is not { } target || entry.Level is null || !(target.Level < entry.Level))
            {
                return BadRequest(new ApiErrorResponse { Error = $"The bundle '{release.Target}' isn't served here with a lower level any more.", Id = id });
            }

            result = Releases.Approve(entry.Root, target.Root, id, Actor, DateTime.UtcNow);
            if (result.Success)
            {
                _access.Catalog.Reload(target);
                _access.Catalog.Reload(entry);
            }
        }
        else
        {
            result = Releases.Reject(entry.Root, id, request.Reason ?? "", Actor, DateTime.UtcNow);
        }

        Audit("release-" + action, entry, id, detail: release.Target, outcome: result.Success ? "ok" : "failed");
        return result.Success
            ? Ok(ReleaseDto.From(result.Release!))
            : BadRequest(new ApiErrorResponse { Error = result.Message, Id = id });
    }

    private bool MaySee(BundleEntry entry, Release release) => release.By == Actor || _access.IsReleaseAuthority(User, entry);
}
