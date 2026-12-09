using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// The database itself must reject overlapping active reservations (database.md §3, ADR-0001).
/// US-07 (Mirac) adds the HTTP-level concurrency test on top of this.
/// </summary>
[Collection(ApiCollection.Name)]
public class ExcludeConstraintTests(ApiFactory api)
{
    private static readonly DateTimeOffset Ten = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero); // 10:00 Istanbul

    private async Task InsertAsync(Guid resourceId, DateTimeOffset start, DateTimeOffset end,
        ReservationStatus status = ReservationStatus.PENDING)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        db.Reservations.Add(new Reservation(Guid.NewGuid(), ReservationKind.LAB, resourceId, Guid.NewGuid(),
            start, end, "integration test", status));
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task The_SQL_file_created_the_constraint()
    {
        _ = api.Services; // starts the API, which applies the SQL files
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_constraint WHERE conname = 'no_overlapping_active_reservations' AND contype = 'x'", connection);
        ((long)(await command.ExecuteScalarAsync())!).ShouldBe(1);
    }

    [Fact]
    public async Task Overlapping_active_reservation_is_rejected_with_23P01()
    {
        var device = Guid.NewGuid();
        await InsertAsync(device, Ten, Ten.AddHours(1));

        var ex = await Should.ThrowAsync<DbUpdateException>(() => InsertAsync(device, Ten.AddMinutes(30), Ten.AddHours(2)));
        ex.InnerException.ShouldBeOfType<PostgresException>().SqlState.ShouldBe(PostgresErrorCodes.ExclusionViolation);
    }

    [Fact]
    public async Task Back_to_back_reservations_do_not_conflict()
    {
        var device = Guid.NewGuid();
        await InsertAsync(device, Ten, Ten.AddHours(1));                      // 10:00–11:00
        await Should.NotThrowAsync(() => InsertAsync(device, Ten.AddHours(1), Ten.AddHours(2))); // 11:00–12:00
    }

    [Fact]
    public async Task Cancelled_reservation_does_not_block_the_time()
    {
        var device = Guid.NewGuid();
        await InsertAsync(device, Ten, Ten.AddHours(1), ReservationStatus.CANCELLED);
        await Should.NotThrowAsync(() => InsertAsync(device, Ten, Ten.AddHours(1)));
    }

    [Fact]
    public async Task Same_time_on_a_different_resource_is_fine()
    {
        await InsertAsync(Guid.NewGuid(), Ten, Ten.AddHours(1));
        await Should.NotThrowAsync(() => InsertAsync(Guid.NewGuid(), Ten, Ten.AddHours(1)));
    }
}
