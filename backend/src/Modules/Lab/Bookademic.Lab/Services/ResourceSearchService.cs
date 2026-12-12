using System.ComponentModel.DataAnnotations;
using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Services;

/// <summary>
/// Query string of GET /resources (OpenAPI <c>listResources</c>) – US-12 (#16), Sıla.
/// Every filter is optional; filters combine with AND.
/// </summary>
public sealed class ResourceSearchFilter
{
    /// <summary>DEVICE or ROOM. A number such as <c>?type=7</c> is bound as an undefined enum value, so it is rejected here (400).</summary>
    [EnumDataType(typeof(ResourceType))]
    public ResourceType? Type { get; init; }

    /// <summary>Exact category, case and surrounding spaces ignored (e.g. "oscilloscope" finds "Oscilloscope").</summary>
    [StringLength(60)]
    public string? Category { get; init; }

    /// <summary>With <see cref="AvailableTo"/>: only resources free for the whole interval [from, to).</summary>
    public DateTimeOffset? AvailableFrom { get; init; }

    public DateTimeOffset? AvailableTo { get; init; }
}

/// <summary>
/// US-12 (#16): filter the lab catalogue by type, category and availability (FR-M3-03).
/// Availability is asked from M2 through <see cref="IBookingEngine.FindBusyResourcesAsync"/>; M3 never reads the
/// booking schema itself (module rule, ADR-0001). Target: p95 under 200 ms with 500 resources (NFR-PERF-01):
/// one indexed query on lab.resources (ix_resources_type_category) and one on booking.reservations.
/// </summary>
public sealed class ResourceSearchService(LabDbContext db, IBookingEngine bookings)
{
    public async Task<IReadOnlyList<ResourceDto>> SearchAsync(ResourceSearchFilter filter, CancellationToken ct)
    {
        var interval = AvailabilityInterval(filter.AvailableFrom, filter.AvailableTo);

        var query = db.Resources.AsNoTracking();

        if (filter.Type is { } type)
            query = query.Where(r => r.Type == type);

        if (!string.IsNullOrWhiteSpace(filter.Category))
        {
            var category = filter.Category.Trim().ToLower();
            query = query.Where(r => r.Category.ToLower() == category);
        }

        if (interval is not null)
            // A resource in maintenance cannot be reserved (409 RESOURCE_IN_MAINTENANCE), so it is not "available".
            query = query.Where(r => r.Status == ResourceStatus.AVAILABLE);

        var resources = await query
            .OrderBy(r => r.Type).ThenBy(r => r.Category).ThenBy(r => r.Name)
            .ToListAsync(ct);

        if (interval is { } i && resources.Count > 0)
        {
            var busy = await bookings.FindBusyResourcesAsync(resources.Select(r => r.Id).ToList(), i.From, i.To, ct);
            resources = resources.Where(r => !busy.Contains(r.Id)).ToList();
        }

        // No match → 200 with an empty list (acceptance criterion).
        return resources.Select(ResourceDto.From).ToList();
    }

    /// <summary>
    /// Both ends or neither. Only one end → 400 VALIDATION_ERROR; to not after from → 400 INVALID_INTERVAL
    /// (same rule as GET /reservations).
    /// </summary>
    internal static (DateTimeOffset From, DateTimeOffset To)? AvailabilityInterval(DateTimeOffset? from, DateTimeOffset? to)
    {
        if (from is null && to is null)
            return null;

        if (from is null || to is null)
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                "availableFrom and availableTo must be given together.");

        if (to.Value <= from.Value)
            throw DomainException.BadRequest(ErrorCodes.InvalidInterval, "availableTo must be later than availableFrom.");

        return (from.Value, to.Value);
    }
}
