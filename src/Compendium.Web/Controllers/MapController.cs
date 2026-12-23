using Compendium.Okf;
using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>The bundle's systems and how data moves between them, as its Integration and Data Map concepts describe.</summary>
[ApiController]
[Route("api/[controller]")]
public class MapController(BundleAccess access, AuditLog audit, AuthSettings auth) : BundleApiController(access, audit, auth)
{
    [HttpGet]
    public ActionResult<MapDto> Get([FromQuery] string? bundle = null, [FromQuery] string? filter = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "map", out var entry, out var error))
        {
            return error!;
        }

        var map = IntegrationMap.Build(_access.Catalog.Load(entry), DateTimeOffset.UtcNow).Around(filter ?? "");
        Audit("map", entry, detail: filter);
        return Ok(new MapDto
        {
            Nodes = [.. map.Nodes.Values.OrderBy(n => n.Label, StringComparer.OrdinalIgnoreCase).Select(n => new MapNodeDto { Key = n.Key, Label = n.Label, Concept = n.ConceptId })],
            Edges = [.. map.Edges.Select(MapEdgeDto.Of)],
        });
    }

    [HttpGet("path")]
    public ActionResult<MapPathsDto> Path([FromQuery] string from, [FromQuery] string to, [FromQuery] string? bundle = null)
    {
        if (!TryGetBundle(bundle, BundleRole.Reader, "map-path", out var entry, out var error))
        {
            return error!;
        }

        var map = IntegrationMap.Build(_access.Catalog.Load(entry), DateTimeOffset.UtcNow);
        if (!map.Nodes.ContainsKey(from) || !map.Nodes.ContainsKey(to))
        {
            return NotFound(new ApiErrorResponse { Error = "Both from and to must be systems on the map", Details = "GET /api/map lists their keys" });
        }

        Audit("map-path", entry, from, detail: to);
        return Ok(new MapPathsDto { From = from, To = to, Paths = [.. map.Paths(from, to).Select(p => (IReadOnlyList<MapEdgeDto>)[.. p.Select(MapEdgeDto.Of)])] });
    }
}
