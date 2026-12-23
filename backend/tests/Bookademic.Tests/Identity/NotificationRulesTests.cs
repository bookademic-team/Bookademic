using Bookademic.Booking.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Services;

namespace Bookademic.Tests.Identity;

/// <summary>US-04: every row of the ADR-0003 §2 mapping table (one action gives one notification).</summary>
public class NotificationRulesTests
{
    private static readonly Guid Owner = Guid.NewGuid();
    private static readonly Guid Staff = Guid.NewGuid();

    private static ReservationStatusChanged Change(ReservationStatus? from, ReservationStatus to,
        ReservationKind kind = ReservationKind.LAB, Guid? changedBy = null, Cause cause = Cause.USER) =>
        new(Guid.NewGuid(), kind, Guid.NewGuid(), Owner, from, to, changedBy ?? Staff, cause, null, DateTimeOffset.UtcNow);

    [Fact]
    public void Approving_a_lab_request_notifies_the_owner() =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.PENDING, ReservationStatus.APPROVED))
            .ShouldBe(new StatusChangeDecision(NotificationType.RESERVATION_APPROVED, Recipient.Owner));

    [Theory]
    [InlineData(ReservationKind.LAB)]
    [InlineData(ReservationKind.APPOINTMENT)]
    public void Rejection_notifies_the_owner(ReservationKind kind) =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.PENDING, ReservationStatus.REJECTED, kind))
            .ShouldBe(new StatusChangeDecision(NotificationType.RESERVATION_REJECTED, Recipient.Owner));

    [Theory]
    [InlineData(ReservationKind.LAB)]
    [InlineData(ReservationKind.APPOINTMENT)]
    public void Staff_cancelling_notifies_the_owner(ReservationKind kind) =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.APPROVED, ReservationStatus.CANCELLED, kind))
            .ShouldBe(new StatusChangeDecision(NotificationType.RESERVATION_CANCELLED, Recipient.Owner));

    [Fact]
    public void Maintenance_cancellation_notifies_the_owner() =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.APPROVED, ReservationStatus.CANCELLED, cause: Cause.MAINTENANCE))
            .ShouldBe(new StatusChangeDecision(NotificationType.RESERVATION_CANCELLED, Recipient.Owner));

    [Fact]
    public void Expired_request_notifies_the_owner_even_though_the_owner_is_changedBy() =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.PENDING, ReservationStatus.CANCELLED,
                changedBy: Owner, cause: Cause.EXPIRED))
            .ShouldBe(new StatusChangeDecision(NotificationType.RESERVATION_CANCELLED, Recipient.Owner));

    [Fact]
    public void Student_cancelling_their_appointment_notifies_the_host() =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.APPROVED, ReservationStatus.CANCELLED,
                ReservationKind.APPOINTMENT, changedBy: Owner))
            .ShouldBe(new StatusChangeDecision(NotificationType.RESERVATION_CANCELLED, Recipient.Host));

    [Fact]
    public void Student_cancelling_their_own_lab_reservation_notifies_nobody() =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.PENDING, ReservationStatus.CANCELLED, changedBy: Owner))
            .ShouldBeNull();

    [Theory]
    [InlineData(Cause.DAY_CANCELLED)]   // OFFICE_HOUR_CANCELLED covers it
    [InlineData(Cause.REDIRECTED)]      // APPOINTMENT_REDIRECTED covers it
    public void Cancellations_with_their_own_event_give_no_second_notification(Cause cause) =>
        NotificationRules.ForStatusChange(Change(ReservationStatus.APPROVED, ReservationStatus.CANCELLED,
                ReservationKind.APPOINTMENT, cause: cause))
            .ShouldBeNull();

    [Theory]
    [InlineData(null, ReservationStatus.PENDING, ReservationKind.LAB)]              // lab request created
    [InlineData(null, ReservationStatus.APPROVED, ReservationKind.APPOINTMENT)]     // appointment approved automatically
    [InlineData(ReservationStatus.APPROVED, ReservationStatus.CHECKED_IN, ReservationKind.LAB)]
    [InlineData(ReservationStatus.CHECKED_IN, ReservationStatus.COMPLETED, ReservationKind.LAB)]
    [InlineData(ReservationStatus.APPROVED, ReservationStatus.COMPLETED, ReservationKind.APPOINTMENT)]
    [InlineData(ReservationStatus.APPROVED, ReservationStatus.NO_SHOW, ReservationKind.LAB)]          // ADR-0008
    public void Creation_check_in_and_completion_give_no_notification(ReservationStatus? from, ReservationStatus to, ReservationKind kind) =>
        NotificationRules.ForStatusChange(Change(from, to, kind)).ShouldBeNull();
}
