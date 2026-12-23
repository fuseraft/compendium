using System.Text.Json;
using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>Comments, suggested corrections and review requests. None of them change a concept by themselves.</summary>
[ApiController]
[Route("api/[controller]")]
public class CommentsController(BundleAccess access, AuditLog audit, AuthSettings auth) : BundleApiController(access, audit, auth)
{
    /// <summary>Every open thread in the bundle, oldest first.</summary>
    [HttpGet]
    public ActionResult<IReadOnlyList<CommentThreadDto>> OpenThreads([FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "comments", out var entry, out var error))
        {
            return error!;
        }

        Audit("comments", entry);
        return Ok(ConceptComments.Open(entry.Root).Select(CommentApiMapper.ToDto).ToList());
    }

    /// <summary>A concept's threads, open and closed, oldest first.</summary>
    [HttpGet("{*id}")]
    public ActionResult<IReadOnlyList<CommentThreadDto>> ConceptThreads([FromRoute] string id, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "comments", out var entry, out var error))
        {
            return error!;
        }

        var conceptId = NormalizeId(id);
        Audit("comments", entry, conceptId);
        return Ok(ConceptComments.For(entry.Root, conceptId).Select(CommentApiMapper.ToDto).ToList());
    }

    /// <summary>
    /// Without <paramref name="thread"/>, starts a thread on the concept: anyone who can read it may. With it, acts on
    /// that thread: anyone may reply, its author or a contributor may close it, and a contributor may accept a correction.
    /// </summary>
    [HttpPost("{*id}")]
    public ActionResult<CommentThreadDto> Post(
        [FromRoute] string id, [FromBody] System.Text.Json.JsonElement body, [FromQuery] string? thread = null, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "comment", out var entry, out var error))
        {
            return error!;
        }

        var conceptId = NormalizeId(id);
        var options = new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true };
        if (thread is null)
        {
            var request = body.Deserialize<NewCommentRequest>(options);
            if (CommentApiMapper.ParseKind(request?.Kind) is not { } kind)
            {
                return BadRequest(new ApiErrorResponse { Error = "kind must be comment, correction or review-request" });
            }

            var added = ConceptComments.Add(entry.Root, conceptId, kind, request?.Text ?? "", request?.Quote, request?.Suggestion, Actor, DateTime.UtcNow);
            return Respond(added, entry, conceptId, "comment", CommentApiMapper.KindName(kind), created: true);
        }

        var action = body.Deserialize<CommentActionRequest>(options);
        var existing = ConceptComments.For(entry.Root, conceptId).FirstOrDefault(t => t.Id == thread);
        if (existing is null)
        {
            return NotFound(new ApiErrorResponse { Error = "Comment not found", Id = thread });
        }

        var role = _access.RoleIn(User, entry);
        switch (action?.Action?.Trim().ToLowerInvariant())
        {
            case "reply":
                return Respond(ConceptComments.Reply(entry.Root, conceptId, thread, action.Text ?? "", Actor, DateTime.UtcNow), entry, conceptId, "comment-reply", thread);
            case "close" when role >= BundleRole.Contributor || existing.By == Actor:
                return Respond(ConceptComments.Close(entry.Root, conceptId, thread, action.Text, Actor, DateTime.UtcNow), entry, conceptId, "comment-close", thread);
            case "accept" when role >= BundleRole.Contributor:
                var accepted = ConceptComments.Accept(entry.Root, conceptId, thread, Actor, DateTime.UtcNow);
                if (accepted.Success)
                {
                    _access.Catalog.Reload(entry);
                }

                return Respond(accepted, entry, conceptId, "comment-accept", thread);
            case "close" or "accept":
                Audit("comment-" + action.Action!.Trim().ToLowerInvariant(), entry, conceptId, detail: thread, outcome: "denied");
                return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
                {
                    Error = action.Action.Trim().Equals("accept", StringComparison.OrdinalIgnoreCase)
                        ? "You need the Contributor role in this bundle"
                        : "Only the comment's author or a contributor can close it",
                    Id = thread,
                });
            default:
                return BadRequest(new ApiErrorResponse { Error = "action must be reply, close or accept" });
        }
    }

    private ActionResult<CommentThreadDto> Respond(CommentResult result, BundleEntry entry, string conceptId, string action, string detail, bool created = false)
    {
        Audit(action, entry, conceptId, detail: detail, outcome: result.Success ? "ok" : "failed");
        if (!result.Success)
        {
            return result.Message.StartsWith("No concept", StringComparison.Ordinal)
                ? NotFound(new ApiErrorResponse { Error = "Concept not found", Id = conceptId })
                : BadRequest(new ApiErrorResponse { Error = result.Message, Id = conceptId });
        }

        var dto = CommentApiMapper.ToDto(result.Thread!);
        return created ? StatusCode(StatusCodes.Status201Created, dto) : Ok(dto);
    }
}
