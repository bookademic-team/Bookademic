using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bookademic.IntegrationTests;

/// <summary>
/// IUnitOfWork against a real PostgreSQL: two module DbContexts in one transaction (as M4 + M2 in
/// US-18/US-20), rollback, nesting and event delivery after commit (ADR-0003, ADR-0004).
/// The second module is simulated with a test table lab.uow_probe written through LabDbContext.
/// </summary>
[Collection(ApiCollection.Name)]
public class UnitOfWorkTests(ApiFactory api) : IAsyncLifetime
{
    private static readonly DateTimeOffset Start = new(2031, 3, 3, 7, 0, 0, TimeSpan.Zero);

    public async Task InitializeAsync()
    {
        _ = api.Services; // applies the SQL files
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand("CREATE TABLE IF NOT EXISTS lab.uow_probe (id uuid PRIMARY KEY)", connection);
        await command.ExecuteNonQueryAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static Reservation NewReservation(Guid id) =>
        new(id, ReservationKind.LAB, Guid.NewGuid(), Guid.NewGuid(), Start, Start.AddHours(1), "unit of work test", ReservationStatus.PENDING);

    private async Task<bool> ExistsAsync(string table, Guid id)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString); // a different connection: sees only committed rows
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"SELECT count(*) FROM {table} WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", id);
        return (long)(await command.ExecuteScalarAsync())! == 1;
    }

    private sealed record Ctx(IUnitOfWork Uow, BookingDbContext Booking, LabDbContext Lab, IEventPublisher Events, ProbeEventRecorder Recorder);

    private static Ctx Resolve(IServiceProvider sp) => new(
        sp.GetRequiredService<IUnitOfWork>(), sp.GetRequiredService<BookingDbContext>(), sp.GetRequiredService<LabDbContext>(),
        sp.GetRequiredService<IEventPublisher>(), sp.GetRequiredService<ProbeEventRecorder>());

    private static async Task WriteBothAsync(Ctx c, Guid reservationId, Guid probeId, CancellationToken ct)
    {
        c.Booking.Reservations.Add(NewReservation(reservationId));                           // "M2"
        await c.Booking.SaveChangesAsync(ct);
        await c.Lab.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO lab.uow_probe (id) VALUES ({probeId})", ct); // "M4"
    }

    [Fact]
    public async Task Commit_saves_the_writes_of_both_modules()
    {
        await using var scope = api.CreateScope();
        var c = Resolve(scope.ServiceProvider);
        Guid reservation = Guid.NewGuid(), probe = Guid.NewGuid();

        await c.Uow.ExecuteAsync(ct => WriteBothAsync(c, reservation, probe, ct));

        (await ExistsAsync("booking.reservations", reservation)).ShouldBeTrue();
        (await ExistsAsync("lab.uow_probe", probe)).ShouldBeTrue();
    }

    [Fact]
    public async Task An_exception_rolls_back_the_writes_of_both_modules()
    {
        await using var scope = api.CreateScope();
        var c = Resolve(scope.ServiceProvider);
        Guid reservation = Guid.NewGuid(), probe = Guid.NewGuid();

        await Should.ThrowAsync<InvalidOperationException>(() => c.Uow.ExecuteAsync(async ct =>
        {
            await WriteBothAsync(c, reservation, probe, ct);
            throw new InvalidOperationException("business rule failed after both writes");
        }));

        (await ExistsAsync("booking.reservations", reservation)).ShouldBeFalse();
        (await ExistsAsync("lab.uow_probe", probe)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_database_error_in_the_second_module_rolls_back_the_first()
    {
        await using var scope = api.CreateScope();
        var c = Resolve(scope.ServiceProvider);
        Guid reservation = Guid.NewGuid(), probe = Guid.NewGuid();

        await Should.ThrowAsync<PostgresException>(() => c.Uow.ExecuteAsync(async ct =>
        {
            await WriteBothAsync(c, reservation, probe, ct);
            // same primary key again → 23505 inside the transaction
            await c.Lab.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO lab.uow_probe (id) VALUES ({probe})", ct);
        }));

        (await ExistsAsync("booking.reservations", reservation)).ShouldBeFalse();
        (await ExistsAsync("lab.uow_probe", probe)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_nested_call_joins_the_outer_transaction()
    {
        await using var scope = api.CreateScope();
        var c = Resolve(scope.ServiceProvider);
        Guid reservation = Guid.NewGuid(), probe = Guid.NewGuid();

        await Should.ThrowAsync<InvalidOperationException>(() => c.Uow.ExecuteAsync(async ct =>
        {
            await c.Uow.ExecuteAsync(inner => WriteBothAsync(c, reservation, probe, inner), ct); // inner "commit" is not a commit
            throw new InvalidOperationException("outer fails after the nested call");
        }));

        (await ExistsAsync("booking.reservations", reservation)).ShouldBeFalse();
        (await ExistsAsync("lab.uow_probe", probe)).ShouldBeFalse();
    }

    [Fact]
    public async Task Events_are_delivered_after_commit_and_never_after_rollback()
    {
        await using var scope = api.CreateScope();
        var c = Resolve(scope.ServiceProvider);
        Guid committed = Guid.NewGuid(), rolledBack = Guid.NewGuid();

        await c.Uow.ExecuteAsync(async ct =>
        {
            await c.Events.PublishAsync(new ProbeEvent(committed), ct);
            c.Recorder.HasSeen(committed).ShouldBeFalse(); // not yet: still inside the transaction
        });
        c.Recorder.HasSeen(committed).ShouldBeTrue();

        await Should.ThrowAsync<InvalidOperationException>(() => c.Uow.ExecuteAsync(async ct =>
        {
            await c.Events.PublishAsync(new ProbeEvent(rolledBack), ct);
            throw new InvalidOperationException("rollback");
        }));
        c.Recorder.HasSeen(rolledBack).ShouldBeFalse();
    }

    [Fact]
    public async Task The_contexts_work_normally_after_a_unit_of_work()
    {
        await using var scope = api.CreateScope();
        var c = Resolve(scope.ServiceProvider);
        Guid first = Guid.NewGuid(), probe = Guid.NewGuid(), afterwards = Guid.NewGuid();

        await c.Uow.ExecuteAsync(ct => WriteBothAsync(c, first, probe, ct));

        c.Booking.Reservations.Add(NewReservation(afterwards)); // outside any unit of work, same scope
        await c.Booking.SaveChangesAsync();

        (await ExistsAsync("booking.reservations", afterwards)).ShouldBeTrue();
    }
}
