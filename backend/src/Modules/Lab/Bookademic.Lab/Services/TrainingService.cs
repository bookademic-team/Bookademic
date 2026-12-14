using System.Globalization;
using Bookademic.Booking.Contracts;
using Bookademic.Lab.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Persistence;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace Bookademic.Lab.Services;

/// <summary>
/// US-14 (#18): a research assistant records a completed device training and authorizes the student
/// (FR-M3-07, FR-M3-08). In one transaction (IUnitOfWork, ADR-0004): the TRAINING appointment becomes COMPLETED
/// through M2 (IBookingEngine.CompleteAsync) and the authorization row is written; TrainingGranted is published
/// after commit so M1 notifies the instructors who approved the student (US-04, ADR-0003).
/// </summary>
public sealed class TrainingService(
    LabDbContext db,
    IAppointmentLookup appointments,
    IBookingEngine booking,
    IUnitOfWork unitOfWork,
    IEventPublisher events,
    IConfiguration configuration,
    TimeProvider clock)
{
    /// <summary>
    /// appsettings: "Semester": { "EndDate": "2027-01-31" }, environment variable Semester__EndDate (SRS FR-M3-07, C5) –
    /// the configured end of the current semester.
    /// </summary>
    public const string SemesterEndKey = "Semester:EndDate";

    public async Task<TrainingAuthorizationDto> GrantAsync(Guid appointmentId, Guid researchAssistantId, CancellationToken ct)
    {
        var appointment = await appointments.FindAsync(appointmentId, ct)
                          ?? throw DomainException.NotFound("Appointment not found.");
        var reservation = await booking.GetAsync(appointmentId, ct)
                          ?? throw DomainException.NotFound("Appointment not found.");

        TrainingRules.EnsureCanRecord(appointment.Type, appointment.HostId, appointment.DeviceCategory, researchAssistantId);
        TrainingRules.EnsureMeetingTookPlace(reservation.Status, reservation.StartsAt, clock.GetUtcNow());

        var category = appointment.DeviceCategory!.Trim();
        var today = Istanbul.Today(clock);

        // A clear 409 in the normal case; the UNIQUE index below catches two requests at the same moment.
        if (await db.TrainingAuthorizations.AnyAsync(t => t.StudentId == appointment.StudentId && t.DeviceCategory == category, ct))
            throw AlreadyGranted();

        var authorization = new TrainingAuthorization(Guid.NewGuid(), appointment.StudentId, category, researchAssistantId,
            appointmentId, SemesterEnd.For(today, configuration[SemesterEndKey]));

        return await unitOfWork.ExecuteAsync(async innerCt =>
        {
            // M2 owns the status: the training appointment becomes COMPLETED (it may already be, after its end time).
            if (reservation.Status == ReservationStatus.APPROVED)
                await booking.CompleteAsync(appointmentId, researchAssistantId, Cause.USER, "Training completed", innerCt);

            db.TrainingAuthorizations.Add(authorization);
            try
            {
                await db.SaveChangesAsync(innerCt);
            }
            catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
            {
                // Same student and category (or the same appointment) at the same moment; the whole transaction rolls back.
                db.Entry(authorization).State = EntityState.Detached;
                throw AlreadyGranted();
            }

            // The instructors whose active approval for this category made the training possible (US-04 recipients).
            var approvers = await db.LabApprovals.AsNoTracking()
                .Where(a => a.StudentId == authorization.StudentId && a.DeviceCategory == category && a.ExpiresOn >= today)
                .Select(a => a.InstructorId)
                .Distinct()
                .ToListAsync(innerCt);

            // Inside the unit of work this is delivered after commit (ADR-0003).
            await events.PublishAsync(new TrainingGranted(authorization.Id, authorization.StudentId, category,
                researchAssistantId, approvers, clock.GetUtcNow()), innerCt);

            return TrainingAuthorizationDto.From(authorization);
        }, ct);
    }

    /// <summary>
    /// GET /training-authorizations. Staff (instructor, research assistant) and admins see every authorization,
    /// a student only their own (studentId is ignored for students); a secretary gets 403.
    /// </summary>
    public async Task<IReadOnlyList<TrainingAuthorizationDto>> ListAsync(Guid callerId, string? role, Guid? studentId,
        string? deviceCategory, CancellationToken ct)
    {
        var query = db.TrainingAuthorizations.AsNoTracking();

        switch (role)
        {
            case Roles.ResearchAssistant or Roles.Instructor or Roles.Admin:
                break;
            case Roles.Student:
                query = query.Where(t => t.StudentId == callerId);
                studentId = null;
                break;
            default:
                throw DomainException.Forbidden("Training authorizations are not available for your role.");
        }

        if (studentId is { } sid)
            query = query.Where(t => t.StudentId == sid);
        if (!string.IsNullOrWhiteSpace(deviceCategory))
        {
            var category = deviceCategory.Trim();
            query = query.Where(t => t.DeviceCategory == category);
        }

        var rows = await query.OrderByDescending(t => t.CreatedAt).ToListAsync(ct);
        return rows.Select(TrainingAuthorizationDto.From).ToList();
    }

    private static DomainException AlreadyGranted() =>
        DomainException.Conflict(ErrorCodes.TrainingAlreadyGranted, "The student is already authorized for this device category.");
}

/// <summary>US-14 rules that need no database, so every branch has a plain unit test.</summary>
public static class TrainingRules
{
    /// <summary>
    /// 403 FORBIDDEN when the caller does not host the appointment;
    /// 400 NOT_A_TRAINING_APPOINTMENT when it is not a TRAINING appointment (or the training has no device category).
    /// </summary>
    public static void EnsureCanRecord(ScheduleType type, Guid hostId, string? deviceCategory, Guid callerId)
    {
        if (hostId != callerId)
            throw DomainException.Forbidden("You can only record trainings of your own training hours.");
        if (type != ScheduleType.TRAINING || string.IsNullOrWhiteSpace(deviceCategory))
            throw DomainException.BadRequest(ErrorCodes.NotATrainingAppointment,
                "Only a training appointment can produce a training authorization.");
    }

    /// <summary>
    /// The training must be APPROVED (it becomes COMPLETED now) or already COMPLETED, and it must have started
    /// (a training next week cannot be recorded as completed today); otherwise 409 INVALID_STATE_TRANSITION.
    /// </summary>
    public static void EnsureMeetingTookPlace(ReservationStatus status, DateTimeOffset startsAt, DateTimeOffset now)
    {
        if (status is not (ReservationStatus.APPROVED or ReservationStatus.COMPLETED))
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                "Only an approved or completed training can be recorded.");
        if (startsAt > now)
            throw DomainException.Conflict(ErrorCodes.InvalidStateTransition,
                "A training can only be recorded after it has started.");
    }
}

/// <summary>"Valid until the end of the semester" (US-14).</summary>
public static class SemesterEnd
{
    /// <summary>
    /// The configured semester end (Semester:EndDate) when it is set and not in the past.
    /// Otherwise the usual end of the running semester: 30 June for Feb–Jun, 31 January for Jul–Jan.
    /// </summary>
    public static DateOnly For(DateOnly today, string? configured)
    {
        if (DateOnly.TryParseExact(configured, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end)
            && end >= today)
            return end;

        return today.Month switch
        {
            1 => new DateOnly(today.Year, 1, 31),
            >= 2 and <= 6 => new DateOnly(today.Year, 6, 30),
            _ => new DateOnly(today.Year + 1, 1, 31)
        };
    }
}
