using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;

namespace Bookademic.Identity.Events;

/// <summary>US-04 for US-21 (Final): APPOINTMENT_REDIRECTED to the student, linked to the new appointment.</summary>
public sealed class AppointmentRedirectedHandler(NotificationService notifications, IBookingEngine booking)
    : IEventHandler<AppointmentRedirected>
{
    public async Task HandleAsync(AppointmentRedirected e, CancellationToken ct)
    {
        var newAppointment = await booking.GetAsync(e.NewAppointmentId, ct);
        await notifications.CreateAsync([new NotificationDraft(e.StudentId, NotificationType.APPOINTMENT_REDIRECTED,
            NotificationMessages.AppointmentRedirected(newAppointment), e.NewAppointmentId)], ct);
    }
}
