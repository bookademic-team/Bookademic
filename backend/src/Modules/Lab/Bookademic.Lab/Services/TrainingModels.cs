using System.ComponentModel.DataAnnotations;
using Bookademic.Lab.Domain;

namespace Bookademic.Lab.Services;

/// <summary>Body of POST /training-authorizations (OpenAPI <c>NewTrainingAuthorization</c>).</summary>
public sealed class NewTrainingAuthorization
{
    /// <summary>A TRAINING appointment hosted by the caller. Nullable so that a missing value is a 400.</summary>
    [Required]
    public Guid? AppointmentId { get; init; }
}

/// <summary>Response body (OpenAPI <c>TrainingAuthorization</c>).</summary>
public sealed record TrainingAuthorizationDto(
    Guid Id,
    Guid StudentId,
    string DeviceCategory,
    Guid GrantedBy,
    Guid AppointmentId,
    DateOnly ValidUntil)
{
    public static TrainingAuthorizationDto From(TrainingAuthorization t) =>
        new(t.Id, t.StudentId, t.DeviceCategory, t.GrantedBy, t.AppointmentId, t.ValidUntil);
}
