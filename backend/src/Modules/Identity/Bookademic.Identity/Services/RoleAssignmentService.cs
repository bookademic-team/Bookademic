using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Identity.Services;

/// <summary>
/// US-03 (#7): an ADMIN lists the accounts and changes a user's role (FR-M1-05); every change is written to
/// identity.audit_log in the same transaction (FR-M1-06). The ADMIN-only check is on the controller.
/// </summary>
public sealed class RoleAssignmentService(IdentityDbContext db, TimeProvider clock)
{
    public const int MaxListSize = 200;

    /// <summary>GET /admin/users: accounts ordered by name; <paramref name="search"/> matches name or e-mail.</summary>
    public async Task<IReadOnlyList<UserDto>> ListAsync(string? search, CancellationToken ct)
    {
        var query = db.Users.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(u => u.Email.Contains(term) || u.FullName.ToLower().Contains(term));
        }

        var users = await query.OrderBy(u => u.FullName).ThenBy(u => u.Email).Take(MaxListSize).ToListAsync(ct);
        return users.Select(UserDto.From).ToList();
    }

    /// <summary>
    /// PUT /admin/users/{userId}/role. 400 for a role outside the enum or for the admin's own account,
    /// 404 for an unknown user. Setting the role the user already has changes nothing and writes no audit entry.
    /// </summary>
    public async Task<UserDto> AssignAsync(Guid actorId, Guid userId, RoleUpdate request, CancellationToken ct)
    {
        var role = request.Role?.Trim() ?? "";
        if (!Roles.All.Contains(role))
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                $"role must be one of {string.Join(", ", Roles.All)}.");

        // An admin cannot change their own role: this keeps at least one ADMIN (the caller) in the system.
        if (userId == actorId)
            throw DomainException.BadRequest(ErrorCodes.ValidationError, "You cannot change your own role.");

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == userId, ct)
                   ?? throw DomainException.NotFound("User not found.");

        if (user.Role == role)
            return UserDto.From(user);

        db.AuditLog.Add(AuditLog.ForRoleChange(actorId, user.Id, user.Role, role, clock.GetUtcNow()));
        user.ChangeRole(role);
        await db.SaveChangesAsync(ct);   // one SaveChanges = one transaction: the role and its audit entry together

        return UserDto.From(user);
    }
}
