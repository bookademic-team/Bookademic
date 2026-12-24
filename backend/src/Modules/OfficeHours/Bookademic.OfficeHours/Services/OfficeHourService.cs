using System.Globalization;
using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Bookademic.OfficeHours.Services;

/// <summary>US-17 (#21): define weekly office/support/training hours, generate their slots, list them.</summary>
public sealed class OfficeHourService(OfficeHoursDbContext db, IBookingEngine booking, IUnitOfWork unitOfWork,
    IConfiguration configuration, TimeProvider clock)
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

        return await unitOfWork.ExecuteAsync(async token =>
        {
            // Two parallel requests of the same host must not both pass the overlap check (read, then write).
            // A transaction-level advisory lock per host makes the second request wait until the first commits.
            await LockHostAsync(hostId, token);

            // "The same person's hours cannot overlap" – only active schedules of this host count.
            var sameDay = await db.Schedules
                .Where(s => s.HostId == hostId && s.Active && s.DayOfWeek == day)
                .ToListAsync(token);
            if (sameDay.Any(s => s.OverlapsWith(day, start, end)))
                throw DomainException.Conflict(ErrorCodes.ScheduleOverlap,
                    "This time range overlaps with one of your existing office hours.");

            var schedule = new OfficeHourSchedule(Guid.NewGuid(), hostId, type, day, start, end,
                (short)request.SlotMinutes.Value, request.Location.Trim(),
                type == ScheduleType.TRAINING ? request.DeviceCategory!.Trim() : null);

            db.Schedules.Add(schedule);
            var now = clock.GetUtcNow();
            var lastDay = SemesterEnd.For(Istanbul.DateOf(now), configuration[SemesterEnd.ConfigurationKey]);
            db.Slots.AddRange(SlotGenerator.Generate(schedule, now, lastDay));
            await db.SaveChangesAsync(token);   // schedule + slots in the same transaction
            return OfficeHourScheduleDto.From(schedule);
        }, ct);
    }

    /// <summary>pg_advisory_xact_lock is released automatically at commit or rollback.</summary>
    private Task LockHostAsync(Guid hostId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({"office_hours.schedule:" + hostId}, 0))", ct);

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

        var now = clock.GetUtcNow();
        return slots
            .Select(s => new SlotDto(s.Id, s.ScheduleId, s.HostId, s.Type, s.StartsAt, s.EndsAt,
                Available: IsAvailable(s.StartsAt, s.CancelledAt, busy.Contains(s.Id), now),
                Cancelled: s.CancelledAt is not null))
            .Where(s => !onlyAvailable || s.Available)
            .ToList();
    }

    /// <summary>A slot can be booked when it has not started, is not cancelled (US-20) and has no active reservation.</summary>
    public static bool IsAvailable(DateTimeOffset startsAt, DateTimeOffset? cancelledAt, bool busy, DateTimeOffset now) =>
        startsAt > now && cancelledAt is null && !busy;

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
