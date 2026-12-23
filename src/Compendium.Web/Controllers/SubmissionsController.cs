using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>
/// Submissions: contributors offer knowledge, and reviewers decide on each item. A contributor sees their own,
/// a reviewer sees all, and with sign-in on nobody decides on their own submission.
/// </summary>
[ApiController]
[Route("api/[controller]")]
public class SubmissionsController(BundleAccess access, AuditLog audit, AuthSettings auth) : BundleApiController(access, audit, auth)
{
    [HttpGet]
    public ActionResult<IReadOnlyList<SubmissionDto>> List([FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "submissions", out var entry, out var error))
        {
            return error!;
        }

        var reviewer = _access.RoleIn(User, entry) >= BundleRole.Reviewer;
        Audit("submissions", entry);
        return Ok(Submissions.All(entry.Root).Where(s => reviewer || s.By == Actor).Select(SubmissionApiMapper.ToDto).ToList());
    }

    [HttpGet("{id}")]
    public ActionResult<SubmissionDto> Get(string id, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "submission", out var entry, out var error))
        {
            return error!;
        }

        // Someone else's submission looks like one that doesn't exist.
        if (Submissions.Find(entry.Root, id) is not { } submission || !MaySee(entry, submission))
        {
            Audit("submission", entry, id, outcome: "not-found");
            return NotFound(new ApiErrorResponse { Error = "Submission not found", Id = id });
        }

        Audit("submission", entry, id);
        return Ok(SubmissionApiMapper.ToDto(submission));
    }

    [HttpPost]
    public ActionResult<SubmissionDto> Submit([FromBody] NewSubmissionRequest request, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "submit", out var entry, out var error))
        {
            return error!;
        }

        List<NewItem> items;
        string? title = request.Title;
        if (request.Form is { } formId)
        {
            if (BundleForm.Load(entry.Root).FirstOrDefault(f => f.Id == formId) is not { } form)
            {
                return NotFound(new ApiErrorResponse { Error = "Form not found", Id = formId });
            }

            var answers = request.Fields ?? new Dictionary<string, string>();
            if (form.Check(answers) is { } problem)
            {
                return BadRequest(new ApiErrorResponse { Error = problem });
            }

            var item = form.ToItem(answers);
            items = [item];
            title ??= $"{form.Title}: {item.Title}";
        }
        else
        {
            items = [.. (request.Items ?? []).Select(i => new NewItem(i.Title ?? "", i.Content ?? ""))];
        }

        var result = Submissions.Submit(entry.Root, title ?? "", request.Note, items, request.Form, Actor, DateTime.UtcNow);
        Audit("submit", entry, result.Submission?.Id, outcome: result.Success ? "ok" : "failed");
        return result.Success
            ? StatusCode(StatusCodes.Status201Created, SubmissionApiMapper.ToDto(result.Submission!))
            : BadRequest(new ApiErrorResponse { Error = result.Message });
    }

    [HttpPost("{id}")]
    public ActionResult<SubmissionDto> Act(string id, [FromBody] SubmissionActionRequest request, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Contributor, "submission", out var entry, out var error))
        {
            return error!;
        }

        if (Submissions.Find(entry.Root, id) is not { } submission || !MaySee(entry, submission))
        {
            return NotFound(new ApiErrorResponse { Error = "Submission not found", Id = id });
        }

        var action = request.Action?.Trim().ToLowerInvariant();
        SubmissionResult result;
        switch (action)
        {
            case "decide":
                if (_access.RoleIn(User, entry) < BundleRole.Reviewer || (_auth.SignInRequired && submission.By == Actor))
                {
                    Audit("decide", entry, id, detail: request.Item, outcome: "denied");
                    return StatusCode(StatusCodes.Status403Forbidden, new ApiErrorResponse
                    {
                        Error = submission.By == Actor ? "Another reviewer decides on your own submission" : "You need the Reviewer role in this bundle",
                        Id = id,
                    });
                }

                if (SubmissionApiMapper.ParseOutcome(request.Outcome) is not { } outcome)
                {
                    return BadRequest(new ApiErrorResponse { Error = "outcome must be new-concept, update-concept, link, record, rejected or changes-requested" });
                }

                result = Submissions.Decide(entry.Root, id, request.Item ?? "", new DecisionRequest(outcome, request.Reason)
                {
                    Type = request.Type,
                    Title = request.Title,
                    Description = request.Description,
                    Body = request.Body,
                    Concept = request.Concept,
                    LinkTo = request.LinkTo,
                    LinkText = request.LinkText,
                    Section = request.Section,
                }, Actor, DateTime.UtcNow);
                if (result.Success)
                {
                    _access.Catalog.Reload(entry);
                }

                break;
            case "revise":
                result = Submissions.Revise(entry.Root, id, request.Item ?? "", request.Title ?? "", request.Text ?? "", Actor, DateTime.UtcNow);
                break;
            case "withdraw":
                result = Submissions.Withdraw(entry.Root, id, Actor, DateTime.UtcNow);
                break;
            case "message":
                result = Submissions.Message(entry.Root, id, request.Text ?? "", Actor, DateTime.UtcNow);
                break;
            default:
                return BadRequest(new ApiErrorResponse { Error = "action must be decide, revise, withdraw or message" });
        }

        Audit(action, entry, id, detail: request.Item, outcome: result.Success ? "ok" : "failed");
        return result.Success
            ? Ok(SubmissionApiMapper.ToDto(result.Submission!))
            : BadRequest(new ApiErrorResponse { Error = result.Message, Id = id });
    }

    private bool MaySee(BundleEntry entry, Submission submission) =>
        submission.By == Actor || _access.RoleIn(User, entry) >= BundleRole.Reviewer;
}
