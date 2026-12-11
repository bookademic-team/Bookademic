using Bookademic.Lab.Domain;
using Bookademic.Lab.Persistence;
using Bookademic.SharedKernel.Errors;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bookademic.Lab.Services;

/// <summary>
/// US-11 (#15): add and edit devices and rooms (FR-M3-01, FR-M3-02).
/// Role check (RESEARCH_ASSISTANT / ADMIN) is on the controller; field checks are on <see cref="ResourceRequest"/>.
/// This class holds the rules that need the database: unique serial number and "resource exists".
/// </summary>
public sealed class ResourceService(LabDbContext db)
{
    public async Task<ResourceDto> CreateAsync(ResourceRequest request, CancellationToken ct)
    {
        var serialNumber = Resource.NormalizeSerialNumber(request.SerialNumber);
        await EnsureSerialNumberIsFreeAsync(serialNumber, exceptResourceId: null, ct);

        var resource = new Resource(Guid.NewGuid(), request.Name!, request.Type!.Value,
            request.Category!, request.Location!, serialNumber);
        db.Resources.Add(resource);
        await SaveAsync(ct);

        return ResourceDto.From(resource);
    }

    public async Task<ResourceDto> GetAsync(Guid resourceId, CancellationToken ct)
    {
        var resource = await db.Resources.AsNoTracking().FirstOrDefaultAsync(r => r.Id == resourceId, ct)
                       ?? throw DomainException.NotFound("Resource not found.");
        return ResourceDto.From(resource);
    }

    public async Task<ResourceDto> UpdateAsync(Guid resourceId, ResourceRequest request, CancellationToken ct)
    {
        var resource = await db.Resources.FirstOrDefaultAsync(r => r.Id == resourceId, ct)
                       ?? throw DomainException.NotFound("Resource not found.");

        var serialNumber = Resource.NormalizeSerialNumber(request.SerialNumber);
        // The resource itself is excluded, so keeping its own serial number is not a duplicate.
        await EnsureSerialNumberIsFreeAsync(serialNumber, exceptResourceId: resourceId, ct);

        resource.Update(request.Name!, request.Type!.Value, request.Category!, request.Location!, serialNumber);
        await SaveAsync(ct);

        return ResourceDto.From(resource);
    }

    private async Task EnsureSerialNumberIsFreeAsync(string? serialNumber, Guid? exceptResourceId, CancellationToken ct)
    {
        if (serialNumber is null) return; // no serial number → nothing to compare

        var sameSerial = db.Resources.Where(r => r.SerialNumber == serialNumber);
        if (exceptResourceId is { } ownId)
            sameSerial = sameSerial.Where(r => r.Id != ownId);

        if (await sameSerial.AnyAsync(ct))
            throw DuplicateSerialNumber();
    }

    /// <summary>
    /// Two requests with the same new serial number can both pass the check above at the same moment.
    /// The UNIQUE constraint then rejects the second one (SQLSTATE 23505); it gets the same 409, not a 500.
    /// </summary>
    private async Task SaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException
                                          {
                                              SqlState: PostgresErrorCodes.UniqueViolation,
                                              ConstraintName: "uq_resources_serial_number"
                                          })
        {
            throw DuplicateSerialNumber();
        }
    }

    private static DomainException DuplicateSerialNumber() =>
        DomainException.Conflict(ErrorCodes.DuplicateSerialNumber, "A resource with this serial number already exists.");
}
