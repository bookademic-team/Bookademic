namespace Bookademic.Lab.Domain;

// Enum member names are written exactly like the OpenAPI / database values,
// so JSON and the CHECK constraints need no mapping (same convention as Booking.Contracts).

/// <summary>OpenAPI <c>ResourceType</c>.</summary>
public enum ResourceType { DEVICE, ROOM }

/// <summary>OpenAPI <c>Resource.status</c>. A new resource is AVAILABLE; MAINTENANCE comes with US-16.</summary>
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

    /// <summary>An empty or blank serial number means "no serial number"; otherwise surrounding spaces are removed.</summary>
    public static string? NormalizeSerialNumber(string? serialNumber) =>
        string.IsNullOrWhiteSpace(serialNumber) ? null : serialNumber.Trim();
}
