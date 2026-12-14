using Bookademic.Identity.Contracts;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Identity.Controllers;

/// <summary>
/// OpenAPI tag M1. GET /notifications – US-04 Mehmet.
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/notifications")]
public class NotificationsController(NotificationService notifications) : ControllerBase
{
    /// <summary>listMyNotifications: the caller's notifications only, newest first (FR-M1-08); every role; 401 without a token.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<NotificationDto>>> List([FromQuery] bool unreadOnly = false,
        CancellationToken ct = default) =>
        Ok(await notifications.ListAsync(User.GetUserId(), unreadOnly, ct));
}
