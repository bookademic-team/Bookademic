using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Services;

/// <summary>Body of POST /resources/{resourceId}/maintenance (OpenAPI <c>MaintenanceRequest</c>).</summary>
public sealed class MaintenanceRequest
{
    /// <summary>Required, 5–500 characters after trimming. Checked by <see cref="Resource.RequireMaintenanceReason"/>.</summary>
    public string? Reason { get; init; }
}

/// <summary>Response of POST /resources/{resourceId}/maintenance (OpenAPI <c>MaintenanceResult</c>).</summary>
public sealed record MaintenanceResult(ResourceDto Resource, int CancelledReservations);

/// <summary>
/// US-16 (#20), FR-M3-11: a RESEARCH_ASSISTANT or an ADMIN puts a device or room into maintenance and back.
/// Role check is on the controller (Policies.LabManagers). Start: the resource becomes MAINTENANCE and every future
/// PENDING / APPROVED reservation of it is cancelled through M2 with Cause.MAINTENANCE, all in one transaction.
/// M1 (US-04) then notifies each owner with RESERVATION_CANCELLED (ADR-0003 §2); the events are delivered after commit.
/// New reservations are refused by LabEligibilityPolicy (409 RESOURCE_IN_MAINTENANCE, US-06).
/// </summary>
public sealed class MaintenanceService(LabDbContext db, IBookingEngine booking, IUnitOfWork unitOfWork)
{
    public async Task<MaintenanceResult> StartAsync(Guid resourceId, MaintenanceRequest request, Guid callerId,
        CancellationToken ct = default)
    {
        // 1. The body is checked before anything is read: a bad reason is always 400.
        var reason = Resource.RequireMaintenanceReason(request.Reason);

        // 2. Resource status and reservation cancellations in one transaction (NFR-REL-05).
        return await unitOfWork.ExecuteAsync(async token =>
        {
            // Two people starting maintenance of the same resource at once: the second one waits here,
            // then sees MAINTENANCE and gets 409 instead of cancelling the same reservations again.
            await LockResourceAsync(resourceId, token);

            var resource = await db.Resources.FirstOrDefaultAsync(r => r.Id == resourceId, token)
                           ?? throw DomainException.NotFound("Resource not found.");

            resource.StartMaintenance(reason);   // 409 RESOURCE_IN_MAINTENANCE if it already is
            await db.SaveChangesAsync(token);

            var cancelled = await booking.CancelUpcomingAsync(resourceId, callerId, Cause.MAINTENANCE, reason, token);

            return new MaintenanceResult(ResourceDto.From(resource), cancelled);
        }, ct);
    }

    /// <summary>The resource is AVAILABLE again and can be reserved. Cancelled reservations stay cancelled.</summary>
    public async Task<ResourceDto> EndAsync(Guid resourceId, CancellationToken ct = default)
    {
        var resource = await db.Resources.FirstOrDefaultAsync(r => r.Id == resourceId, ct)
                       ?? throw DomainException.NotFound("Resource not found.");

        resource.EndMaintenance();
        await db.SaveChangesAsync(ct);

        return ResourceDto.From(resource);
    }

    /// <summary>pg_advisory_xact_lock is released automatically at commit or rollback (same pattern as US-17, US-18, US-20).</summary>
    private Task LockResourceAsync(Guid resourceId, CancellationToken ct) =>
        db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(hashtextextended({$"lab.maintenance:{resourceId}"}, 0))", ct);
}
