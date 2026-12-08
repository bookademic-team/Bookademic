using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.OfficeHours.Controllers;

/// <summary>
/// OpenAPI tag M4. POST /appointments, GET /appointments/my – US-18 Emir (STUDENT; IUnitOfWork + IBookingEngine);
/// GET /appointments/incoming – US-19 Emir.
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/appointments")]
public class AppointmentsController : ControllerBase
{
}
