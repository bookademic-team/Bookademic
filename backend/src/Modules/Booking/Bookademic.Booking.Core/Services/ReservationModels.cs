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

/// <summary>Query string of GET /reservations (US-08 approval queue: ?kind=LAB&amp;status=PENDING).</summary>
public sealed class ReservationFilter
{
    public ReservationKind? Kind { get; init; }
    public ReservationStatus? Status { get; init; }
    public DateTimeOffset? From { get; init; }
    public DateTimeOffset? To { get; init; }
}

/// <summary>Body of POST /reservations/{id}/reject (OpenAPI <c>ReasonRequest</c>): 5–500 characters, else 400 VALIDATION_ERROR.</summary>
public sealed class ReasonRequest
{
    [Required, StringLength(500, MinimumLength = 5)]
    public string? Reason { get; init; }
}

/// <summary>One row of GET /reservations/{id}/history (OpenAPI <c>StatusChange</c>); From is null for the creation. (Of, not From: From is a property here.)</summary>
public sealed record StatusChangeDto(
    ReservationStatus? From,
    ReservationStatus To,
    Guid ChangedBy,
    DateTimeOffset ChangedAt,
    string? Reason)
{
    public static StatusChangeDto Of(Domain.StatusChange s) =>
        new(s.FromStatus, s.ToStatus, s.ChangedBy, new DateTimeOffset(DateTime.SpecifyKind(s.ChangedAt, DateTimeKind.Utc)), s.Reason);
}
