using Bookademic.Booking.Contracts;
using Bookademic.Lab.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Services;

/// <summary>US-10 (#14, Emir): calendar titles for lab reservations, e.g. "Rigol DS1054Z – B-204 Electronics Lab".</summary>
public sealed class LabReservationDescriber(LabDbContext db) : IReservationDescriber
{
    public ReservationKind Kind => ReservationKind.LAB;

    public async Task<IReadOnlyDictionary<Guid, ReservationDescription>> DescribeAsync(
        IReadOnlyCollection<ReservationSnapshot> reservations, CancellationToken ct = default)
    {
        var resourceIds = reservations.Select(r => r.ResourceId).Distinct().ToList();
        var titles = await db.Resources.AsNoTracking()
            .Where(r => resourceIds.Contains(r.Id))
            .ToDictionaryAsync(r => r.Id, r => $"{r.Name} – {r.Location}", ct);

        return reservations
            .Where(r => titles.ContainsKey(r.ResourceId))
            .ToDictionary(r => r.Id, r => new ReservationDescription(titles[r.ResourceId]));
    }
}
