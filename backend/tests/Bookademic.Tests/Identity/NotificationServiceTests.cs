using Bookademic.Identity.Domain;
using Bookademic.Identity.Persistence;
using Bookademic.Identity.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Identity;

/// <summary>US-04 FR-M1-07/08 on the service: own rows only, newest first, unreadOnly, failures are swallowed.</summary>
public class NotificationServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private readonly FakeTimeProvider _clock = new(Now);

    private NotificationService Service(IdentityDbContext db) => new(db, _clock, NullLogger<NotificationService>.Instance);

    private static async Task<User> AddUserAsync(IdentityDbContext db, string name = "Ayşe Yılmaz")
    {
        var user = User.RegisterStudent($"{Guid.NewGuid():N}@ankarabilim.edu.tr", name, Now);
        user.SetPasswordHash("hash");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static NotificationDraft Draft(Guid userId, NotificationType type = NotificationType.RESERVATION_APPROVED) =>
        new(userId, type, "text", Guid.NewGuid());

    [Fact]
    public async Task List_returns_only_the_callers_notifications_newest_first()
    {
        await using var db = IdentityTestDb.Create();
        var me = await AddUserAsync(db);
        var other = await AddUserAsync(db);
        var service = Service(db);

        await service.CreateAsync([Draft(me.Id, NotificationType.RESERVATION_APPROVED)], CancellationToken.None);
        _clock.Advance(TimeSpan.FromMinutes(5));
        await service.CreateAsync([Draft(me.Id, NotificationType.RESERVATION_CANCELLED), Draft(other.Id)], CancellationToken.None);

        var list = await service.ListAsync(me.Id, unreadOnly: false, CancellationToken.None);

        list.Select(n => n.Type).ShouldBe([NotificationType.RESERVATION_CANCELLED, NotificationType.RESERVATION_APPROVED]);
        list[0].CreatedAt.ShouldBe(Now.AddMinutes(5));
        list.ShouldAllBe(n => !n.Read);
    }

    [Fact]
    public async Task UnreadOnly_leaves_out_read_notifications()
    {
        await using var db = IdentityTestDb.Create();
        var me = await AddUserAsync(db);
        var service = Service(db);
        await service.CreateAsync([Draft(me.Id)], CancellationToken.None);

        (await service.ListAsync(me.Id, unreadOnly: true, CancellationToken.None)).Count.ShouldBe(1);

        // There is no "mark as read" endpoint in the contract yet; set the column directly.
        db.Entry(db.Notifications.Single()).Property(n => n.Read).CurrentValue = true;
        await db.SaveChangesAsync();

        (await service.ListAsync(me.Id, unreadOnly: true, CancellationToken.None)).ShouldBeEmpty();
        (await service.ListAsync(me.Id, unreadOnly: false, CancellationToken.None)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Unknown_recipients_are_skipped()
    {
        await using var db = IdentityTestDb.Create();
        var me = await AddUserAsync(db);

        var written = await Service(db).CreateAsync([Draft(me.Id), Draft(Guid.NewGuid())], CancellationToken.None);

        written.ShouldBe(1);
        db.Notifications.Single().UserId.ShouldBe(me.Id);
    }

    [Fact]
    public async Task Nothing_to_write_returns_zero()
    {
        await using var db = IdentityTestDb.Create();
        (await Service(db).CreateAsync([], CancellationToken.None)).ShouldBe(0);
        (await Service(db).CreateAsync([Draft(Guid.NewGuid())], CancellationToken.None)).ShouldBe(0);
    }

    [Fact]
    public async Task A_database_failure_is_logged_does_not_throw_and_leaves_nothing_pending()
    {
        var failing = new FailingSaveInterceptor();
        await using var db = new IdentityDbContext(new DbContextOptionsBuilder<IdentityDbContext>()
            .UseInMemoryDatabase($"identity-{Guid.NewGuid()}")
            .AddInterceptors(failing)
            .Options);
        var me = await AddUserAsync(db);
        failing.Enabled = true;   // from now on the database is "down"

        var written = await Service(db).CreateAsync([Draft(me.Id)], CancellationToken.None);

        written.ShouldBe(0);
        db.ChangeTracker.Entries<Notification>().ShouldBeEmpty();
    }

    /// <summary>Once enabled, makes every SaveChanges fail, like a lost database connection.</summary>
    private sealed class FailingSaveInterceptor : SaveChangesInterceptor
    {
        public bool Enabled { get; set; }

        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            Enabled ? throw new DbUpdateException("database is down") : ValueTask.FromResult(result);
    }

    [Fact]
    public async Task FindName_returns_the_full_name_or_null()
    {
        await using var db = IdentityTestDb.Create();
        var me = await AddUserAsync(db, "Ali Demir");

        (await Service(db).FindNameAsync(me.Id, CancellationToken.None)).ShouldBe("Ali Demir");
        (await Service(db).FindNameAsync(Guid.NewGuid(), CancellationToken.None)).ShouldBeNull();
    }
}
