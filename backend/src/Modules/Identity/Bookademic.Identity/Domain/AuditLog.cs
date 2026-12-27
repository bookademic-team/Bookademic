namespace Bookademic.Identity.Domain;

/// <summary>
/// One entry of the audit log (table identity.audit_log, FR-M1-06, SRS open point C2).
/// Written in the same transaction as the change it records; never updated or deleted.
/// </summary>
public sealed class AuditLog
{
    public const string RoleChanged = "ROLE_CHANGED";

    public long Id { get; private set; }
    public Guid ActorId { get; private set; }
    public Guid TargetUserId { get; private set; }
    public string Action { get; private set; } = "";
    public string? OldValue { get; private set; }
    public string? NewValue { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private AuditLog() { } // EF Core

    /// <summary>US-03: <paramref name="actorId"/> (an ADMIN) changed the role of <paramref name="targetUserId"/>.</summary>
    public static AuditLog ForRoleChange(Guid actorId, Guid targetUserId, string oldRole, string newRole, DateTimeOffset now) =>
        new()
        {
            ActorId = actorId,
            TargetUserId = targetUserId,
            Action = RoleChanged,
            OldValue = oldRole,
            NewValue = newRole,
            CreatedAt = now
        };
}
