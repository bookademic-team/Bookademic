using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Services;

/// <summary>
/// US-18 (#22): a student books a free slot with a topic (POST /appointments) and lists their own
/// appointments (GET /appointments/my). Flow: docs/architecture/sequence/US-18.md.
/// US-22 (#26): with relatedReservationId the appointment is a help appointment about an own lab reservation.
/// US-19 (#23): a host lists the appointments of one day (GET /appointments/incoming).
/// </summary>
public sealed class AppointmentService(
    OfficeHoursDbContext db,
    IBookingEngine booking,
    DailyAppointmentLimitPolicy dailyLimit,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<AppointmentDto> BookAsync(Guid studentId, NewAppointment request, CancellationToken ct = default)
    {
        var topic = ValidateTopic(request.Topic);
        var slotId = request.SlotId!.Value;

        var slot = await db.Slots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == slotId, ct)
                   ?? throw DomainException.NotFound("Slot not found.");
        var schedule = await db.Schedules.AsNoTracking().FirstAsync(s => s.Id == slot.ScheduleId, ct);

        if (request.RelatedReservationId is { } relatedId)
            await EnsureHelpAppointmentAsync(studentId, slot, relatedId, ct);

        if (slot.StartsAt <= clock.GetUtcNow())
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval,
                "This time has already started. Please choose another time.");
        if (slot.CancelledAt is not null || await booking.HasActiveReservationAsync(slot.Id, ct))
            throw DomainException.Conflict(ErrorCodes.SlotUnavailable,
                "The selected time is already taken. Please choose another time.");

        var command = new CreateReservation(ReservationKind.APPOINTMENT, slot.Id, studentId,
            slot.StartsAt, slot.EndsAt, topic, ReservationStatus.APPROVED);

        // One transaction for the M2 reservation and the M4 appointment (NFR-REL-04, backend/README.md rule 5).
        var reservation = await unitOfWork.ExecuteAsync(async token =>
        {
            // Two parallel requests of the same student for DIFFERENT slots of the same host on the same day would
            // both count 0 approved and both pass (the EXCLUDE constraint protects only the same slot).
            // A transaction-level advisory lock per student + host + Istanbul day makes the second one wait
            // until the first commits, so it then counts 1 and gets 409 DAILY_APPOINTMENT_LIMIT.
            await LockStudentHostDayAsync(studentId, slot.HostId, Istanbul.DateOf(slot.StartsAt), token);

            var limit = await dailyLimit.CheckAsync(command, token);
            if (!limit.Allowed)
                throw new DomainException(limit.Status, limit.ErrorCode!, limit.Detail);

            // A concurrent booking of the same slot fails here with 409 SLOT_UNAVAILABLE (EXCLUDE constraint).
            var created = await booking.CreateAsync(command, token);
            db.Appointments.Add(new Appointment(created.Id, slot.Id, slot.HostId, studentId, topic, request.RelatedReservationId));
            await db.SaveChangesAsync(token);
            return created;
        }, ct);

        return new AppointmentDto(reservation.Id, slot.Id, slot.ScheduleId, slot.Type, slot.HostId, studentId, topic,
            schedule.Location, request.RelatedReservationId, slot.StartsAt, slot.EndsAt, reservation.Status);
    }

    /// <summary>
    /// US-22 (#26), FR-M4-09: a help appointment is booked in a SUPPORT slot and refers to the student's own lab
    /// reservation in status APPROVED or CHECKED_IN. Everything else is 403 FORBIDDEN with the same text, also an
    /// unknown id, so the answer does not tell whether someone else's reservation exists.
    /// </summary>
    private async Task EnsureHelpAppointmentAsync(Guid studentId, Slot slot, Guid relatedReservationId, CancellationToken ct)
    {
        if (slot.Type != ScheduleType.SUPPORT)
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                "A help appointment for a lab reservation can only be booked in a support hour.");

        var related = await booking.GetAsync(relatedReservationId, ct);
        if (related is not { Kind: ReservationKind.LAB, Status: ReservationStatus.APPROVED or ReservationStatus.CHECKED_IN }
            || related.OwnerId != studentId)
            throw DomainException.Forbidden("You can ask for help only with your own approved or checked-in lab reservation.");
    }

    private Task LockStudentHostDayAsync(Guid studentId, Guid hostId, DateOnly day, CancellationToken ct) =>
        LockStudentHostDayAsync(db, studentId, hostId, day, ct);

    /// <summary>pg_advisory_xact_lock is released automatically at commit or rollback (same pattern as US-17).
    /// Also used by US-21 (RedirectService), so a booking and a redirect for the same student, host and day wait for each other.</summary>
    internal static Task LockStudentHostDayAsync(OfficeHoursDbContext db, Guid studentId, Guid hostId, DateOnly day, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"office_hours.daily_limit:{studentId}:{hostId}:{day:yyyy-MM-dd}"}, 0))", ct);

    /// <summary>The student's own appointments in [from, to) by start time, optionally filtered by status.</summary>
    public async Task<IReadOnlyList<AppointmentDto>> ListMineAsync(Guid studentId, DateTimeOffset? from,
        DateTimeOffset? to, ReservationStatus? status, CancellationToken ct = default)
    {
        if (from is not null && to is not null && to <= from)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "'to' must be after 'from'.");

        var query =
            from a in db.Appointments.AsNoTracking()
            join s in db.Slots.AsNoTracking() on a.SlotId equals s.Id
            join h in db.Schedules.AsNoTracking() on s.ScheduleId equals h.Id
            where a.StudentId == studentId
            select new { Appointment = a, Slot = s, h.Location };
        if (from is not null)
        {
            var fromUtc = from.Value.ToUniversalTime();
            query = query.Where(x => x.Slot.StartsAt >= fromUtc);
        }
        if (to is not null)
        {
            var toUtc = to.Value.ToUniversalTime();
            query = query.Where(x => x.Slot.StartsAt < toUtc);
        }

        var rows = await query.OrderBy(x => x.Slot.StartsAt).ToListAsync(ct);

        var result = new List<AppointmentDto>(rows.Count);
        foreach (var row in rows)
        {
            // Status lives in M2; a student has only a handful of appointments, so one lookup each is fine.
            var reservation = await booking.GetAsync(row.Appointment.Id, ct);
            if (reservation is null) continue;
            if (status is not null && reservation.Status != status) continue;

            var a = row.Appointment;
            result.Add(new AppointmentDto(a.Id, a.SlotId, row.Slot.ScheduleId, row.Slot.Type, a.HostId, a.StudentId,
                a.Topic, row.Location, a.RelatedReservationId, row.Slot.StartsAt, row.Slot.EndsAt, reservation.Status));
        }
        return result;
    }

    /// <summary>
    /// US-19 (#23), FR-M4-06: the appointments on the caller's own office, support and training hours on one
    /// Europe/Istanbul date, ordered by start time, with topics. Cancelled ones are included and flagged by status;
    /// a slot cancelled by a day cancellation (US-20) is reported as CANCELLED as well.
    /// </summary>
    public async Task<IReadOnlyList<AppointmentDto>> ListIncomingAsync(Guid hostId, DateOnly? date,
        CancellationToken ct = default)
    {
        if (date is null)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "The 'date' query parameter is required.");

        var (dayStart, dayEnd) = DailyAppointmentLimitPolicy.IstanbulDay(date.Value);
        var rows = await (
                from s in db.Slots.AsNoTracking()
                join a in db.Appointments.AsNoTracking() on s.Id equals a.SlotId
                join h in db.Schedules.AsNoTracking() on s.ScheduleId equals h.Id
                where s.HostId == hostId && a.HostId == hostId && s.StartsAt >= dayStart && s.StartsAt < dayEnd
                orderby s.StartsAt
                select new { Appointment = a, Slot = s, h.Location })
            .ToListAsync(ct);

        var result = new List<AppointmentDto>(rows.Count);
        foreach (var row in rows)
        {
            // Status lives in M2; one host has only a handful of appointments a day, so one lookup each is fine.
            var reservation = await booking.GetAsync(row.Appointment.Id, ct);
            if (reservation is null) continue;
            var status = row.Slot.CancelledAt is not null ? ReservationStatus.CANCELLED : reservation.Status;

            var a = row.Appointment;
            result.Add(new AppointmentDto(a.Id, a.SlotId, row.Slot.ScheduleId, row.Slot.Type, a.HostId, a.StudentId,
                a.Topic, row.Location, a.RelatedReservationId, row.Slot.StartsAt, row.Slot.EndsAt, status));
        }
        return result;
    }

    /// <summary>Topic is required, 10–500 characters after trimming (test plan §3.2). Returns the trimmed topic.</summary>
    public static string ValidateTopic(string? topic)
    {
        var trimmed = topic?.Trim() ?? "";
        if (trimmed.Length is < NewAppointment.TopicMin or > NewAppointment.TopicMax)
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                $"The topic must be {NewAppointment.TopicMin}–{NewAppointment.TopicMax} characters.");
        return trimmed;
    }
}
