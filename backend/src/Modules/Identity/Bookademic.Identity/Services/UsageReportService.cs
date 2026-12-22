using Bookademic.Booking.Contracts;
using Bookademic.Identity.Persistence;
using Bookademic.Lab.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Identity.Services;

/// <summary>
/// US-05 (#9, FR-M1-09, UC-7) Sıla: usage of the lab resources and the office hours in a date range.
/// M1 only reads, through the contracts of M2 (reservations), M3 (resources) and M4 (schedules and slots).
/// <list type="bullet">
/// <item>The range is whole Europe/Istanbul days: [from 00:00, to + 1 day 00:00). A reservation counts in the range it starts in.</item>
/// <item><c>reservationCount</c>: lab reservations that were used or are going to be used (APPROVED, CHECKED_IN, COMPLETED);
/// a no-show becomes NO_SHOW (ADR-0008) and does not count as used time. <c>cancellationCount</c>: CANCELLED.</item>
/// <item><c>utilisationRate</c>: minutes of those reservations inside the opening hours ÷ opening minutes of the range,
/// at most 1. Opening hours: Monday–Friday <see cref="OpensAt"/>–<see cref="ClosesAt"/> Istanbul time (assumption).</item>
/// <item>Per schedule: <c>slotCount</c> = slots in the range; <c>bookedCount</c> = appointments APPROVED or COMPLETED;
/// <c>cancelledCount</c> = appointments CANCELLED.</item>
/// <item>No data → 200 with zero values (UC-7): every resource is listed, schedules without slots are not.</item>
/// </list>
/// </summary>
public sealed class UsageReportService(
    IReservationStatistics reservations,
    IResourceDirectory resources,
    IOfficeHourUsage officeHours,
    IdentityDbContext db)
{
    public static readonly TimeOnly OpensAt = new(8, 0);
    public static readonly TimeOnly ClosesAt = new(18, 0);

    private static readonly ReservationStatus[] Used =
        [ReservationStatus.APPROVED, ReservationStatus.CHECKED_IN, ReservationStatus.COMPLETED];

    private static readonly ReservationStatus[] Booked = [ReservationStatus.APPROVED, ReservationStatus.COMPLETED];

    public async Task<UsageReportDto> GetAsync(DateOnly from, DateOnly to, CancellationToken ct)
    {
        if (from > to)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "'from' must not be after 'to'.");

        var start = StartOfDay(from);
        var end = StartOfDay(to.AddDays(1));
        var openings = OpeningWindows(from, to);
        var openMinutes = openings.Sum(w => (w.End - w.Start).TotalMinutes);

        // ---- lab resources
        var lab = await reservations.ListStartingInAsync(ReservationKind.LAB, start, end, ct);
        var labByResource = lab.ToLookup(r => r.ResourceId);
        var resourceRows = (await resources.ListAsync(ct))
            .Select(resource =>
            {
                var own = labByResource[resource.Id].ToList();
                var used = own.Where(r => Used.Contains(r.Status)).ToList();
                var usedMinutes = used.Sum(r => MinutesInside(r.StartsAt, r.EndsAt, openings));
                var rate = openMinutes <= 0 ? 0 : Math.Min(1, usedMinutes / openMinutes);
                return new ResourceUsageDto(resource.Id, resource.Name, Math.Round(rate, 4), used.Count,
                    own.Count(r => r.Status == ReservationStatus.CANCELLED));
            })
            .ToList();

        // ---- office hours
        var schedules = await officeHours.ListAsync(start, end, ct);
        var appointmentStatus = (await reservations.ListStartingInAsync(ReservationKind.APPOINTMENT, start, end, ct))
            .ToDictionary(r => r.Id, r => r.Status);
        var hostIds = schedules.Select(s => s.HostId).Distinct().ToList();
        var hostNames = await db.Users.AsNoTracking()
            .Where(u => hostIds.Contains(u.Id))
            .ToDictionaryAsync(u => u.Id, u => u.FullName, ct);

        var scheduleRows = schedules
            .Select(s =>
            {
                var statuses = s.AppointmentIds
                    .Select(id => appointmentStatus.TryGetValue(id, out var st) ? st : (ReservationStatus?)null)
                    .ToList();
                return new ScheduleUsageDto(s.ScheduleId, hostNames.GetValueOrDefault(s.HostId, "Unknown host"), s.Type,
                    s.SlotCount,
                    statuses.Count(st => st is { } v && Booked.Contains(v)),
                    statuses.Count(st => st == ReservationStatus.CANCELLED));
            })
            .OrderBy(r => r.HostName).ThenBy(r => r.Type)
            .ToList();

        return new UsageReportDto(from, to, resourceRows, scheduleRows);
    }

    /// <summary>00:00 of an Istanbul day as an instant.</summary>
    public static DateTimeOffset StartOfDay(DateOnly day)
    {
        var local = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(local, Istanbul.Zone.GetUtcOffset(local));
    }

    /// <summary>The opening hours of every weekday in [from, to].</summary>
    public static IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> OpeningWindows(DateOnly from, DateOnly to)
    {
        var windows = new List<(DateTimeOffset, DateTimeOffset)>();
        for (var day = from; day <= to; day = day.AddDays(1))
        {
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            windows.Add((At(day, OpensAt), At(day, ClosesAt)));
        }
        return windows;
    }

    /// <summary>Minutes of [start, end) that fall inside the windows.</summary>
    public static double MinutesInside(DateTimeOffset start, DateTimeOffset end,
        IReadOnlyList<(DateTimeOffset Start, DateTimeOffset End)> windows)
    {
        var total = 0.0;
        foreach (var w in windows)
        {
            var a = start > w.Start ? start : w.Start;
            var b = end < w.End ? end : w.End;
            if (b > a) total += (b - a).TotalMinutes;
        }
        return total;
    }

    private static DateTimeOffset At(DateOnly day, TimeOnly time)
    {
        var local = day.ToDateTime(time);
        return new DateTimeOffset(local, Istanbul.Zone.GetUtcOffset(local));
    }
}

/// <summary>Query string of GET /reports/usage: both required (OpenAPI FromDate / ToDate), else 400 VALIDATION_ERROR.</summary>
public sealed class UsageReportRange
{
    [System.ComponentModel.DataAnnotations.Required]
    public DateOnly? From { get; init; }

    [System.ComponentModel.DataAnnotations.Required]
    public DateOnly? To { get; init; }
}

/// <summary>OpenAPI <c>UsageReport</c>.</summary>
public sealed record UsageReportDto(DateOnly From, DateOnly To, IReadOnlyList<ResourceUsageDto> Resources,
    IReadOnlyList<ScheduleUsageDto> OfficeHours);

public sealed record ResourceUsageDto(Guid ResourceId, string Name, double UtilisationRate, int ReservationCount,
    int CancellationCount);

public sealed record ScheduleUsageDto(Guid ScheduleId, string HostName, ScheduleType Type, int SlotCount, int BookedCount,
    int CancelledCount);
