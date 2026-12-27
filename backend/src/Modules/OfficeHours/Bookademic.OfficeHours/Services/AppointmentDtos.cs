using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.OfficeHours.Contracts;

namespace Bookademic.OfficeHours.Services;

/// <summary>OpenAPI NewAppointment (POST /appointments body). Missing fields → 400 VALIDATION_ERROR.</summary>
public sealed class NewAppointment
{
    public const int TopicMin = 10;
    public const int TopicMax = 500;

    [Required] public Guid? SlotId { get; init; }

    /// <summary>10–500 characters after trimming; whitespace-only is rejected in the service.</summary>
    [Required, StringLength(TopicMax, MinimumLength = TopicMin)]
    public string Topic { get; init; } = "";

    /// <summary>US-22: the student's own APPROVED or CHECKED_IN lab reservation this help appointment is about (optional).</summary>
    public Guid? RelatedReservationId { get; init; }
}

/// <summary>OpenAPI Appointment. Status, startsAt and endsAt come from the M2 reservation (same id).</summary>
public sealed record AppointmentDto(
    Guid Id,
    Guid SlotId,
    Guid ScheduleId,
    ScheduleType ScheduleType,
    Guid HostId,
    Guid StudentId,
    string Topic,
    string Location,
    Guid? RelatedReservationId,
    DateTimeOffset StartsAt,
    DateTimeOffset EndsAt,
    ReservationStatus Status);
