namespace Bookademic.Lab.Contracts;

/// <summary>Published by M3 when a training authorization is created (US-14). M1 notifies the approving instructors (US-04). ADR-0003.</summary>
public sealed record TrainingGranted(
    Guid TrainingAuthorizationId,
    Guid StudentId,
    string DeviceCategory,
    Guid GrantedBy,
    IReadOnlyList<Guid> ApprovingInstructorIds,
    DateTimeOffset OccurredAt);
