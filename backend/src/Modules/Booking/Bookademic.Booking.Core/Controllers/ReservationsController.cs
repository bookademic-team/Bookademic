using Bookademic.SharedKernel;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Booking.Core.Controllers;

/// <summary>
/// OpenAPI tag M2. POST, GET /reservations, GET /{id}, POST /{id}/approve, /{id}/reject, GET /{id}/history – US-06/US-08 Mürsel;
/// POST /{id}/cancel – US-09 Sıla (owner only, else 403).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/reservations")]
public partial class ReservationsController : ControllerBase  // partial: Sıla writes in ReservationsController.Cancel.cs
{
}
