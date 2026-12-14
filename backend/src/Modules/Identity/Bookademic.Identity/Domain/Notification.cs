namespace Bookademic.Identity.Domain;

/// <summary>OpenAPI <c>Notification.type</c>. Member names are the database / JSON values (CHECK ck_notifications_type).</summary>
public enum NotificationType
{
    RESERVATION_APPROVED,
    RESERVATION_REJECTED,
    RESERVATION_CANCELLED,
    OFFICE_HOUR_CANCELLED,
    APPOINTMENT_REDIRECTED,
    TRAINING_GRANTED
}

/// <summary>An in-app message to one user about a status change (table identity.notifications, US-04).</summary>
public sealed class Notification
{
    public const int MaxMessageLength = 500;

    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public NotificationType Type { get; private set; }
    public string Message { get; private set; } = "";
    public Guid? ReservationId { get; private set; }
    public bool Read { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private Notification() { } // EF Core

    public Notification(Guid userId, NotificationType type, string message, Guid? reservationId, DateTimeOffset createdAt)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        Type = type;
        // varchar(500): a long reason (up to 500 characters itself) must not make the insert fail.
        Message = message.Length <= MaxMessageLength ? message : message[..(MaxMessageLength - 1)] + "…";
        ReservationId = reservationId;
        CreatedAt = createdAt;
    }
}
