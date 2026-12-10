using System.ComponentModel.DataAnnotations;
using Bookademic.Lab.Domain;

namespace Bookademic.Lab.Services;

/// <summary>
/// Body of POST /lab-approvals (OpenAPI <c>NewLabApproval</c>).
/// With [ApiController], a missing field or a too long category becomes 400 VALIDATION_ERROR before the service runs.
/// The fields are nullable so that a missing value is a 400 instead of silently becoming Guid.Empty or year 0001.
/// </summary>
public sealed class NewLabApproval
{
    [Required]
    public Guid? AppointmentId { get; init; }

    /// <summary>Same text as lab.resources.category (US-11), because US-06 compares them exactly.</summary>
    [Required, StringLength(60)]
    public string? DeviceCategory { get; init; }

    [Required]
    public DateOnly? ExpiresOn { get; init; }
}

/// <summary>Response body (OpenAPI <c>LabApproval</c>). <c>Active</c> is computed for the Istanbul date, never stored.</summary>
public sealed record LabApprovalDto(
    Guid Id,
    Guid StudentId,
    Guid InstructorId,
    Guid AppointmentId,
    string DeviceCategory,
    DateOnly ExpiresOn,
    bool Active,
    DateTimeOffset CreatedAt)
{
    public static LabApprovalDto From(LabApproval a, DateOnly today) =>
        new(a.Id, a.StudentId, a.InstructorId, a.AppointmentId, a.DeviceCategory, a.ExpiresOn, a.IsActiveOn(today),
            new DateTimeOffset(DateTime.SpecifyKind(a.CreatedAt, DateTimeKind.Utc)));
}
