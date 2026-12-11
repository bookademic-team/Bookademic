using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Services;

/// <summary>OpenAPI DayCancellationRequest (POST /office-hours/{scheduleId}/cancellations body).</summary>
public sealed class DayCancellationRequest
{
    public const int ReasonMin = 5;
    public const int ReasonMax = 500;

    /// <summary>The Europe/Istanbul date to cancel (yyyy-MM-dd). Before today → 400 VALIDATION_ERROR (SRS C5).</summary>
    [Required] public DateOnly? Date { get; init; }

    /// <summary>5–500 characters after trimming; whitespace-only is rejected in the service.</summary>
    [Required, StringLength(ReasonMax, MinimumLength = ReasonMin)]
    public string Reason { get; init; } = "";
}

/// <summary>OpenAPI DayCancellationResult.</summary>
public sealed record DayCancellationResult(
    Guid ScheduleId,
    DateOnly Date,
    int CancelledAppointments,
    int NotifiedStudents);

/// <summary>
/// US-20 (#24), FR-M4-07: a SECRETARY, an ADMIN or the host cancels one day of a schedule.
/// Every APPROVED appointment of that day that has not started yet becomes CANCELLED (through M2, cause DAY_CANCELLED),
/// the day's slots that have not started are marked cancelled, and OfficeHourDayCancelled is published so M1 (US-04)
/// notifies the students. All in one transaction; the event is delivered only after commit (ADR-0003).
/// Flow: docs/architecture/sequence/US-20.md.
/// </summary>
public sealed class DayCancellationService(
    OfficeHoursDbContext db,
    IBookingEngine booking,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    TimeProvider clock)
{
    public async Task<DayCancellationResult> CancelDayAsync(Guid scheduleId, Guid callerId, string? role,
        DayCancellationRequest request, CancellationToken ct = default)
    {
        // 1. Validate the body before anything is read (sequence diagram §3).
        var reason = ValidateReason(request.Reason);
        var date = request.Date ?? throw DomainException.BadRequest(ErrorCodes.ValidationError, "The date is required.");
        EnsureNotInThePast(date, Istanbul.Today(clock));

        // 2. The schedule must exist (404), and the caller must be allowed (403).
        var schedule = await db.Schedules.AsNoTracking().FirstOrDefaultAsync(s => s.Id == scheduleId, ct)
                       ?? throw DomainException.NotFound("Office hour schedule not found.");
        EnsureMayCancel(role, callerId, schedule.HostId);

        var (dayStart, dayEnd) = DailyAppointmentLimitPolicy.IstanbulDay(date);

        // 3. One transaction for the M4 slots and the M2 reservations (NFR-REL-05).
        return await unitOfWork.ExecuteAsync(async token =>
        {
            // Two cancellations of the same day at the same time must not both cancel the same reservation.
            await LockScheduleDayAsync(scheduleId, date, token);
            var now = clock.GetUtcNow();

            var appointments = await (
                    from s in db.Slots.AsNoTracking()
                    join a in db.Appointments.AsNoTracking() on s.Id equals a.SlotId
                    where s.ScheduleId == scheduleId && s.StartsAt >= dayStart && s.StartsAt < dayEnd
                    orderby s.StartsAt
                    select new { a.Id, a.StudentId, s.StartsAt })
                .ToListAsync(token);

            var cancelled = new List<(Guid AppointmentId, Guid StudentId)>();
            foreach (var appointment in appointments)
            {
                // Only APPROVED appointments that have not started yet (FR-M4-07, SRS C5).
                if (appointment.StartsAt <= now) continue;
                var reservation = await booking.GetAsync(appointment.Id, token);
                if (reservation?.Status != ReservationStatus.APPROVED) continue;

                await booking.CancelAsync(appointment.Id, callerId, Cause.DAY_CANCELLED, reason, token);
                cancelled.Add((appointment.Id, appointment.StudentId));
            }

            // Slots that have not started are no longer offered (GET /slots, POST /appointments check cancelled_at).
            // A slot that has already started keeps its appointment, so it is not marked.
            await db.Slots
                .Where(s => s.ScheduleId == scheduleId && s.StartsAt >= dayStart && s.StartsAt < dayEnd
                            && s.StartsAt > now && s.CancelledAt == null)
                .ExecuteUpdateAsync(u => u
                    .SetProperty(s => s.CancelledAt, now)
                    .SetProperty(s => s.CancelReason, reason), token);

            var studentIds = cancelled.Select(c => c.StudentId).Distinct().ToList();
            if (cancelled.Count > 0)
            {
                // Held back by the unit of work and delivered after COMMIT (ADR-0003); M1 stores the notifications.
                await events.PublishAsync(new OfficeHourDayCancelled(scheduleId, schedule.HostId, date, reason,
                    cancelled.Select(c => c.AppointmentId).ToList(), studentIds, now), token);
            }

            return new DayCancellationResult(scheduleId, date, cancelled.Count, studentIds.Count);
        }, ct);
    }

    /// <summary>pg_advisory_xact_lock is released automatically at commit or rollback (same pattern as US-17, US-18).</summary>
    private Task LockScheduleDayAsync(Guid scheduleId, DateOnly date, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"office_hours.day_cancel:{scheduleId}:{date:yyyy-MM-dd}"}, 0))", ct);

    /// <summary>Reason is required, 5–500 characters after trimming (test plan §3.4). Returns the trimmed reason.</summary>
    public static string ValidateReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? "";
        if (trimmed.Length is < DayCancellationRequest.ReasonMin or > DayCancellationRequest.ReasonMax)
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                $"The reason must be {DayCancellationRequest.ReasonMin}–{DayCancellationRequest.ReasonMax} characters.");
        return trimmed;
    }

    /// <summary>A date before today (Europe/Istanbul) → 400 VALIDATION_ERROR; today is allowed (SRS C5).</summary>
    public static void EnsureNotInThePast(DateOnly date, DateOnly today)
    {
        if (date < today)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "A date in the past cannot be cancelled.");
    }

    /// <summary>SECRETARY, ADMIN or the host of the schedule; everyone else → 403 FORBIDDEN.</summary>
    public static void EnsureMayCancel(string? role, Guid callerId, Guid hostId)
    {
        if (role is Roles.Secretary or Roles.Admin || callerId == hostId) return;
        throw DomainException.Forbidden("You are not allowed to cancel these office hours.");
    }
}
