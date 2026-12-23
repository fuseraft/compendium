using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>Your bookmark folders in a bundle, and the ones colleagues share with you there.</summary>
[ApiController]
[Route("api/[controller]")]
public class BookmarksController(BundleAccess access, AuditLog audit, AuthSettings auth, BookmarkStore store) : BundleApiController(access, audit, auth)
{
    [HttpGet]
    public ActionResult<BookmarksDto> Get([FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "bookmarks", out var entry, out var error))
        {
            return error!;
        }

        var concepts = _access.Catalog.Load(entry).Concepts;
        return Ok(new BookmarksDto
        {
            Folders = [.. store.Folders(entry, Actor).Select(f => ToDto(f, concepts))],
            Shared = [.. store.SharedWith(entry, Actor).Select(f => ToDto(f, concepts))],
        });
    }

    [HttpPost]
    public ActionResult<BookmarksDto> Act([FromBody] BookmarkRequest request, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "bookmark", out var entry, out var error))
        {
            return error!;
        }

        var action = request.Action?.Trim().ToLowerInvariant();
        var folder = request.Folder?.Trim() ?? BookmarkStore.DefaultFolder;
        string? problem;
        switch (action)
        {
            case "toggle":
                var concept = NormalizeId(request.Concept);
                if (!_access.Catalog.Load(entry).Concepts.ContainsKey(concept))
                {
                    return NotFound(new ApiErrorResponse { Error = "Concept not found", Id = concept });
                }

                problem = store.Toggle(entry, Actor, folder, concept, DateTime.UtcNow);
                break;
            case "create":
                problem = store.CreateFolder(entry, Actor, request.Name ?? "", out _);
                break;
            case "rename":
                problem = store.Rename(entry, Actor, folder, request.Name ?? "");
                break;
            case "delete":
                problem = store.DeleteFolder(entry, Actor, folder);
                break;
            case "share":
                if (!_auth.SignInRequired)
                {
                    return BadRequest(new ApiErrorResponse { Error = "Sharing needs sign-in, so the server knows who people are" });
                }

                var people = (request.People ?? []).Where(p => !string.IsNullOrWhiteSpace(p)).Select(AuthClaims.ActorFor).ToList();
                problem = store.Share(entry, Actor, folder, people);
                if (problem is null)
                {
                    Audit("bookmark-share", entry, folder, detail: string.Join(", ", people));
                }

                break;
            default:
                return BadRequest(new ApiErrorResponse { Error = "action must be toggle, create, rename, delete or share" });
        }

        return problem is null ? Get(entry.Id) : BadRequest(new ApiErrorResponse { Error = problem });
    }

    private static BookmarkFolderDto ToDto(BookmarkFolder folder, IReadOnlyDictionary<string, Concept> concepts) => new()
    {
        Id = folder.Id,
        Name = folder.Name,
        Owner = folder.Owner,
        SharedWith = folder.SharedWith,
        Items = [.. folder.Items.Select(i => new BookmarkItemDto { Concept = i.Concept, Title = concepts.GetValueOrDefault(i.Concept)?.Title, At = i.At })],
    };
}
