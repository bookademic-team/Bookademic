using Bookademic.SharedKernel.Errors;

namespace Bookademic.Lab.Domain;

// Enum member names are written exactly like the OpenAPI / database values,
// so JSON and the CHECK constraints need no mapping (same convention as Booking.Contracts).

/// <summary>OpenAPI <c>ResourceType</c>.</summary>
public enum ResourceType { DEVICE, ROOM }

/// <summary>OpenAPI <c>Resource.status</c>. A new resource is AVAILABLE; MAINTENANCE is set by US-16.</summary>
public enum ResourceStatus { AVAILABLE, MAINTENANCE }

/// <summary>
/// lab.resources: a device or a room of the lab catalogue (US-11, FR-M3-01, FR-M3-02).
/// Its id is the bookable key of a LAB reservation in booking.reservations.resource_id.
/// </summary>
public sealed class Resource
{
    private Resource() { } // EF Core

    public Resource(Guid id, string name, ResourceType type, string category, string location, string? serialNumber)
    {
        Id = id;
        Status = ResourceStatus.AVAILABLE;
        Update(name, type, category, location, serialNumber);
    }

    public Guid Id { get; private set; }
    public string Name { get; private set; } = "";
    public ResourceType Type { get; private set; }
    public string Category { get; private set; } = "";
    public string Location { get; private set; } = "";
    public string? SerialNumber { get; private set; }
    public ResourceStatus Status { get; private set; }
    public string? MaintenanceReason { get; private set; }

    /// <summary>
    /// PUT /resources/{id}: replaces the editable fields. Status and maintenance reason are not
    /// editable here; they change only through the maintenance endpoints (US-16).
    /// </summary>
    public void Update(string name, ResourceType type, string category, string location, string? serialNumber)
    {
        Name = name.Trim();
        Type = type;
        Category = category.Trim();
        Location = location.Trim();
        SerialNumber = NormalizeSerialNumber(serialNumber);
    }

    public const int MaintenanceReasonMin = 5;
    public const int MaintenanceReasonMax = 500;

    /// <summary>
    /// US-16 (#20), FR-M3-11: AVAILABLE → MAINTENANCE with a reason. A resource that is already in maintenance
    /// → 409 RESOURCE_IN_MAINTENANCE. The reason is checked first, so a bad body is always 400.
    /// </summary>
    public void StartMaintenance(string? reason)
    {
        var trimmed = RequireMaintenanceReason(reason);
        if (Status == ResourceStatus.MAINTENANCE)
            throw DomainException.Conflict(ErrorCodes.ResourceInMaintenance, "The resource is already in maintenance.");

        Status = ResourceStatus.MAINTENANCE;
        MaintenanceReason = trimmed;
    }

    /// <summary>
    /// US-16: back to AVAILABLE and the reason is cleared. Ending the maintenance of an AVAILABLE resource changes
    /// nothing and is not an error (the OpenAPI contract has no 409 for DELETE /maintenance).
    /// </summary>
    public void EndMaintenance()
    {
        Status = ResourceStatus.AVAILABLE;
        MaintenanceReason = null;
    }

    /// <summary>Reason is required, 5–500 characters after trimming (OpenAPI MaintenanceRequest). Otherwise 400 VALIDATION_ERROR.</summary>
    public static string RequireMaintenanceReason(string? reason)
    {
        var trimmed = reason?.Trim() ?? "";
        if (trimmed.Length is < MaintenanceReasonMin or > MaintenanceReasonMax)
            throw DomainException.BadRequest(ErrorCodes.ValidationError,
                $"The reason must be {MaintenanceReasonMin}–{MaintenanceReasonMax} characters.");
        return trimmed;
    }

    /// <summary>An empty or blank serial number means "no serial number"; otherwise surrounding spaces are removed.</summary>
    public static string? NormalizeSerialNumber(string? serialNumber) =>
        string.IsNullOrWhiteSpace(serialNumber) ? null : serialNumber.Trim();
}
