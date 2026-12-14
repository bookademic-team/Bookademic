using Bookademic.Identity.Domain;

namespace Bookademic.Identity.Contracts;

/// <summary>OpenAPI <c>Notification</c> (v0.2.3).</summary>
public sealed record NotificationDto(
    Guid Id,
    NotificationType Type,
    string Message,
    Guid? ReservationId,
    DateTimeOffset CreatedAt,
    bool Read)
{
    public static NotificationDto From(Notification n) =>
        new(n.Id, n.Type, n.Message, n.ReservationId, n.CreatedAt, n.Read);
}
