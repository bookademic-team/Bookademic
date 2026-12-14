namespace Bookademic.OfficeHours.Domain;

/// <summary>
/// office_hours.appointments (US-18): the topic and the slot of an appointment.
/// The id is the id of the M2 reservation behind it; status and times live in booking.reservations.
/// </summary>
public sealed class Appointment
{
    private Appointment() { } // EF Core

    public Appointment(Guid id, Guid slotId, Guid hostId, Guid studentId, string topic, Guid? relatedReservationId = null)
    {
        Id = id;
        SlotId = slotId;
        HostId = hostId;
        StudentId = studentId;
        Topic = topic;
        RelatedReservationId = relatedReservationId;
    }

    public Guid Id { get; private set; }
    public Guid SlotId { get; private set; }
    public Guid HostId { get; private set; }
    public Guid StudentId { get; private set; }
    public string Topic { get; private set; } = "";
    public Guid? RelatedReservationId { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
}
