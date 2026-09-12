using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class ConceptsController : ControllerBase
{
    private const string ApiActor = "process:compendium-api/0.1";
    private const int DefaultListLimit = 100;
    private const int DefaultSearchLimit = 10;

    private readonly BundleService _bundleService;

    public ConceptsController(BundleService bundleService)
    {
        _bundleService = bundleService;
    }

    [HttpGet]
    public ActionResult<IReadOnlyList<ConceptSummaryDto>> ListConcepts(
        [FromQuery] string? type = null,
        [FromQuery] string? tag = null,
        [FromQuery] string? status = null,
        [FromQuery] int? limit = null,
        [FromQuery] int? offset = null)
    {
        if (!TryGetBundle(out var bundle, out var error))
        {
            return error!;
        }

        var take = limit is null or < 1 ? DefaultListLimit : limit.Value;
        var skip = offset is null or < 0 ? 0 : offset.Value;

        var results = bundle.Concepts.Values
            .Where(c => type is null || string.Equals(c.Type, type, StringComparison.OrdinalIgnoreCase))
            .Where(c => status is null || string.Equals(c.Status, status, StringComparison.OrdinalIgnoreCase))
            .Where(c => tag is null || ConceptApiMapper.ReadTags(c.Frontmatter)
                .Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Skip(skip)
            .Take(take)
            .Select(ConceptApiMapper.ToSummary)
            .ToList();

        return Ok(results);
    }

    [HttpGet("search")]
    public ActionResult<SearchResponseDto> SearchConcepts(
        [FromQuery(Name = "q")] string? q = null,
        [FromQuery] string? type = null,
        [FromQuery] string? tag = null,
        [FromQuery] int? limit = null)
    {
        if (!TryGetBundle(out var bundle, out var error))
        {
            return error!;
        }

        if (string.IsNullOrWhiteSpace(q))
        {
            return BadRequest(new ApiErrorResponse
            {
                Error = "Missing required field: q",
            });
        }

        var take = limit is null or < 1 ? DefaultSearchLimit : limit.Value;
        var query = q.Trim();

        var matches = bundle.Concepts.Values
            .Where(c =>
                c.Body.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                c.Description.Contains(query, StringComparison.OrdinalIgnoreCase))
            .Where(c => type is null || string.Equals(c.Type, type, StringComparison.OrdinalIgnoreCase))
            .Where(c => tag is null || ConceptApiMapper.ReadTags(c.Frontmatter)
                .Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Take(take)
            .Select(c => ConceptApiMapper.ToSearchResult(c, query))
            .ToList();

        return Ok(new SearchResponseDto
        {
            Query = query,
            Count = matches.Count,
            Results = matches,
        });
    }

    // Catch-all so multi-segment ids like systems/order-management bind.
    [HttpGet("{*id}")]
    public ActionResult<ConceptDetailDto> GetConcept([FromRoute] string id)
    {
        if (!TryGetBundle(out var bundle, out var error))
        {
            return error!;
        }

        var conceptId = NormalizeId(id);
        if (string.IsNullOrWhiteSpace(conceptId))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: id" });
        }

        if (!bundle.Concepts.TryGetValue(conceptId, out var concept))
        {
            return NotFound(new ApiErrorResponse
            {
                Error = "Concept not found",
                Id = conceptId,
            });
        }

        return Ok(ConceptApiMapper.ToDetail(bundle, concept));
    }

    [HttpPost]
    public ActionResult<CreateConceptResponse> CreateConcept([FromBody] CreateConceptRequest? request)
    {
        if (!TryGetBundle(out var bundle, out var error))
        {
            return error!;
        }

        if (request is null)
        {
            return BadRequest(new ApiErrorResponse { Error = "Request body is required" });
        }

        if (string.IsNullOrWhiteSpace(request.Type))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: type" });
        }

        if (string.IsNullOrWhiteSpace(request.Title))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: title" });
        }

        if (string.IsNullOrWhiteSpace(request.Body))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: body" });
        }

        var type = request.Type.Trim();
        var title = request.Title.Trim();
        var body = request.Body;
        var description = ConceptApiMapper.AutoGenerateDescription(request.Description, title, body);
        var status = string.IsNullOrWhiteSpace(request.Status) ? "draft" : request.Status.Trim();

        var result = ConceptWriter.Create(
            bundle.RootPath,
            type,
            title,
            description,
            body,
            request.Tags,
            ApiActor,
            DateTime.UtcNow,
            status: status,
            dedupeOnCollision: false,
            addAgentAuthoredTag: false);

        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        _bundleService.ReloadBundle();
        return StatusCode(StatusCodes.Status201Created, new CreateConceptResponse
        {
            Id = result.ConceptId!,
            Message = "Concept created successfully",
        });
    }

    // Catch-all must be the final path segment, so /body is included in {path}
    // and stripped here (e.g. systems/order-management/body).
    [HttpPut("{*path}")]
    public ActionResult<MessageResponse> UpdateConceptBody(
        [FromRoute] string path,
        [FromBody] UpdateBodyRequest? request)
    {
        if (!TryGetBundle(out var bundle, out var error))
        {
            return error!;
        }

        if (!TryStripSuffix(path, "/body", out var id))
        {
            return NotFound(new ApiErrorResponse
            {
                Error = "Not found",
                Details = "Update body requests must target /api/concepts/{id}/body",
            });
        }

        if (request is null || request.Body is null)
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: body" });
        }

        var result = ConceptWriter.UpdateBody(bundle.RootPath, id, request.Body, ApiActor, DateTime.UtcNow);
        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        _bundleService.ReloadBundle();
        return Ok(new MessageResponse { Message = "Concept body updated successfully" });
    }

    [HttpPost("{*path}")]
    public ActionResult<MessageResponse> PostConceptAction(
        [FromRoute] string path,
        [FromBody] object? body)
    {
        if (!TryGetBundle(out var bundle, out var error))
        {
            return error!;
        }

        if (TryStripSuffix(path, "/links", out var linkFromId))
        {
            var request = DeserializeBody<AddLinkRequest>(body);
            return AddLink(bundle, linkFromId, request);
        }

        if (TryStripSuffix(path, "/flag", out var flagId))
        {
            var request = DeserializeBody<FlagRequest>(body);
            return FlagForReview(bundle, flagId, request);
        }

        return NotFound(new ApiErrorResponse
        {
            Error = "Not found",
            Details = "Supported sub-resources are /links and /flag",
        });
    }

    private ActionResult<MessageResponse> AddLink(Bundle bundle, string id, AddLinkRequest? request)
    {
        if (request is null)
        {
            return BadRequest(new ApiErrorResponse { Error = "Request body is required" });
        }

        if (string.IsNullOrWhiteSpace(request.ToId))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: toId" });
        }

        if (string.IsNullOrWhiteSpace(request.LinkText))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: linkText" });
        }

        if (string.IsNullOrWhiteSpace(request.Section))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: section" });
        }

        var result = ConceptWriter.AddLink(
            bundle.RootPath,
            id,
            request.ToId.Trim(),
            request.LinkText.Trim(),
            request.Section.Trim(),
            ApiActor,
            DateTime.UtcNow);

        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        _bundleService.ReloadBundle();
        return Ok(new MessageResponse { Message = "Link added successfully" });
    }

    private ActionResult<MessageResponse> FlagForReview(Bundle bundle, string id, FlagRequest? request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Reason))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: reason" });
        }

        var result = ConceptWriter.FlagForReview(
            bundle.RootPath,
            id,
            request.Reason.Trim(),
            ApiActor,
            DateTime.UtcNow);

        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        return Ok(new MessageResponse { Message = "Concept flagged for review" });
    }

    private bool TryGetBundle(out Bundle bundle, out ActionResult? error)
    {
        bundle = null!;
        error = null;

        if (_bundleService.CurrentBundle is null)
        {
            error = BadRequest(new ApiErrorResponse
            {
                Error = "No bundle loaded",
                Details = "Load a bundle before calling the concepts API",
            });
            return false;
        }

        bundle = _bundleService.CurrentBundle;
        return true;
    }

    private ActionResult MapWriteFailure(WriteResult result)
    {
        var message = result.Message ?? "Write failed";
        var id = result.ConceptId;

        if (string.Equals(message, "Concept already exists", StringComparison.OrdinalIgnoreCase))
        {
            return Conflict(new ApiErrorResponse
            {
                Error = "Concept already exists",
                Id = id,
            });
        }

        if (message.StartsWith("No concept with id", StringComparison.OrdinalIgnoreCase))
        {
            return NotFound(new ApiErrorResponse
            {
                Error = "Concept not found",
                Id = id ?? ExtractQuotedId(message),
            });
        }

        return BadRequest(new ApiErrorResponse
        {
            Error = message,
            Id = id,
            Details = id is null ? null : $"Concept id: {id}",
        });
    }

    private static T? DeserializeBody<T>(object? body)
    {
        if (body is null)
        {
            return default;
        }

        if (body is T typed)
        {
            return typed;
        }

        // ASP.NET model binding for object yields JsonElement under System.Text.Json.
        if (body is System.Text.Json.JsonElement element)
        {
            return System.Text.Json.JsonSerializer.Deserialize<T>(
                element.GetRawText(),
                new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }

        var json = System.Text.Json.JsonSerializer.Serialize(body);
        return System.Text.Json.JsonSerializer.Deserialize<T>(
            json,
            new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
    }

    private static bool TryStripSuffix(string path, string suffix, out string id)
    {
        var normalized = NormalizeId(path);
        if (normalized.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            id = normalized[..^suffix.Length].TrimEnd('/');
            return id.Length > 0;
        }

        id = "";
        return false;
    }

    private static string NormalizeId(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return "";
        }

        return id.Replace('\\', '/').Trim().Trim('/');
    }

    private static string? ExtractQuotedId(string message)
    {
        var start = message.IndexOf('\'');
        var end = message.LastIndexOf('\'');
        if (start >= 0 && end > start)
        {
            return message[(start + 1)..end];
        }

        return null;
    }
}
