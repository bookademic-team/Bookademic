using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Bookademic.IntegrationTests.Booking;
using Bookademic.SharedKernel.Security;
using Npgsql;

namespace Bookademic.IntegrationTests.Lab;

/// <summary>
/// US-06 and US-16 at the same moment: a device in maintenance never keeps a future reservation.
/// Each test plays one side with an open transaction that holds the lock of ResourceLock, waits until PostgreSQL reports
/// the API as blocked by it, and then commits, so the order of the two sides is always the same.
/// </summary>
[Collection(ApiCollection.Name)]
public class MaintenanceConcurrencyTests(ApiFactory api)
{
    private static readonly DateTimeOffset Ten = BookingTestData.Tomorrow10;
    private readonly BookingTestData _data = new(api);

    [Fact]
    public async Task A_reservation_waits_for_a_starting_maintenance_and_gets_409()
    {
        var resourceId = await _data.NewResourceAsync();
        var studentId = await _data.NewEligibleStudentAsync();
        await using var connection = await OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, transaction, resourceId, """
            SELECT pg_advisory_xact_lock(hashtextextended('lab.maintenance:' || @resource::text, 0));
            UPDATE lab.resources SET status = 'MAINTENANCE', maintenance_reason = 'Calibration' WHERE id = @resource;
            """);

        var reserve = api.CreateClientAs(Roles.Student, studentId).PostAsJsonAsync("/api/v1/reservations",
            new { resourceId, startsAt = Ten, endsAt = Ten.AddHours(1), purpose = "Thesis measurements" });
        await WaitUntilBlockedByAsync(connection.ProcessID, reserve);
        await transaction.CommitAsync();

        var response = await reserve;
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await JsonOf(response)).GetProperty("code").GetString().ShouldBe("RESOURCE_IN_MAINTENANCE");
        (await _data.CountReservationsAsync(resourceId)).ShouldBe(0);
    }

    [Fact]
    public async Task Maintenance_waits_for_a_reservation_that_is_being_created_and_cancels_it()
    {
        var resourceId = await _data.NewResourceAsync();
        await using var connection = await OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await ExecuteAsync(connection, transaction, resourceId, """
            SELECT pg_advisory_xact_lock_shared(hashtextextended('lab.maintenance:' || @resource::text, 0));
            INSERT INTO booking.reservations (id, kind, resource_id, owner_id, period, purpose, status)
            VALUES (gen_random_uuid(), 'LAB', @resource, @owner, tstzrange(@start, @end, '[)'), 'being created', 'PENDING');
            """, ("owner", await NewUserAsync()), ("start", Ten.UtcDateTime), ("end", Ten.AddHours(1).UtcDateTime));

        var maintenance = api.CreateClientAs(Roles.ResearchAssistant).PostAsJsonAsync(
            $"/api/v1/resources/{resourceId}/maintenance", new { reason = "Calibration of the probe" });
        await WaitUntilBlockedByAsync(connection.ProcessID, maintenance);
        await transaction.CommitAsync();

        var response = await maintenance;
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await JsonOf(response)).GetProperty("cancelledReservations").GetInt32().ShouldBe(1);
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.Clone();
    }

    /// <summary>A real account, because the owner of a cancelled reservation gets a notification (US-04).</summary>
    private async Task<Guid> NewUserAsync()
    {
        var response = await api.CreateClient().PostAsJsonAsync("/api/v1/auth/register", new
        {
            email = $"maint-race-{Guid.NewGuid():N}@ankarabilim.edu.tr",
            password = "CorrectHorse42!",
            fullName = "Ayşe Yılmaz"
        });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await JsonOf(response)).GetProperty("id").GetGuid();
    }

    private async Task<NpgsqlConnection> OpenConnectionAsync()
    {
        var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Guid resourceId,
        string sql, params (string Name, object Value)[] parameters)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("resource", resourceId);
        foreach (var (name, value) in parameters)
            command.Parameters.AddWithValue(name, value);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Waits until some backend is blocked by <paramref name="holderPid"/> (here: the lock of the API request).</summary>
    private async Task WaitUntilBlockedByAsync(int holderPid, Task<HttpResponseMessage> request)
    {
        await using var connection = await OpenConnectionAsync();
        await using var command = new NpgsqlCommand(
            "SELECT count(*) FROM pg_stat_activity WHERE @holder = ANY(pg_blocking_pids(pid))", connection);
        command.Parameters.AddWithValue("holder", holderPid);

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while ((long)(await command.ExecuteScalarAsync())! == 0)
        {
            request.IsCompleted.ShouldBeFalse("The request finished without waiting for the lock.");
            DateTime.UtcNow.ShouldBeLessThan(deadline, "The request was not blocked within 15 seconds.");
            await Task.Delay(25);
        }
    }
}
