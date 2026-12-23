using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>A bundle's git history: who changed what and when, earlier versions, and restoring one.</summary>
[ApiController]
[Route("api/[controller]")]
public class HistoryController(BundleAccess access, AuditLog audit, AuthSettings auth) : BundleApiController(access, audit, auth)
{
    /// <summary>The bundle's recent changes and the concepts deleted from it.</summary>
    [HttpGet]
    public ActionResult<BundleHistoryDto> GetBundleHistory([FromQuery] string? bundle = null, [FromQuery] int limit = 50)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "history", out var entry, out var error))
        {
            return error!;
        }

        if (BundleHistory.Problem(entry.Root) is { } problem)
        {
            return Unavailable(problem);
        }

        Audit("history", entry);
        return Ok(new BundleHistoryDto
        {
            Changes = [.. BundleHistory.Recent(entry.Root, Math.Clamp(limit, 1, 500)).Select(HistoryApiMapper.ToDto)],
            Deleted = [.. BundleHistory.Deleted(entry.Root).Select(HistoryApiMapper.ToDto)],
        });
    }

    /// <summary>A concept's changes, or with <paramref name="version"/> its text then and how it differs now.</summary>
    [HttpGet("{*id}")]
    public ActionResult GetConceptHistory([FromRoute] string id, [FromQuery] string? version = null, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "history", out var entry, out var error))
        {
            return error!;
        }

        var conceptId = NormalizeId(id);
        if (BundleHistory.Problem(entry.Root) is { } problem)
        {
            return Unavailable(problem);
        }

        if (version is null)
        {
            Audit("history", entry, conceptId);
            return Ok(BundleHistory.Log(entry.Root, conceptId).Select(HistoryApiMapper.ToDto).ToList());
        }

        if (!BundleHistory.IsVersion(version) || BundleHistory.Read(entry.Root, conceptId, version) is not { } text)
        {
            Audit("view-version", entry, conceptId, detail: version, outcome: "not-found");
            return NotFound(new ApiErrorResponse { Error = "Version not found", Id = conceptId, Details = version });
        }

        Audit("view-version", entry, conceptId, detail: version);
        return Ok(new ConceptVersionDto
        {
            Id = conceptId,
            Version = version,
            Text = text,
            Changes = [.. BundleHistory.Changes(entry.Root, conceptId, version).Select(HistoryApiMapper.ToDto)],
            ComparedWithNow = [.. BundleHistory.Compare(entry.Root, conceptId, version).Select(HistoryApiMapper.ToDto)],
        });
    }

    /// <summary>Restores a concept to an earlier version as a new draft. The history in between stays.</summary>
    [HttpPost("{*id}")]
    public ActionResult<MessageResponse> Restore([FromRoute] string id, [FromBody] RestoreRequest? request, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "restore", out var entry, out var error))
        {
            return error!;
        }

        if (string.IsNullOrWhiteSpace(request?.Version))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: version" });
        }

        var conceptId = NormalizeId(id);
        var result = ConceptWriter.Restore(entry.Root, conceptId, request.Version.Trim(), Actor, DateTime.UtcNow);
        Audit("restore", entry, conceptId, detail: request.Version.Trim(), outcome: result.Success ? "ok" : "failed");
        if (!result.Success)
        {
            return result.Message.Contains("has no version", StringComparison.Ordinal)
                ? NotFound(new ApiErrorResponse { Error = "Version not found", Id = conceptId, Details = request.Version.Trim() })
                : MapWriteFailure(result);
        }

        _access.Catalog.Reload(entry);
        return Ok(new MessageResponse { Message = result.Message });
    }

    private ObjectResult Unavailable(string problem) =>
        StatusCode(StatusCodes.Status409Conflict, new ApiErrorResponse { Error = "History isn't available", Details = problem });
}
