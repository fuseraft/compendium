using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>What every bundle API shares: finding the caller's bundle, checking their role and auditing.</summary>
public abstract class BundleApiController(BundleAccess access, AuditLog audit, AuthSettings auth) : ControllerBase
{
    private const string ApiActor = "process:compendium-api/0.1";

    protected readonly BundleAccess _access = access;
    private readonly AuditLog _audit = audit;
    protected readonly AuthSettings _auth = auth;

    protected string Actor => AuthClaims.Actor(User, ApiActor);

    // Without a bundle id the API uses the caller's only bundle. A bundle they can't read is reported
    // exactly like one that doesn't exist, so the API can't be used to find out which bundles exist.
    protected bool TryGetBundle(string? bundleId, BundleRole required, string action, out BundleEntry entry, out ActionResult? error)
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

    protected void Audit(string action, BundleEntry? entry, string? target = null, string? detail = null, string outcome = "ok") =>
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

    protected ActionResult MapWriteFailure(WriteResult result)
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

    protected static string NormalizeId(string? id)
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
