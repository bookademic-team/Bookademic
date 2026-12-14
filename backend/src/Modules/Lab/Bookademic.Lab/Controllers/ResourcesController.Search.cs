using Bookademic.Lab.Services;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

// Owner: Sıla. US-12 (#16): GET /resources?type&category&availableFrom&availableTo
// Same controller as ResourcesController.cs, split into its own file so two people never edit the same file.
public partial class ResourcesController
{
    /// <summary>
    /// listResources (US-12, FR-M3-03) – any signed-in user. Filters combine with AND; with both availableFrom and
    /// availableTo only resources free for the whole interval are returned. No match → 200 with an empty list.
    /// 400 VALIDATION_ERROR (unknown type, only one end of the interval), 400 INVALID_INTERVAL (to not after from), 401.
    /// The service comes as an action parameter (backend/README.md: the other file owns the constructor).
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ResourceDto>>> List([FromQuery] ResourceSearchFilter filter,
        [FromServices] ResourceSearchService search, CancellationToken ct) =>
        Ok(await search.SearchAsync(filter, ct));
}
