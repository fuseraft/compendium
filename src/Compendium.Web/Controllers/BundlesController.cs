using Compendium.Web.Models;
using Compendium.Web.Services;
using Microsoft.AspNetCore.Mvc;

namespace Compendium.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class BundlesController(BundleAccess access) : ControllerBase
{
    // Folder paths stay on the server: a caller only needs the id to pass as ?bundle=.
    [HttpGet]
    public ActionResult<IReadOnlyList<BundleDto>> ListBundles() =>
        Ok(access.Available(User)
            .Select(e => new BundleDto
            {
                Id = e.Id,
                Name = e.Name,
                Marking = e.Marking,
                ConceptCount = access.Catalog.Load(e).Concepts.Count,
            })
            .ToList());
}
