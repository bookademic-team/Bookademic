using Bookademic.Booking.Contracts;
using Bookademic.Identity.Services;
using Bookademic.OfficeHours.Contracts;
using Bookademic.SharedKernel.Events;
using Microsoft.Extensions.Logging;

namespace Bookademic.Identity.Events;

/// <summary>
/// US-04: RESERVATION_APPROVED, RESERVATION_REJECTED and RESERVATION_CANCELLED (ADR-0003 §2).
/// The host of a cancelled appointment comes from M4's IAppointmentLookup (US-18). While M4 has not
/// registered it, that one notification is skipped with a log line; all other rules work without it.
/// </summary>
public sealed class ReservationStatusChangedHandler(
    NotificationService notifications,
    IBookingEngine booking,
    IEnumerable<IAppointmentLookup> appointmentLookups,
    ILogger<ReservationStatusChangedHandler> logger) : IEventHandler<ReservationStatusChanged>
{
    public async Task HandleAsync(ReservationStatusChanged e, CancellationToken ct)
    {
        var decision = NotificationRules.ForStatusChange(e);
        if (decision is null) return;

        var recipientId = decision.Recipient == Recipient.Host ? await FindHostAsync(e.ReservationId, ct) : e.OwnerId;
        if (recipientId is null) return;

        var reservation = await booking.GetAsync(e.ReservationId, ct);
        var message = NotificationMessages.ForStatusChange(decision.Type, decision.Recipient, e, reservation);
        await notifications.CreateAsync([new NotificationDraft(recipientId.Value, decision.Type, message, e.ReservationId)], ct);
    }

    private async Task<Guid?> FindHostAsync(Guid appointmentId, CancellationToken ct)
    {
        var lookup = appointmentLookups.FirstOrDefault();
        if (lookup is null)
        {
            logger.LogInformation("No IAppointmentLookup registered yet; host of appointment {AppointmentId} is not notified", appointmentId);
            return null;
        }
        return (await lookup.FindAsync(appointmentId, ct))?.HostId;
    }
}
