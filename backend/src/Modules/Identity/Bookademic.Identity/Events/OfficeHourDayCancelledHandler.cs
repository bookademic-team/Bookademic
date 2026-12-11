using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;

namespace Bookademic.Identity.Events;

/// <summary>
/// US-04 for US-20: one OFFICE_HOUR_CANCELLED notification for every affected student (FR-M4-07).
/// The appointment id is the reservation id, so M2 tells us whose appointment it was; that links the
/// notification to the student's cancelled appointment.
/// </summary>
public sealed class OfficeHourDayCancelledHandler(NotificationService notifications, IBookingEngine booking)
    : IEventHandler<OfficeHourDayCancelled>
{
    public async Task HandleAsync(OfficeHourDayCancelled e, CancellationToken ct)
    {
        var appointmentOf = new Dictionary<Guid, Guid>();
        foreach (var appointmentId in e.AppointmentIds)
        {
            var reservation = await booking.GetAsync(appointmentId, ct);
            if (reservation is not null) appointmentOf.TryAdd(reservation.OwnerId, appointmentId);
        }

        var message = NotificationMessages.OfficeHourCancelled(e.Date, e.Reason);
        var drafts = e.StudentIds
            .Distinct()
            .Select(studentId => new NotificationDraft(studentId, NotificationType.OFFICE_HOUR_CANCELLED, message,
                appointmentOf.TryGetValue(studentId, out var id) ? id : null))
            .ToList();
        await notifications.CreateAsync(drafts, ct);
    }
}
