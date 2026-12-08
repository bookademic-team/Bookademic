using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.OfficeHours.Controllers;

/// <summary>
/// OpenAPI tag M4. GET, POST /office-hours, GET /{id}/slots – US-17 Emir (POST: Policies.StaffOnly);
/// POST /{id}/cancellations – US-20 Mirac (Policies.SecretaryOrAdmin or the host).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/office-hours")]
public partial class OfficeHoursController : ControllerBase  // partial: Mirac writes in OfficeHoursController.Cancellations.cs
{
}
