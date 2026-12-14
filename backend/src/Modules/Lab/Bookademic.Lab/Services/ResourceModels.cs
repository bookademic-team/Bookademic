using System.ComponentModel.DataAnnotations;
using Bookademic.Lab.Domain;

namespace Bookademic.Lab.Services;

/// <summary>
/// Body of POST /resources and PUT /resources/{resourceId} (OpenAPI <c>NewResource</c>).
/// With [ApiController], a missing or too long field becomes 400 VALIDATION_ERROR before the service runs.
/// Lengths follow database.md §2.3, so the database never rejects a value the API accepted.
/// </summary>
public sealed class ResourceRequest
{
    [Required, StringLength(120)]
    public string? Name { get; init; }

    /// <summary>
    /// Nullable so that a missing "type" is a 400 instead of silently becoming DEVICE.
    /// [EnumDataType]: a number such as "type": 7 is read as an undefined enum value; without this check it
    /// would reach the database CHECK and return 500 instead of 400 VALIDATION_ERROR.
    /// </summary>
    [Required, EnumDataType(typeof(ResourceType))]
    public ResourceType? Type { get; init; }

    [Required, StringLength(60)]
    public string? Category { get; init; }

    [Required, StringLength(120)]
    public string? Location { get; init; }

    [StringLength(60)]
    public string? SerialNumber { get; init; }
}

/// <summary>Response body (OpenAPI <c>Resource</c>).</summary>
public sealed record ResourceDto(
    Guid Id,
    string Name,
    ResourceType Type,
    string Category,
    string Location,
    string? SerialNumber,
    ResourceStatus Status)
{
    public static ResourceDto From(Resource r) =>
        new(r.Id, r.Name, r.Type, r.Category, r.Location, r.SerialNumber, r.Status);
}
