using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Eligibility;

/// <summary>
/// US-06 (#10): the lab rules M2 asks before it creates a LAB reservation (IEligibilityPolicy, ADR-0001 rule 2).
/// Order (docs/architecture/sequence/US-06.md): resource exists (404) → not in maintenance (409)
/// → active lab approval for the category (403) → training for the category (403).
/// M2 checks the interval before and the overlap after this policy.
/// </summary>
internal sealed class LabEligibilityPolicy(LabDbContext db) : IEligibilityPolicy
{
    public ReservationKind Kind => ReservationKind.LAB;

    public async Task<EligibilityResult> CheckAsync(CreateReservation request, CancellationToken ct = default)
    {
        // Before the status is read: maintenance cannot start between this check and the insert of M2 (US-16).
        await db.LockForReservationAsync(request.ResourceId, ct);

        var resource = await db.Resources.AsNoTracking()
            .Where(r => r.Id == request.ResourceId)
            .Select(r => new { r.Category, r.Status })
            .FirstOrDefaultAsync(ct);
        if (resource is null)
            return Decide(resourceExists: false, ResourceStatus.AVAILABLE, hasActiveApproval: false, hasValidTraining: false);

        // The approval and the training must still be valid on the last day of the reservation (Istanbul date),
        // not only today: an approval that ends on 20 December does not cover a reservation on 10 January.
        // Both are valid on their whole last day. The interval is validated before (start in the future).
        var lastDay = LastDayOf(request.EndsAt);

        var hasActiveApproval = await db.LabApprovals.AnyAsync(a =>
            a.StudentId == request.OwnerId && a.DeviceCategory == resource.Category && a.ExpiresOn >= lastDay, ct);

        var hasValidTraining = await db.TrainingAuthorizations.AnyAsync(t =>
            t.StudentId == request.OwnerId && t.DeviceCategory == resource.Category && t.ValidUntil >= lastDay, ct);

        return Decide(resourceExists: true, resource.Status, hasActiveApproval, hasValidTraining);
    }

    /// <summary>
    /// The Istanbul date of the last moment of [start, end). End is exclusive, so a reservation ending at 00:00
    /// belongs to the day before.
    /// </summary>
    internal static DateOnly LastDayOf(DateTimeOffset endsAt) => Istanbul.DateOf(endsAt.AddTicks(-1));

    /// <summary>The decision without the database, so every branch has a plain unit test.</summary>
    internal static EligibilityResult Decide(bool resourceExists, ResourceStatus status, bool hasActiveApproval, bool hasValidTraining)
    {
        if (!resourceExists)
            return EligibilityResult.Deny(404, ErrorCodes.NotFound, "Resource not found.");
        if (status == ResourceStatus.MAINTENANCE)
            return EligibilityResult.Deny(409, ErrorCodes.ResourceInMaintenance, "The resource is under maintenance.");
        if (!hasActiveApproval)
            return EligibilityResult.Deny(403, ErrorCodes.LabApprovalRequired,
                "You need an active lab approval from an instructor for this device category.");
        if (!hasValidTraining)
            return EligibilityResult.Deny(403, ErrorCodes.TrainingRequired,
                "You need a training authorization for this device category.");
        return EligibilityResult.Ok;
    }
}
