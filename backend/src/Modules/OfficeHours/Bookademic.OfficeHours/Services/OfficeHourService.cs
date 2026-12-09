using System.Globalization;
using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Services;

/// <summary>US-17 (#21): define weekly office/support/training hours, generate their slots, list them.</summary>
public sealed class OfficeHourService(OfficeHoursDbContext db, IBookingEngine booking, TimeProvider clock)
{
    public async Task<OfficeHourScheduleDto> CreateAsync(Guid hostId, string? role, NewOfficeHourSchedule request,
        CancellationToken ct = default)
    {
        var type = request.Type!.Value;
        var day = request.DayOfWeek!.Value;
        var start = ParseTime(request.StartTime);
        var end = ParseTime(request.EndTime);

        EnsureRoleMayDefine(role, type);
        Validate(type, start, end, request.SlotMinutes!.Value, request.DeviceCategory);

        // "The same person's hours cannot overlap" – only active schedules of this host count.
        var sameDay = await db.Schedules
            .Where(s => s.HostId == hostId && s.Active && s.DayOfWeek == day)
            .ToListAsync(ct);
        if (sameDay.Any(s => s.OverlapsWith(day, start, end)))
            throw DomainException.Conflict(ErrorCodes.ScheduleOverlap,
                "This time range overlaps with one of your existing office hours.");

        var schedule = new OfficeHourSchedule(Guid.NewGuid(), hostId, type, day, start, end,
            (short)request.SlotMinutes.Value, request.Location.Trim(),
            type == ScheduleType.TRAINING ? request.DeviceCategory!.Trim() : null);

        db.Schedules.Add(schedule);
        db.Slots.AddRange(SlotGenerator.Generate(schedule, clock.GetUtcNow()));
        await db.SaveChangesAsync(ct);   // schedule + slots in one transaction
        return OfficeHourScheduleDto.From(schedule);
    }

    public async Task<IReadOnlyList<OfficeHourScheduleDto>> ListAsync(Guid? hostId, ScheduleType? type,
        string? deviceCategory, CancellationToken ct = default)
    {
        var query = db.Schedules.AsNoTracking().Where(s => s.Active);
        if (hostId is not null) query = query.Where(s => s.HostId == hostId);
        if (type is not null) query = query.Where(s => s.Type == type);
        if (!string.IsNullOrWhiteSpace(deviceCategory))
            query = query.Where(s => s.DeviceCategory != null &&
                                     s.DeviceCategory.ToLower() == deviceCategory.Trim().ToLower());

        var schedules = await query.ToListAsync(ct);
        return schedules
            .OrderBy(s => s.DayOfWeek).ThenBy(s => s.StartTime)
            .Select(OfficeHourScheduleDto.From)
            .ToList();
    }

    public async Task<IReadOnlyList<SlotDto>> ListSlotsAsync(Guid scheduleId, DateTimeOffset from, DateTimeOffset to,
        bool onlyAvailable, CancellationToken ct = default)
    {
        if (to <= from)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "'to' must be after 'from'.");
        if (!await db.Schedules.AnyAsync(s => s.Id == scheduleId, ct))
            throw DomainException.NotFound("Office hour schedule not found.");

        var fromUtc = from.ToUniversalTime();
        var toUtc = to.ToUniversalTime();
        var slots = await db.Slots.AsNoTracking()
            .Where(s => s.ScheduleId == scheduleId && s.StartsAt >= fromUtc && s.StartsAt < toUtc)
            .OrderBy(s => s.StartsAt)
            .ToListAsync(ct);
        if (slots.Count == 0) return [];

        var busy = await booking.FindBusyResourcesAsync(slots.Select(s => s.Id).ToList(),
            slots[0].StartsAt, slots.Max(s => s.EndsAt), ct);

        return slots
            .Select(s => new SlotDto(s.Id, s.ScheduleId, s.HostId, s.Type, s.StartsAt, s.EndsAt,
                Available: s.CancelledAt is null && !busy.Contains(s.Id)))
            .Where(s => !onlyAvailable || s.Available)
            .ToList();
    }

    /// <summary>INSTRUCTOR → only OFFICE_HOUR; RESEARCH_ASSISTANT → only SUPPORT and TRAINING; otherwise 403.</summary>
    public static void EnsureRoleMayDefine(string? role, ScheduleType type)
    {
        var allowed = role switch
        {
            Roles.Instructor => type == ScheduleType.OFFICE_HOUR,
            Roles.ResearchAssistant => type is ScheduleType.SUPPORT or ScheduleType.TRAINING,
            _ => false
        };
        if (!allowed)
            throw DomainException.Forbidden(role == Roles.Instructor
                ? "Instructors can define only OFFICE_HOUR schedules."
                : "Research assistants can define only SUPPORT and TRAINING schedules.");
    }

    public static void Validate(ScheduleType type, TimeOnly start, TimeOnly end, int slotMinutes, string? deviceCategory)
    {
        if (end <= start)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "The end time must be after the start time.");
        if (SlotGenerator.SlotsPerDay(start, end, slotMinutes) < 1)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "The time range is shorter than one slot.");
        if (type == ScheduleType.TRAINING && string.IsNullOrWhiteSpace(deviceCategory))
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "deviceCategory is required for TRAINING.");
    }

    private static TimeOnly ParseTime(string value) =>
        TimeOnly.ParseExact(value, "HH:mm", CultureInfo.InvariantCulture);
}
