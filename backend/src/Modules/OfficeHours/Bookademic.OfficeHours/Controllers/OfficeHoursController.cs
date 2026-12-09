using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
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
public partial class OfficeHoursController(OfficeHourService service) : ControllerBase  // partial: Mirac writes in OfficeHoursController.Cancellations.cs
{
    /// <summary>US-17: define a weekly hour; the slots are generated. 201, 400, 403, 409 SCHEDULE_OVERLAP.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.StaffOnly)]
    public async Task<ActionResult<OfficeHourScheduleDto>> Create(NewOfficeHourSchedule request, CancellationToken ct)
    {
        var created = await service.CreateAsync(User.GetUserId(), User.GetRole(), request, ct);
        return Created($"/{ApiRoutes.Prefix}/office-hours/{created.Id}", created);
    }

    /// <summary>US-17, US-18: active schedules, filtered by hostId, type and deviceCategory.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<OfficeHourScheduleDto>>> List(
        [FromQuery] Guid? hostId, [FromQuery] ScheduleType? type, [FromQuery] string? deviceCategory, CancellationToken ct) =>
        Ok(await service.ListAsync(hostId, type, deviceCategory, ct));

    /// <summary>Slots of a schedule in [from, to), ordered by start time. 400 INVALID_INTERVAL, 404.</summary>
    [HttpGet("{scheduleId:guid}/slots")]
    public async Task<ActionResult<IReadOnlyList<SlotDto>>> Slots(
        Guid scheduleId, [FromQuery] DateTimeOffset from, [FromQuery] DateTimeOffset to,
        [FromQuery] bool onlyAvailable = true, CancellationToken ct = default) =>
        Ok(await service.ListSlotsAsync(scheduleId, from, to, onlyAvailable, ct));
}
