namespace Bookademic.Lab.Domain;

/// <summary>
/// lab.training_authorizations: a research assistant's confirmation that a student completed the training
/// for one device category. Table: Persistence/Sql/002 (US-06 Mürsel). Rows are created by US-14 (Melih); US-06 only reads them.
/// </summary>
public sealed class TrainingAuthorization
{
    private TrainingAuthorization() { } // EF Core

    public TrainingAuthorization(Guid id, Guid studentId, string deviceCategory, Guid grantedBy, Guid appointmentId, DateOnly validUntil)
    {
        Id = id;
        StudentId = studentId;
        DeviceCategory = deviceCategory.Trim();
        GrantedBy = grantedBy;
        AppointmentId = appointmentId;
        ValidUntil = validUntil;
    }

    public Guid Id { get; private set; }
    public Guid StudentId { get; private set; }
    public string DeviceCategory { get; private set; } = "";
    public Guid GrantedBy { get; private set; }
    public Guid AppointmentId { get; private set; }
    public DateOnly ValidUntil { get; private set; }
    public DateTime CreatedAt { get; private set; }

    /// <summary>Valid until the end of the semester, including that day.</summary>
    public bool IsValidOn(DateOnly today) => ValidUntil >= today;
}
