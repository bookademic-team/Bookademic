namespace Bookademic.Lab.Contracts;

/// <summary>US-05 (#9, FR-M1-09): the lab resources for the usage report of M1. Implemented by M3.</summary>
public interface IResourceDirectory
{
    /// <summary>All resources (devices and rooms, in maintenance or not), ordered by name.</summary>
    Task<IReadOnlyList<ResourceSummary>> ListAsync(CancellationToken ct = default);
}

/// <param name="Type">DEVICE or ROOM (OpenAPI <c>ResourceType</c>); a string, because the enum belongs to M3's internals.</param>
public sealed record ResourceSummary(Guid Id, string Name, string Type);
