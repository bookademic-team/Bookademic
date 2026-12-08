using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

/// <summary>
/// OpenAPI tag M3. POST, GET /{id}, PUT /{id} – US-11 Melih ([Authorize(Policy = Policies.LabManagers)]);
/// GET /resources with filters – US-12 Sıla (availability via IBookingEngine.FindBusyResourcesAsync).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/resources")]
public partial class ResourcesController : ControllerBase  // partial: Sıla writes in ResourcesController.Search.cs
{
}
