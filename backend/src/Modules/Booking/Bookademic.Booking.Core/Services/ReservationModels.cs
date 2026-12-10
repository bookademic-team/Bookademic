using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;

namespace Bookademic.Booking.Core.Services;

/// <summary>
/// Body of POST /reservations (OpenAPI <c>NewReservation</c>).
/// With [ApiController], a missing field or a too long purpose becomes 400 VALIDATION_ERROR before the engine runs.
/// The fields are nullable so that a missing value is a 400 instead of silently becoming Guid.Empty or year 0001.
/// </summary>
public sealed class NewReservation
{
    [Required]
    public Guid? ResourceId { get; init; }

    [Required]
    public DateTimeOffset? StartsAt { get; init; }

    [Required]
    public DateTimeOffset? EndsAt { get; init; }

    [StringLength(500)]
    public string? Purpose { get; init; }
}

/// <summary>Response body (OpenAPI <c>Reservation</c>).</summary>
public sealed record ReservationDto(
    Guid Id,
    ReservationKind Kind,
    Guid ResourceId,
    Guid OwnerId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    string? Purpose,
    ReservationStatus Status,
    DateTimeOffset CreatedAt)
{
    public static ReservationDto From(ReservationSnapshot r) =>
        new(r.Id, r.Kind, r.ResourceId, r.OwnerId, r.StartsAt, r.EndsAt, r.Purpose, r.Status, r.CreatedAt);
}
