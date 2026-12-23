using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Persistence;

/// <summary>
/// One lock per resource, so that starting maintenance (US-16) and creating a reservation (US-06) cannot miss each other:
/// maintenance takes it alone, reservations share it. A reservation that comes first is committed and then cancelled by
/// the maintenance; one that comes second waits and then sees MAINTENANCE (409). Reservations never wait for each other
/// here, the EXCLUDE constraint of M2 decides between them (US-07).
/// Transaction-level: call it inside IUnitOfWork. PostgreSQL releases it at commit or rollback.
/// </summary>
internal static class ResourceLock
{
    public static Task LockForMaintenanceAsync(this LabDbContext db, Guid resourceId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({Key(resourceId)}, 0))", ct);

    public static Task LockForReservationAsync(this LabDbContext db, Guid resourceId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock_shared(hashtextextended({Key(resourceId)}, 0))", ct);

    private static string Key(Guid resourceId) => $"lab.maintenance:{resourceId}";
}
