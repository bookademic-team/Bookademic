using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Services;

/// <summary>
/// US-13 (#17): an instructor grants a student lab access approval after an office-hour meeting
/// (FR-M3-04, FR-M3-05, FR-M3-06; docs/architecture/sequence/US-13.md).
/// The appointment is read through the M4 contract (IAppointmentLookup) and its status through M2 (IBookingEngine,
/// the appointment id is the reservation id), so M3 never touches another module's tables (ADR-0001).
/// </summary>
public sealed class LabApprovalService(
    LabDbContext db,
    IAppointmentLookup appointments,
    IBookingEngine booking,
    TimeProvider clock)
{
    public async Task<LabApprovalDto> GrantAsync(NewLabApproval request, Guid instructorId, CancellationToken ct)
    {
        // "Today" is the Istanbul date; an approval that ends today is still valid for the whole day.
        var today = Istanbul.Today(clock);
        LabApprovalRules.EnsureNotExpired(request.ExpiresOn!.Value, today);

        var appointmentId = request.AppointmentId!.Value;
        var appointment = await appointments.FindAsync(appointmentId, ct)
                          ?? throw DomainException.NotFound("Appointment not found.");
        var reservation = await booking.GetAsync(appointmentId, ct)
                          ?? throw DomainException.NotFound("Appointment not found.");

        LabApprovalRules.EnsureCanGrant(appointment.Type, appointment.HostId, reservation.Status, instructorId);

        // The student comes from the appointment, never from the request body.
        var approval = new LabApproval(Guid.NewGuid(), appointment.StudentId, instructorId, appointmentId,
            request.DeviceCategory!, request.ExpiresOn.Value);
        db.LabApprovals.Add(approval);
        await db.SaveChangesAsync(ct);

        return LabApprovalDto.From(approval, today);
    }

    /// <summary>
    /// GET /lab-approvals. Research assistants and admins see every approval (lab panel, SCR-08),
    /// an instructor the ones they granted, a student only their own (studentId is ignored for students).
    /// </summary>
    public async Task<IReadOnlyList<LabApprovalDto>> ListAsync(Guid callerId, string? role, Guid? studentId,
        string? deviceCategory, bool activeOnly, CancellationToken ct)
    {
        var today = Istanbul.Today(clock);
        var query = db.LabApprovals.AsNoTracking();

        switch (role)
        {
            case Roles.ResearchAssistant or Roles.Admin:
                break;
            case Roles.Instructor:
                query = query.Where(a => a.InstructorId == callerId);
                break;
            case Roles.Student:
                query = query.Where(a => a.StudentId == callerId);
                studentId = null;
                break;
            default:
                throw DomainException.Forbidden("Lab approvals are not available for your role.");
        }

        if (studentId is { } sid)
            query = query.Where(a => a.StudentId == sid);
        if (!string.IsNullOrWhiteSpace(deviceCategory))
        {
            var category = deviceCategory.Trim();
            query = query.Where(a => a.DeviceCategory == category);
        }
        if (activeOnly)
            query = query.Where(a => a.ExpiresOn >= today);

        var rows = await query.OrderBy(a => a.ExpiresOn).ThenBy(a => a.CreatedAt).ToListAsync(ct);
        return rows.Select(a => LabApprovalDto.From(a, today)).ToList();
    }
}

/// <summary>US-13 rules that need no database, so every branch has a plain unit test.</summary>
public static class LabApprovalRules
{
    /// <summary>400 VALIDATION_ERROR when the end date is before today (Istanbul). Ending today is allowed (SRS C3).</summary>
    public static void EnsureNotExpired(DateOnly expiresOn, DateOnly today)
    {
        if (expiresOn < today)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "expiresOn cannot be in the past.");
    }

    /// <summary>
    /// 403 FORBIDDEN unless it is the caller's own OFFICE_HOUR appointment and the meeting took place or is approved
    /// (APPROVED, or COMPLETED after its end time – ADR-0003).
    /// </summary>
    public static void EnsureCanGrant(ScheduleType type, Guid hostId, ReservationStatus status, Guid callerId)
    {
        if (type != ScheduleType.OFFICE_HOUR)
            throw DomainException.Forbidden("Lab approvals can only be granted from an office-hour appointment.");
        if (hostId != callerId)
            throw DomainException.Forbidden("You can only grant approvals from your own office-hour appointments.");
        if (status is not (ReservationStatus.APPROVED or ReservationStatus.COMPLETED))
            throw DomainException.Forbidden("The appointment must be approved or completed.");
    }
}
