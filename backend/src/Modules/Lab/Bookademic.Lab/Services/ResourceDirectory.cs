using Bookademic.Lab.Contracts;
using Bookademic.Lab.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Bookademic.Lab.Services;

/// <summary>US-05 (#9) Sıla: IResourceDirectory for the usage report of M1 (read-only).</summary>
public sealed class ResourceDirectory(LabDbContext db) : IResourceDirectory
{
    public async Task<IReadOnlyList<ResourceSummary>> ListAsync(CancellationToken ct = default)
    {
        var rows = await db.Resources.AsNoTracking()
            .OrderBy(r => r.Name)
            .Select(r => new { r.Id, r.Name, r.Type })
            .ToListAsync(ct);
        return rows.Select(r => new ResourceSummary(r.Id, r.Name, r.Type.ToString())).ToList();
    }
}
