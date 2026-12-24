using Bookademic.Identity.Contracts;
using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Identity;

/// <summary>US-03 (#7) acceptance criteria on the service (FR-M1-05, FR-M1-06). The ADMIN-only rule is tested in the integration tests.</summary>
public class RoleAssignmentServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid AdminId = Guid.NewGuid();

    private static RoleAssignmentService Service(IdentityDbContext db) => new(db, new FakeTimeProvider(Now));

    private static async Task<User> AddUserAsync(IdentityDbContext db, string name = "Ayşe Yılmaz", string role = Roles.Student,
        string? email = null)
    {
        var user = User.RegisterStudent(email ?? $"{Guid.NewGuid():N}@ankarabilim.edu.tr", name, Now.AddDays(-1));
        user.SetPasswordHash("hash");
        user.ChangeRole(role);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    [Fact]
    public async Task Changing_the_role_saves_it_and_returns_the_user()
    {
        await using var db = IdentityTestDb.Create();
        var user = await AddUserAsync(db);

        var dto = await Service(db).AssignAsync(AdminId, user.Id, new RoleUpdate(Roles.Instructor), CancellationToken.None);

        dto.Id.ShouldBe(user.Id);
        dto.Role.ShouldBe(Roles.Instructor);
        (await db.Users.AsNoTracking().SingleAsync()).Role.ShouldBe(Roles.Instructor);
    }

    [Fact]
    public async Task Every_change_writes_one_audit_entry_with_actor_old_and_new_role_and_time()
    {
        await using var db = IdentityTestDb.Create();
        var user = await AddUserAsync(db);

        await Service(db).AssignAsync(AdminId, user.Id, new RoleUpdate(Roles.ResearchAssistant), CancellationToken.None);

        var entry = await db.AuditLog.SingleAsync();
        entry.ActorId.ShouldBe(AdminId);
        entry.TargetUserId.ShouldBe(user.Id);
        entry.Action.ShouldBe(AuditLog.RoleChanged);
        entry.OldValue.ShouldBe(Roles.Student);
        entry.NewValue.ShouldBe(Roles.ResearchAssistant);
        entry.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public async Task Two_changes_write_two_entries_in_order()
    {
        await using var db = IdentityTestDb.Create();
        var user = await AddUserAsync(db);
        var service = Service(db);

        await service.AssignAsync(AdminId, user.Id, new RoleUpdate(Roles.Instructor), CancellationToken.None);
        await service.AssignAsync(AdminId, user.Id, new RoleUpdate(Roles.Secretary), CancellationToken.None);

        var entries = await db.AuditLog.OrderBy(a => a.Id).ToListAsync();
        entries.Select(e => (e.OldValue, e.NewValue)).ShouldBe(
            [(Roles.Student, Roles.Instructor), (Roles.Instructor, Roles.Secretary)]);
    }

    [Fact]
    public async Task The_same_role_again_changes_nothing_and_writes_no_audit_entry()
    {
        await using var db = IdentityTestDb.Create();
        var user = await AddUserAsync(db, role: Roles.Instructor);

        var dto = await Service(db).AssignAsync(AdminId, user.Id, new RoleUpdate(Roles.Instructor), CancellationToken.None);

        dto.Role.ShouldBe(Roles.Instructor);
        (await db.AuditLog.CountAsync()).ShouldBe(0);
    }

    [Theory]
    [InlineData("TEACHER")]
    [InlineData("admin")]
    [InlineData("")]
    [InlineData(null)]
    public async Task A_role_outside_the_enum_is_400_VALIDATION_ERROR(string? role)
    {
        await using var db = IdentityTestDb.Create();
        var user = await AddUserAsync(db);

        var e = await Should.ThrowAsync<DomainException>(() =>
            Service(db).AssignAsync(AdminId, user.Id, new RoleUpdate(role), CancellationToken.None));

        e.Status.ShouldBe(400);
        e.Code.ShouldBe(ErrorCodes.ValidationError);
        (await db.AuditLog.CountAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task An_unknown_user_is_404_NOT_FOUND()
    {
        await using var db = IdentityTestDb.Create();

        var e = await Should.ThrowAsync<DomainException>(() =>
            Service(db).AssignAsync(AdminId, Guid.NewGuid(), new RoleUpdate(Roles.Instructor), CancellationToken.None));

        e.Status.ShouldBe(404);
        e.Code.ShouldBe(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task An_admin_cannot_change_their_own_role_400()
    {
        await using var db = IdentityTestDb.Create();
        var admin = await AddUserAsync(db, role: Roles.Admin);

        var e = await Should.ThrowAsync<DomainException>(() =>
            Service(db).AssignAsync(admin.Id, admin.Id, new RoleUpdate(Roles.Student), CancellationToken.None));

        e.Status.ShouldBe(400);
        (await db.Users.AsNoTracking().SingleAsync()).Role.ShouldBe(Roles.Admin);
    }

    [Fact]
    public async Task The_list_is_ordered_by_name_and_search_matches_name_or_email()
    {
        await using var db = IdentityTestDb.Create();
        await AddUserAsync(db, "Zeynep Kaya", email: "zeynep.kaya@ankarabilim.edu.tr");
        await AddUserAsync(db, "Ali Demir", email: "ali.demir@ankarabilim.edu.tr");
        await AddUserAsync(db, "Mert Kaya", email: "m.k@ankarabilim.edu.tr");
        var service = Service(db);

        (await service.ListAsync(null, CancellationToken.None)).Select(u => u.FullName)
            .ShouldBe(["Ali Demir", "Mert Kaya", "Zeynep Kaya"]);
        (await service.ListAsync("  KAYA ", CancellationToken.None)).Select(u => u.FullName)
            .ShouldBe(["Mert Kaya", "Zeynep Kaya"]);
        (await service.ListAsync("ali.demir@", CancellationToken.None)).Single().FullName.ShouldBe("Ali Demir");
    }
}
