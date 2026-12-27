using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Services;

namespace Bookademic.Tests.Identity;

/// <summary>US-04: notification texts in English, times in Europe/Istanbul (UTC+3).</summary>
public class NotificationMessagesTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly DateTimeOffset Start = new(2026, 12, 14, 7, 0, 0, TimeSpan.Zero);   // 10:00 Istanbul

    private static ReservationStatusChanged Change(ReservationStatus to, ReservationKind kind = ReservationKind.LAB,
        Cause cause = Cause.USER, string? reason = null) =>
        new(Guid.NewGuid(), kind, Guid.NewGuid(), Owner, ReservationStatus.PENDING, to, Guid.NewGuid(), cause, reason, Start);

    private static ReservationSnapshot Snapshot(ReservationKind kind = ReservationKind.LAB) =>
        new(Guid.NewGuid(), kind, Guid.NewGuid(), Owner, Start, Start.AddHours(1), null, ReservationStatus.APPROVED, Start);

    [Fact]
    public void Time_range_is_shown_in_Istanbul_time()
    {
        NotificationMessages.When(Start, Start.AddHours(1)).ShouldBe("14 Dec 2026, 10:00–11:00");
        NotificationMessages.When(Start, Start.AddDays(1)).ShouldBe("14 Dec 2026, 10:00 – 15 Dec 2026, 10:00");
    }

    [Fact]
    public void Approved_lab_reservation_text()
    {
        NotificationMessages.ForStatusChange(NotificationType.RESERVATION_APPROVED, Recipient.Owner,
                Change(ReservationStatus.APPROVED), Snapshot())
            .ShouldBe("Your lab reservation for 14 Dec 2026, 10:00–11:00 was approved.");
    }

    [Fact]
    public void Rejected_text_contains_the_reason_and_works_without_the_reservation()
    {
        NotificationMessages.ForStatusChange(NotificationType.RESERVATION_REJECTED, Recipient.Owner,
                Change(ReservationStatus.REJECTED, reason: "  Device is booked for a course "), null)
            .ShouldBe("Your lab reservation was rejected. Reason: Device is booked for a course");
    }

    [Fact]
    public void Cancelled_texts_for_owner_maintenance_and_host()
    {
        NotificationMessages.ForStatusChange(NotificationType.RESERVATION_CANCELLED, Recipient.Owner,
                Change(ReservationStatus.CANCELLED, ReservationKind.APPOINTMENT), Snapshot(ReservationKind.APPOINTMENT))
            .ShouldBe("Your appointment for 14 Dec 2026, 10:00–11:00 was cancelled.");
        NotificationMessages.ForStatusChange(NotificationType.RESERVATION_CANCELLED, Recipient.Owner,
                Change(ReservationStatus.CANCELLED, cause: Cause.MAINTENANCE), Snapshot())
            .ShouldContain("because the device or room is in maintenance");
        NotificationMessages.ForStatusChange(NotificationType.RESERVATION_CANCELLED, Recipient.Host,
                Change(ReservationStatus.CANCELLED, ReservationKind.APPOINTMENT), Snapshot(ReservationKind.APPOINTMENT))
            .ShouldBe("A student cancelled their appointment for 14 Dec 2026, 10:00–11:00.");
    }

    [Fact]
    public void Expired_request_text()
    {
        NotificationMessages.ForStatusChange(NotificationType.RESERVATION_CANCELLED, Recipient.Owner,
                Change(ReservationStatus.CANCELLED, cause: Cause.EXPIRED, reason: "Expired: not approved before the start time"), Snapshot())
            .ShouldBe("Your lab reservation request for 14 Dec 2026, 10:00–11:00 was not approved before its start time and was closed.");
    }

    [Fact]
    public void Event_specific_texts()
    {
        NotificationMessages.OfficeHourCancelled(new DateOnly(2026, 12, 14), "Faculty meeting ")
            .ShouldBe("The office hours on 14 Dec 2026 were cancelled and your appointment was cancelled. Reason: Faculty meeting");
        NotificationMessages.AppointmentRedirected(null).ShouldBe("Your appointment was redirected to a research assistant's support hour.");
        NotificationMessages.AppointmentRedirected(Snapshot(ReservationKind.APPOINTMENT)).ShouldEndWith("on 14 Dec 2026, 10:00–11:00.");
        NotificationMessages.TrainingGranted("Ayşe Yılmaz", "3D_PRINTER")
            .ShouldBe("Ayşe Yılmaz completed the 3D_PRINTER training and may now reserve 3D_PRINTER devices.");
        NotificationMessages.TrainingGranted(null, "OSCILLOSCOPE").ShouldStartWith("A student you approved completed");
    }

    [Fact]
    public void Status_text_is_only_for_reservation_types() =>
        Should.Throw<ArgumentOutOfRangeException>(() => NotificationMessages.ForStatusChange(
            NotificationType.TRAINING_GRANTED, Recipient.Owner, Change(ReservationStatus.APPROVED), null));

    [Fact]
    public void A_message_longer_than_500_characters_is_shortened()
    {
        var n = new Notification(Owner, NotificationType.RESERVATION_REJECTED, new string('x', 600), null, Start);
        n.Message.Length.ShouldBe(Notification.MaxMessageLength);
        n.Message.ShouldEndWith("…");
        n.Read.ShouldBeFalse();
    }
}
