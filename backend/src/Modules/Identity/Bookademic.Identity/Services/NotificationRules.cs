using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;

namespace Bookademic.Identity.Services;

/// <summary>Who gets a notification for a reservation status change.</summary>
public enum Recipient { None, Owner, Host }

public sealed record StatusChangeDecision(NotificationType Type, Recipient Recipient);

/// <summary>
/// The mapping table of ADR-0003 §2 as pure functions, so every row can be unit tested.
/// One action gives one notification: day cancellations and redirections are covered by their own events.
/// </summary>
public static class NotificationRules
{
    /// <summary>Null when the status change needs no notification.</summary>
    public static StatusChangeDecision? ForStatusChange(ReservationStatusChanged e)
    {
        // Creation (an appointment is approved automatically), check-in and completion: no notification.
        if (e.From is null) return null;

        return e.To switch
        {
            ReservationStatus.APPROVED when e.Kind == ReservationKind.LAB =>
                new(NotificationType.RESERVATION_APPROVED, Recipient.Owner),
            ReservationStatus.REJECTED =>
                new(NotificationType.RESERVATION_REJECTED, Recipient.Owner),
            ReservationStatus.CANCELLED when e.Cause is Cause.USER or Cause.MAINTENANCE => Cancelled(e),
            // US-08: nobody answered the request before its start time; the student should know why it is gone.
            ReservationStatus.CANCELLED when e.Cause == Cause.EXPIRED =>
                new(NotificationType.RESERVATION_CANCELLED, Recipient.Owner),
            _ => null
        };
    }

    private static StatusChangeDecision? Cancelled(ReservationStatusChanged e)
    {
        var recipient = CancelledRecipient(e);
        return recipient == Recipient.None ? null : new(NotificationType.RESERVATION_CANCELLED, recipient);
    }

    /// <summary>The party who did not cancel: the owner if someone else (staff, maintenance) cancelled;
    /// the host if the student cancelled their own appointment; nobody if a student cancelled their own lab reservation.</summary>
    private static Recipient CancelledRecipient(ReservationStatusChanged e)
    {
        if (e.ChangedBy != e.OwnerId || e.Cause == Cause.MAINTENANCE) return Recipient.Owner;
        return e.Kind == ReservationKind.APPOINTMENT ? Recipient.Host : Recipient.None;
    }
}
