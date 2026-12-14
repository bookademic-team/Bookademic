namespace Bookademic.Lab.Domain;

/// <summary>
/// lab.lab_approvals: an instructor's permission for a student to use one device category until <see cref="ExpiresOn"/>.
/// Table: Persistence/Sql/002 (US-06 Mürsel). Rows are created by US-13 (Melih); US-06 only reads them.
/// </summary>
public sealed class LabApproval
{
    private LabApproval() { } // EF Core

    public LabApproval(Guid id, Guid studentId, Guid instructorId, Guid appointmentId, string deviceCategory, DateOnly expiresOn)
    {
        Id = id;
        StudentId = studentId;
        InstructorId = instructorId;
        AppointmentId = appointmentId;
        DeviceCategory = deviceCategory.Trim();
        ExpiresOn = expiresOn;
    }

    public Guid Id { get; private set; }
    public Guid StudentId { get; private set; }
    public Guid InstructorId { get; private set; }
    public Guid AppointmentId { get; private set; }
    public string DeviceCategory { get; private set; } = "";
    public DateOnly ExpiresOn { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>OpenAPI LabApproval.active: valid on the whole expiry day (database.md §2.3).</summary>
    public bool IsActiveOn(DateOnly today) => ExpiresOn >= today;
}
