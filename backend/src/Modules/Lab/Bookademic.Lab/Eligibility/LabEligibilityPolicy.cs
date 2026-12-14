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
internal sealed class LabEligibilityPolicy(LabDbContext db, TimeProvider clock) : IEligibilityPolicy
{
    public ReservationKind Kind => ReservationKind.LAB;

    public async Task<EligibilityResult> CheckAsync(CreateReservation request, CancellationToken ct = default)
    {
        var resource = await db.Resources.AsNoTracking()
            .Where(r => r.Id == request.ResourceId)
            .Select(r => new { r.Category, r.Status })
            .FirstOrDefaultAsync(ct);
        if (resource is null)
            return Decide(resourceExists: false, ResourceStatus.AVAILABLE, hasActiveApproval: false, hasValidTraining: false);

        // "Today" is the Istanbul date (an approval is valid on its whole expiry day).
        var today = Istanbul.Today(clock);

        var hasActiveApproval = await db.LabApprovals.AnyAsync(a =>
            a.StudentId == request.OwnerId && a.DeviceCategory == resource.Category && a.ExpiresOn >= today, ct);

        var hasValidTraining = await db.TrainingAuthorizations.AnyAsync(t =>
            t.StudentId == request.OwnerId && t.DeviceCategory == resource.Category && t.ValidUntil >= today, ct);

        return Decide(resourceExists: true, resource.Status, hasActiveApproval, hasValidTraining);
    }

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
