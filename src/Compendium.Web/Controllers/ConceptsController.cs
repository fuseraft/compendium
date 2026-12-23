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

    private readonly BundleAccess _access;
    private readonly AuditLog _audit;
    private readonly AuthSettings _auth;

    public ConceptsController(BundleAccess access, AuditLog audit, AuthSettings auth)
    {
        _access = access;
        _audit = audit;
        _auth = auth;
    }

    private string Actor => AuthClaims.Actor(User, ApiActor);

    [HttpGet]
    public ActionResult<IReadOnlyList<ConceptSummaryDto>> ListConcepts(
        [FromQuery] string? type = null,
        [FromQuery] string? tag = null,
        [FromQuery] string? status = null,
        [FromQuery] int? limit = null,
        [FromQuery] int? offset = null,
        [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "browse", out var entry, out var error))
        {
            return error!;
        }

        var loaded = _access.Catalog.Load(entry);

        var take = limit is null or < 1 ? DefaultListLimit : limit.Value;
        var skip = offset is null or < 0 ? 0 : offset.Value;

        var results = loaded.Concepts.Values
            .Where(c => type is null || string.Equals(c.Type, type, StringComparison.OrdinalIgnoreCase))
            .Where(c => status is null || string.Equals(c.Status, status, StringComparison.OrdinalIgnoreCase))
            .Where(c => tag is null || ConceptApiMapper.ReadTags(c.Frontmatter)
                .Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c => c.Id, StringComparer.Ordinal)
            .Skip(skip)
            .Take(take)
            .Select(ConceptApiMapper.ToSummary)
            .ToList();

        Audit("browse", entry, detail: string.Join(" ", new[] { type, tag, status }.Where(v => v is not null)));
        return Ok(results);
    }

    [HttpGet("search")]
    public ActionResult<SearchResponseDto> SearchConcepts(
        [FromQuery(Name = "q")] string? q = null,
        [FromQuery] string? type = null,
        [FromQuery] string? tag = null,
        [FromQuery] int? limit = null,
        [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "search", out var entry, out var error))
        {
            return error!;
        }

        var loaded = _access.Catalog.Load(entry);

        if (string.IsNullOrWhiteSpace(q))
        {
            return BadRequest(new ApiErrorResponse
            {
                Error = "Missing required field: q",
            });
        }

        var take = limit is null or < 1 ? DefaultSearchLimit : limit.Value;
        var query = q.Trim();

        var matches = loaded.Concepts.Values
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

        Audit("search", entry, detail: query);
        return Ok(new SearchResponseDto
        {
            Query = query,
            Count = matches.Count,
            Results = matches,
        });
    }

    // Catch-all so multi-segment ids like systems/order-management bind.
    [HttpGet("{*id}")]
    public ActionResult<ConceptDetailDto> GetConcept([FromRoute] string id, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "view", out var entry, out var error))
        {
            return error!;
        }

        var loaded = _access.Catalog.Load(entry);

        var conceptId = NormalizeId(id);
        if (string.IsNullOrWhiteSpace(conceptId))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: id" });
        }

        if (!loaded.Concepts.TryGetValue(conceptId, out var concept))
        {
            Audit("view", entry, conceptId, outcome: "not-found");
            return NotFound(new ApiErrorResponse
            {
                Error = "Concept not found",
                Id = conceptId,
            });
        }

        Audit("view", entry, conceptId);
        return Ok(ConceptApiMapper.ToDetail(loaded, concept));
    }

    [HttpPost]
    public ActionResult<CreateConceptResponse> CreateConcept(
        [FromBody] CreateConceptRequest? request,
        [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "create", out var entry, out var error))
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
        if (!string.Equals(status, "draft", StringComparison.OrdinalIgnoreCase))
        {
            // With sign-in on, nobody's work is reviewed by themselves; without it, setting a status still takes a reviewer.
            if (_auth.SignInRequired || !(_access.RoleIn(User, entry) >= BundleRole.Reviewer))
            {
                Audit("create", entry, title, detail: $"status {status}", outcome: "denied");
                return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
                {
                    Error = "New concepts start as drafts",
                    Details = "Create it as a draft; another reviewer approves it in the Review page",
                });
            }
        }

        var result = ConceptWriter.Create(
            entry.Root,
            type,
            title,
            description,
            body,
            request.Tags,
            Actor,
            DateTime.UtcNow,
            status: status,
            dedupeOnCollision: false,
            addAgentAuthoredTag: false);

        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        _access.Catalog.Reload(entry);
        Audit("create", entry, result.ConceptId);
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
        [FromBody] UpdateBodyRequest? request,
        [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "update", out var entry, out var error))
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

        var result = ConceptWriter.UpdateBody(entry.Root, id, request.Body, Actor, DateTime.UtcNow);
        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        _access.Catalog.Reload(entry);
        Audit("update", entry, id);
        return Ok(new MessageResponse { Message = "Concept body updated successfully" });
    }

    [HttpPost("{*path}")]
    public ActionResult<MessageResponse> PostConceptAction(
        [FromRoute] string path,
        [FromBody] object? body,
        [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "update", out var entry, out var error))
        {
            return error!;
        }

        if (TryStripSuffix(path, "/links", out var linkFromId))
        {
            var request = DeserializeBody<AddLinkRequest>(body);
            return AddLink(entry, linkFromId, request);
        }

        if (TryStripSuffix(path, "/flag", out var flagId))
        {
            var request = DeserializeBody<FlagRequest>(body);
            return FlagForReview(entry, flagId, request);
        }

        return NotFound(new ApiErrorResponse
        {
            Error = "Not found",
            Details = "Supported sub-resources are /links and /flag",
        });
    }

    private ActionResult<MessageResponse> AddLink(BundleEntry entry, string id, AddLinkRequest? request)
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
            entry.Root,
            id,
            request.ToId.Trim(),
            request.LinkText.Trim(),
            request.Section.Trim(),
            Actor,
            DateTime.UtcNow);

        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        _access.Catalog.Reload(entry);
        Audit("link", entry, id, detail: request.ToId.Trim());
        return Ok(new MessageResponse { Message = "Link added successfully" });
    }

    private ActionResult<MessageResponse> FlagForReview(BundleEntry entry, string id, FlagRequest? request)
    {
        if (request is null || string.IsNullOrWhiteSpace(request.Reason))
        {
            return BadRequest(new ApiErrorResponse { Error = "Missing required field: reason" });
        }

        var result = ConceptWriter.FlagForReview(
            entry.Root,
            id,
            request.Reason.Trim(),
            Actor,
            DateTime.UtcNow);

        if (!result.Success)
        {
            return MapWriteFailure(result);
        }

        Audit("flag", entry, id, detail: request.Reason.Trim());
        return Ok(new MessageResponse { Message = "Concept flagged for review" });
    }

    // Without a bundle id the API uses the caller's only bundle. A bundle they can't read is reported
    // exactly like one that doesn't exist, so the API can't be used to find out which bundles exist.
    private bool TryGetBundle(string? bundleId, BundleRole required, string action, out BundleEntry entry, out ActionResult? error)
    {
        entry = null!;
        error = null;

        if (string.IsNullOrWhiteSpace(bundleId))
        {
            var available = _access.Available(User);
            if (available.Count == 1)
            {
                entry = available[0];
            }
            else
            {
                error = BadRequest(available.Count == 0
                    ? new ApiErrorResponse
                    {
                        Error = "No bundle loaded",
                        Details = "Load a bundle before calling the concepts API",
                    }
                    : new ApiErrorResponse
                    {
                        Error = "Missing required field: bundle",
                        Details = "This server has more than one bundle; GET /api/bundles lists them",
                    });
                return false;
            }
        }
        else if (_access.Find(User, bundleId.Trim()) is { } found)
        {
            entry = found;
        }
        else
        {
            Audit(action, null, bundleId.Trim(), outcome: "not-found");
            error = NotFound(new ApiErrorResponse { Error = "Bundle not found", Id = bundleId.Trim() });
            return false;
        }

        // They can read this bundle, so saying which role is missing gives nothing away.
        if (!(_access.RoleIn(User, entry) >= required))
        {
            Audit(action, entry, outcome: "denied");
            error = StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
            {
                Error = $"You need the {required} role in this bundle",
                Id = entry.Id,
            });
            return false;
        }

        return true;
    }

    private void Audit(string action, BundleEntry? entry, string? target = null, string? detail = null, string outcome = "ok") =>
        _audit.Write(new AuditEvent
        {
            At = DateTimeOffset.UtcNow,
            Actor = _auth.SignInRequired ? AuthClaims.Who(User) : "local",
            Action = action,
            Outcome = outcome,
            Bundle = entry?.Id,
            Target = target,
            Detail = string.IsNullOrEmpty(detail) ? null : detail,
            Ip = HttpContext.Connection.RemoteIpAddress?.ToString(),
        });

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
