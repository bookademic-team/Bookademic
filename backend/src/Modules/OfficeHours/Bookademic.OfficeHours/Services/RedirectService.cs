using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;
using Bookademic.OfficeHours.Domain;
using Bookademic.OfficeHours.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.OfficeHours.Services;

/// <summary>OpenAPI RedirectRequest (POST /appointments/{appointmentId}/redirect body).</summary>
public sealed class RedirectRequest
{
    /// <summary>A free slot of a SUPPORT schedule.</summary>
    [Required] public Guid? TargetSlotId { get; init; }

    /// <summary>Optional note for the research assistant and the student; stored as the reason of the cancellation.</summary>
    [StringLength(500)] public string? Note { get; init; }
}

/// <summary>
/// US-21 (#25, FR-M4-08, UC-5): an instructor redirects an appointment of their own office hours to a free slot of a
/// research assistant's support hours. In one transaction the old appointment becomes CANCELLED (cause REDIRECTED),
/// a new APPROVED appointment with the same topic is created for the student, and AppointmentRedirected is published;
/// M1 notifies the student after the commit (ADR-0003). Any failure leaves the old appointment unchanged.
/// </summary>
public sealed class RedirectService(
    OfficeHoursDbContext db,
    IBookingEngine booking,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    TimeProvider clock)
{
    public const string DefaultReason = "Redirected to a research assistant's support hour.";

    public async Task<AppointmentDto> RedirectAsync(Guid instructorId, Guid appointmentId, RedirectRequest request,
        CancellationToken ct = default)
    {
        var old = await db.Appointments.AsNoTracking().FirstOrDefaultAsync(a => a.Id == appointmentId, ct)
                  ?? throw DomainException.NotFound("Appointment not found.");
        var oldSlot = await db.Slots.AsNoTracking().FirstAsync(s => s.Id == old.SlotId, ct);

        // Only an appointment of the caller's own office hours (FR-M4-08, NFR-SEC-03).
        if (old.HostId != instructorId || oldSlot.Type != ScheduleType.OFFICE_HOUR)
            throw DomainException.Forbidden("You can only redirect appointments of your own office hours.");

        var reservation = await booking.GetAsync(old.Id, ct)
                          ?? throw DomainException.NotFound("Appointment not found.");
        if (reservation.Status != ReservationStatus.APPROVED)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                $"A {reservation.Status} appointment cannot be redirected.");

        var target = await db.Slots.AsNoTracking().FirstOrDefaultAsync(s => s.Id == request.TargetSlotId!.Value, ct)
                     ?? throw DomainException.NotFound("Target slot not found.");
        if (target.Type != ScheduleType.SUPPORT)
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                "An appointment can only be redirected to a slot of a research assistant's support hours.");
        if (target.StartsAt <= clock.GetUtcNow() || target.CancelledAt is not null ||
            await booking.HasActiveReservationAsync(target.Id, ct))
            throw NoAvailableSlot();

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();

        var created = await unitOfWork.ExecuteAsync(async token =>
        {
            // Same lock as a normal booking (US-18), so the daily limit of the student with the assistant holds.
            await AppointmentService.LockStudentHostDayAsync(db, old.StudentId, target.HostId, Istanbul.DateOf(target.StartsAt), token);

            // 409 CANCELLATION_WINDOW_PASSED once the old appointment has started; 409 INVALID_STATE_TRANSITION if it changed meanwhile.
            await booking.CancelAsync(old.Id, instructorId, Cause.REDIRECTED, note ?? DefaultReason, token);

            ReservationSnapshot snapshot;
            try
            {
                // The daily-limit policy runs inside CreateAsync (409 DAILY_APPOINTMENT_LIMIT).
                snapshot = await booking.CreateAsync(new CreateReservation(ReservationKind.APPOINTMENT, target.Id,
                    old.StudentId, target.StartsAt, target.EndsAt, old.Topic, ReservationStatus.APPROVED), token);
            }
            catch (DomainException e) when (e.Code == ErrorCodes.SlotUnavailable)
            {
                throw NoAvailableSlot(); // booked by someone else in the meantime (EXCLUDE constraint)
            }

            db.Appointments.Add(new Appointment(snapshot.Id, target.Id, target.HostId, old.StudentId, old.Topic,
                old.RelatedReservationId));
            await db.SaveChangesAsync(token);

            await events.PublishAsync(new AppointmentRedirected(old.Id, snapshot.Id, old.StudentId, target.HostId,
                clock.GetUtcNow()), token);
            return snapshot;
        }, ct);

        var location = await db.Schedules.AsNoTracking().Where(s => s.Id == target.ScheduleId).Select(s => s.Location).FirstAsync(ct);
        return new AppointmentDto(created.Id, target.Id, target.ScheduleId, target.Type, target.HostId, old.StudentId,
            old.Topic, location, old.RelatedReservationId, target.StartsAt, target.EndsAt, created.Status);
    }

    private static DomainException NoAvailableSlot() =>
        DomainException.Conflict(ErrorCodes.NoAvailableSlot, "The selected support slot is no longer free. Please choose another one.");
}
