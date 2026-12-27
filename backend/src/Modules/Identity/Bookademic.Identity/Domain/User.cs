using Bookademic.SharedKernel.Security;

namespace Bookademic.Identity.Domain;

/// <summary>An account of any role (table identity.users). Self-registration creates only students (US-01).</summary>
public sealed class User
{
    public Guid Id { get; private set; }
    public string Email { get; private set; } = "";
    public string FullName { get; private set; } = "";
    public string PasswordHash { get; private set; } = "";
    public string Role { get; private set; } = Roles.Student;
    public DateTimeOffset CreatedAt { get; private set; }

    private User() { } // EF Core

    private User(Guid id, string email, string fullName, string role, DateTimeOffset createdAt)
    {
        Id = id;
        Email = email;
        FullName = fullName;
        Role = role;
        CreatedAt = createdAt;
    }

    /// <summary>A new STUDENT account. The password hash is set right after, because the hasher needs the user.</summary>
    public static User RegisterStudent(string email, string fullName, DateTimeOffset now) =>
        new(Guid.NewGuid(), NormalizeEmail(email), fullName.Trim(), Roles.Student, now);

    public void SetPasswordHash(string hash) => PasswordHash = hash;

    /// <summary>US-03: an admin gives this account another role. The caller checks that the role is one of <see cref="Roles.All"/>.</summary>
    public void ChangeRole(string role) => Role = role;

    /// <summary>E-mails are stored trimmed and in lower case (CHECK ck_users_email_lower, UNIQUE on lower(email)).</summary>
    public static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();
}
