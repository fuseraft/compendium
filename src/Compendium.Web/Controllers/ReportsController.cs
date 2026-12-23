using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

/// <summary>A bundle's usage and content health, for its curators. Counts only: nothing says who did what.</summary>
[ApiController]
[Route("api/[controller]")]
public class ReportsController(BundleAccess access, AuditLog audit, AuthSettings auth, UsageStore usage, BookmarkStore bookmarks)
    : BundleApiController(access, audit, auth)
{
    [HttpGet]
    public ActionResult<ContentReportDto> Get([FromQuery] string? bundle = null, [FromQuery] int months = 1)
    {
        if (!TryGetBundle(bundle, BundleRole.Curator, "report", out var entry, out var error))
        {
            return error!;
        }

        var report = ContentReport.Build(entry, _access.Catalog.Load(entry), usage, bookmarks, months, DateTime.UtcNow);
        Audit("report", entry, detail: $"{report.From:yyyy-MM} to {report.To:yyyy-MM}");
        return Ok(ContentReportDto.Of(report));
    }
}
