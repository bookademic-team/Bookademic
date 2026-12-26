using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Events;
using Bookademic.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// US-07 (#11), FR-M2-04, NFR-REL-01: no double booking under concurrent requests.
///
/// C1–C3 run the second layer of the conflict engine (the EXCLUDE constraint, SQLSTATE 23P01) deterministically:
/// another transaction holds an overlapping row that is not committed yet. Under READ COMMITTED the engine's first
/// SELECT does not see that row, so the engine goes on to INSERT, and the constraint makes the INSERT wait for the
/// other transaction. Commit → the INSERT fails with 23P01 → 409 SLOT_UNAVAILABLE. Rollback → the INSERT succeeds.
/// The test waits until PostgreSQL reports the engine as blocked by the holder, so the 409 can only come from the constraint.
///
/// C4–C5 are the NFR-REL-01 measurement: 20 parallel requests, exactly one wins, and an SQL check finds no overlap.
/// </summary>
[Collection(ApiCollection.Name)]
public class ConcurrencyTests(ApiFactory api)
{
    private const string Url = "/api/v1/reservations";
    private static readonly DateTimeOffset Ten = BookingTestData.Tomorrow10;
    private static readonly TimeSpan LockTimeout = TimeSpan.FromSeconds(15);
    private readonly BookingTestData _data = new(api);

    /// <summary>An open transaction on its own connection that holds an uncommitted PENDING row.</summary>
    private sealed class UncommittedReservation : IAsyncDisposable
    {
        private readonly NpgsqlConnection _connection;
        private readonly NpgsqlTransaction _transaction;

        private UncommittedReservation(NpgsqlConnection connection, NpgsqlTransaction transaction, int backendPid)
        {
            _connection = connection;
            _transaction = transaction;
            BackendPid = backendPid;
        }

        public int BackendPid { get; }

        public static async Task<UncommittedReservation> BeginAsync(string connectionString, Guid resourceId,
            DateTimeOffset start, DateTimeOffset end)
        {
            var connection = new NpgsqlConnection(connectionString);
            await connection.OpenAsync();
            var transaction = await connection.BeginTransactionAsync();

            await using (var pid = new NpgsqlCommand("SELECT pg_backend_pid()", connection, transaction))
            {
                var backendPid = (int)(await pid.ExecuteScalarAsync())!;

                await using var insert = new NpgsqlCommand("""
                    INSERT INTO booking.reservations (id, kind, resource_id, owner_id, period, purpose, status)
                    VALUES (@id, 'LAB', @resource, @owner, tstzrange(@start, @end, '[)'), 'holder', 'PENDING')
                    """, connection, transaction);
                insert.Parameters.AddWithValue("id", Guid.NewGuid());
                insert.Parameters.AddWithValue("resource", resourceId);
                insert.Parameters.AddWithValue("owner", Guid.NewGuid());
                insert.Parameters.AddWithValue("start", start.UtcDateTime);
                insert.Parameters.AddWithValue("end", end.UtcDateTime);
                await insert.ExecuteNonQueryAsync();

                return new UncommittedReservation(connection, transaction, backendPid);
            }
        }

        public Task CommitAsync() => _transaction.CommitAsync();
        public Task RollbackAsync() => _transaction.RollbackAsync();

        public async ValueTask DisposeAsync()
        {
            await _transaction.DisposeAsync(); // rolls back if still open
            await _connection.DisposeAsync();
        }
    }

    /// <summary>Waits until some backend is blocked by <paramref name="holderPid"/> (here: the engine's INSERT).</summary>
    private async Task WaitUntilBlockedByAsync(int holderPid, Task engineCall)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE @holder = ANY(pg_blocking_pids(pid))", connection);
        command.Parameters.AddWithValue("holder", holderPid);

        var deadline = DateTime.UtcNow + LockTimeout;
        while (DateTime.UtcNow < deadline)
        {
            // If the engine finished, it did not wait for the holder: its SELECT saw the row or the test setup is wrong.
            if (engineCall.IsCompleted)
            {
                await engineCall; // surfaces the exception, if any
                throw new ShouldAssertException("The engine finished without waiting for the uncommitted overlapping row.");
            }
            if ((long)(await command.ExecuteScalarAsync())! > 0)
                return;
            await Task.Delay(25);
        }
        throw new TimeoutException($"The engine was not blocked by backend {holderPid} within {LockTimeout.TotalSeconds} s.");
    }

    // ---- C1–C3: the 23P01 path, deterministic --------------------------------------------------------

    [Fact]
    public async Task Insert_blocked_by_an_uncommitted_overlap_gets_409_from_the_constraint()
    {
        var resourceId = await _data.NewResourceAsync();
        var studentId = await _data.NewEligibleStudentAsync();
        await using var holder = await UncommittedReservation.BeginAsync(api.ConnectionString, resourceId, Ten, Ten.AddHours(1));

        await using var scope = api.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
        var create = engine.CreateAsync(BookingTestData.LabRequest(resourceId, studentId, Ten.AddMinutes(30), Ten.AddMinutes(90)));

        await WaitUntilBlockedByAsync(holder.BackendPid, create); // the first SELECT has passed, the INSERT is waiting
        await holder.CommitAsync();

        var ex = await Should.ThrowAsync<DomainException>(() => create);
        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.SlotUnavailable);

        (await _data.CountReservationsAsync(resourceId)).ShouldBe(1);   // only the holder's row
        (await _data.CountHistoryRowsAsync(resourceId)).ShouldBe(0);    // the engine wrote no history row either
        (await _data.CountOverlappingActivePairsAsync(resourceId)).ShouldBe(0);
    }

    [Fact]
    public async Task Insert_waits_and_succeeds_when_the_overlapping_transaction_rolls_back()
    {
        var resourceId = await _data.NewResourceAsync();
        var studentId = await _data.NewEligibleStudentAsync();
        await using var holder = await UncommittedReservation.BeginAsync(api.ConnectionString, resourceId, Ten, Ten.AddHours(1));

        await using var scope = api.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
        var create = engine.CreateAsync(BookingTestData.LabRequest(resourceId, studentId, Ten.AddMinutes(30), Ten.AddMinutes(90)));

        await WaitUntilBlockedByAsync(holder.BackendPid, create);
        await holder.RollbackAsync();

        var created = await create;
        created.Status.ShouldBe(ReservationStatus.PENDING);
        created.OwnerId.ShouldBe(studentId);
        (await _data.CountReservationsAsync(resourceId)).ShouldBe(1);   // only the engine's row
        (await _data.CountHistoryRowsAsync(resourceId)).ShouldBe(1);    // null → PENDING
    }

    [Fact]
    public async Task After_a_23P01_the_same_scope_can_create_another_reservation()
    {
        // The engine detaches the failed entities; otherwise the next SaveChanges would try to insert them again.
        var busy = await _data.NewResourceAsync();
        var free = await _data.NewResourceAsync();
        var studentId = await _data.NewEligibleStudentAsync();
        await using var holder = await UncommittedReservation.BeginAsync(api.ConnectionString, busy, Ten, Ten.AddHours(1));

        await using var scope = api.CreateScope();
        var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
        var lost = engine.CreateAsync(BookingTestData.LabRequest(busy, studentId, Ten, Ten.AddHours(1)));
        await WaitUntilBlockedByAsync(holder.BackendPid, lost);
        await holder.CommitAsync();
        (await Should.ThrowAsync<DomainException>(() => lost)).Code.ShouldBe(ErrorCodes.SlotUnavailable);

        var created = await engine.CreateAsync(BookingTestData.LabRequest(free, studentId, Ten, Ten.AddHours(1)));

        created.ResourceId.ShouldBe(free);
        (await _data.CountReservationsAsync(busy)).ShouldBe(1);
        (await _data.CountReservationsAsync(free)).ShouldBe(1);
        (await _data.CountHistoryRowsAsync(free)).ShouldBe(1);
    }

    [Fact]
    public async Task A_deadlock_between_parallel_inserts_is_409_too()
    {
        // Which request PostgreSQL cancels in a real deadlock depends on timing, so the error is raised here on purpose.
        // EF Core with Npgsql puts two exceptions around the PostgresException of SQLSTATE 40P01.
        var resourceId = await _data.NewResourceAsync();
        var deadlock = new InvalidOperationException("transient failure",
            new DbUpdateException("save failed", DatabaseError(PostgresErrorCodes.DeadlockDetected)));

        var ex = await Should.ThrowAsync<DomainException>(() => CreateWithFailingSaveAsync(resourceId, deadlock));

        ex.Status.ShouldBe(409);
        ex.Code.ShouldBe(ErrorCodes.SlotUnavailable);
        (await _data.CountReservationsAsync(resourceId)).ShouldBe(0);
    }

    [Fact]
    public async Task Other_errors_while_saving_are_not_reported_as_a_taken_slot()
    {
        var resourceId = await _data.NewResourceAsync();
        var otherDatabaseError = new DbUpdateException("save failed", DatabaseError(PostgresErrorCodes.NotNullViolation));
        var noDatabaseError = new DbUpdateException("save failed");

        (await Should.ThrowAsync<DbUpdateException>(() => CreateWithFailingSaveAsync(resourceId, otherDatabaseError)))
            .ShouldBeSameAs(otherDatabaseError);
        (await Should.ThrowAsync<DbUpdateException>(() => CreateWithFailingSaveAsync(resourceId, noDatabaseError)))
            .ShouldBeSameAs(noDatabaseError);
    }

    private static PostgresException DatabaseError(string sqlState) => new("test error", "ERROR", "ERROR", sqlState);

    /// <summary>Creates a reservation with an engine whose SaveChanges always fails with <paramref name="error"/>.</summary>
    private async Task CreateWithFailingSaveAsync(Guid resourceId, Exception error)
    {
        var options = new DbContextOptionsBuilder<BookingDbContext>()
            .UseNpgsql(api.ConnectionString)
            .AddInterceptors(new FailingSave(error))
            .Options;
        await using var db = new BookingDbContext(options);
        await using var scope = api.CreateScope();
        var engine = new BookingEngine(db, [], scope.ServiceProvider.GetRequiredService<IEventPublisher>(), TimeProvider.System);

        await engine.CreateAsync(BookingTestData.LabRequest(resourceId, Guid.NewGuid(), Ten, Ten.AddHours(1)));
    }

    private sealed class FailingSave(Exception error) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
            InterceptionResult<int> result, CancellationToken cancellationToken = default) => throw error;
    }

    // ---- C4–C5: NFR-REL-01, 20 parallel requests ------------------------------------------------------

    [Fact]
    public async Task Twenty_parallel_POSTs_for_the_same_interval_give_one_201_and_nineteen_409()
    {
        const int requests = 20;
        var resourceId = await _data.NewResourceAsync();
        var clients = new List<HttpClient>();
        for (var i = 0; i < requests; i++)
            clients.Add(api.CreateClientAs(Roles.Student, await _data.NewEligibleStudentAsync()));

        // All requests wait at the same gate, so they reach the server together.
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = clients.Select(async client =>
        {
            await gate.Task;
            return await client.PostAsJsonAsync(Url, new { resourceId, startsAt = Ten, endsAt = Ten.AddHours(1), purpose = "NFR-REL-01" });
        }).ToList();
        gate.SetResult();
        var responses = await Task.WhenAll(tasks);

        responses.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        responses.Count(r => r.StatusCode == HttpStatusCode.Conflict).ShouldBe(requests - 1);
        foreach (var loser in responses.Where(r => r.StatusCode == HttpStatusCode.Conflict))
        {
            loser.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json"); // NFR-REL-03
            using var body = JsonDocument.Parse(await loser.Content.ReadAsStringAsync());
            body.RootElement.GetProperty("code").GetString().ShouldBe("SLOT_UNAVAILABLE");
        }

        // SQL check (NFR-REL-01 measurement method)
        (await _data.CountOverlappingActivePairsAsync(resourceId)).ShouldBe(0);
        (await _data.CountReservationsAsync(resourceId)).ShouldBe(1);
        (await _data.CountHistoryRowsAsync(resourceId)).ShouldBe(1);
    }

    [Fact]
    public async Task Twenty_parallel_engine_calls_with_shifted_overlapping_intervals_leave_no_overlap()
    {
        // 10:00+i min – 11:00+i min for i = 0..19: every pair overlaps, but no two intervals are identical.
        const int requests = 20;
        var resourceId = await _data.NewResourceAsync();
        var students = new List<Guid>();
        for (var i = 0; i < requests; i++)
            students.Add(await _data.NewEligibleStudentAsync());

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tasks = students.Select(async (studentId, i) =>
        {
            await gate.Task;
            await using var scope = api.CreateScope(); // one scope = one DbContext and connection per request, as in the API
            var engine = scope.ServiceProvider.GetRequiredService<IBookingEngine>();
            try
            {
                await engine.CreateAsync(BookingTestData.LabRequest(resourceId, studentId, Ten.AddMinutes(i), Ten.AddMinutes(60 + i)));
                return (Ok: true, Code: (string?)null);
            }
            catch (DomainException e)
            {
                return (Ok: false, Code: e.Code);
            }
        }).ToList();
        gate.SetResult();
        var results = await Task.WhenAll(tasks);

        results.Count(r => r.Ok).ShouldBe(1);
        results.Where(r => !r.Ok).ShouldAllBe(r => r.Code == ErrorCodes.SlotUnavailable);
        (await _data.CountOverlappingActivePairsAsync(resourceId)).ShouldBe(0);
        (await _data.CountReservationsAsync(resourceId)).ShouldBe(1);
    }
}
