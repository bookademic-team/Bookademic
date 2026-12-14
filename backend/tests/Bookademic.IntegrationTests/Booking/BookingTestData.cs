using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Persistence;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bookademic.IntegrationTests.Booking;

/// <summary>
/// US-07 (#11): test data for the conflict and concurrency tests, written directly with the module DbContexts.
/// The database is shared by all tests, so every test makes its own resource and students.
/// </summary>
internal sealed class BookingTestData(ApiFactory api)
{
    public const string Category = "Oscilloscope";

    /// <summary>Tomorrow 10:00 Istanbul (07:00 UTC): always in the future, on the hour.</summary>
    public static readonly DateTimeOffset Tomorrow10 =
        new DateTimeOffset(DateTime.UtcNow.Date, TimeSpan.Zero).AddDays(1).AddHours(7);

    public static readonly string[] ActiveStatuses = ["PENDING", "APPROVED", "CHECKED_IN"];

    public async Task<Guid> NewResourceAsync(string category = Category)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        var resource = new Resource(Guid.NewGuid(), "Rigol DS1054Z", ResourceType.DEVICE, category, "B-204 Electronics Lab", null);
        db.Resources.Add(resource);
        await db.SaveChangesAsync();
        return resource.Id;
    }

    /// <summary>A new student with an active lab approval and a valid training for <paramref name="category"/>.</summary>
    public async Task<Guid> NewEligibleStudentAsync(string category = Category)
    {
        var studentId = Guid.NewGuid();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LabDbContext>();
        db.LabApprovals.Add(new LabApproval(Guid.NewGuid(), studentId, Guid.NewGuid(), Guid.NewGuid(), category, today.AddDays(30)));
        db.TrainingAuthorizations.Add(new TrainingAuthorization(Guid.NewGuid(), studentId, category, Guid.NewGuid(), Guid.NewGuid(), today.AddDays(120)));
        await db.SaveChangesAsync();
        return studentId;
    }

    /// <summary>An existing reservation in any status, written without the engine (like ExcludeConstraintTests).</summary>
    public async Task<Guid> InsertReservationAsync(Guid resourceId, DateTimeOffset start, DateTimeOffset end, ReservationStatus status)
    {
        await using var scope = api.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BookingDbContext>();
        var reservation = new Reservation(Guid.NewGuid(), ReservationKind.LAB, resourceId, Guid.NewGuid(), start, end, "existing", status);
        db.Reservations.Add(reservation);
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    public static CreateReservation LabRequest(Guid resourceId, Guid studentId, DateTimeOffset start, DateTimeOffset end) =>
        new(ReservationKind.LAB, resourceId, studentId, start, end, "US-07 test", ReservationStatus.PENDING);

    // ---- SQL checks (NFR-REL-01 measurement method) ---------------------------------------------

    /// <summary>Pairs of ACTIVE reservations of the resource whose periods overlap. Must always be 0.</summary>
    public Task<long> CountOverlappingActivePairsAsync(Guid resourceId) => ScalarAsync("""
        SELECT count(*)
        FROM booking.reservations a
        JOIN booking.reservations b
          ON a.resource_id = b.resource_id AND a.id < b.id AND a.period && b.period
        WHERE a.resource_id = @resource
          AND a.status IN ('PENDING', 'APPROVED', 'CHECKED_IN')
          AND b.status IN ('PENDING', 'APPROVED', 'CHECKED_IN')
        """, resourceId);

    public Task<long> CountReservationsAsync(Guid resourceId) =>
        ScalarAsync("SELECT count(*) FROM booking.reservations WHERE resource_id = @resource", resourceId);

    public Task<long> CountHistoryRowsAsync(Guid resourceId) => ScalarAsync("""
        SELECT count(*) FROM booking.status_changes s
        JOIN booking.reservations r ON r.id = s.reservation_id
        WHERE r.resource_id = @resource
        """, resourceId);

    private async Task<long> ScalarAsync(string sql, Guid resourceId)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        command.Parameters.AddWithValue("resource", resourceId);
        return (long)(await command.ExecuteScalarAsync())!;
    }
}
