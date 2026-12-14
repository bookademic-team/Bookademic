using Bookademic.Lab.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

/// <summary>
/// OpenAPI tag M3. POST, GET /{id}, PUT /{id} – US-11 Melih ([Authorize(Policy = Policies.LabManagers)]);
/// GET /resources with filters – US-12 Sıla (availability via IBookingEngine.FindBusyResourcesAsync).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/resources")]
public partial class ResourcesController(ResourceService resources) : ControllerBase  // partial: Sıla writes in ResourcesController.Search.cs
{
    /// <summary>createResource – 201, 400 VALIDATION_ERROR, 403 FORBIDDEN, 409 DUPLICATE_SERIAL_NUMBER.</summary>
    [HttpPost]
    [Authorize(Policy = Policies.LabManagers)]
    public async Task<ActionResult<ResourceDto>> Create(ResourceRequest request, CancellationToken ct)
    {
        var created = await resources.CreateAsync(request, ct);
        return Created($"/{ApiRoutes.Prefix}/resources/{created.Id}", created);
    }

    /// <summary>getResource – any signed-in user; 404 NOT_FOUND for an unknown id.</summary>
    [HttpGet("{resourceId:guid}")]
    public async Task<ActionResult<ResourceDto>> GetById(Guid resourceId, CancellationToken ct) =>
        await resources.GetAsync(resourceId, ct);

    /// <summary>updateResource – 200, 400, 403, 404 NOT_FOUND, 409 DUPLICATE_SERIAL_NUMBER.</summary>
    [HttpPut("{resourceId:guid}")]
    [Authorize(Policy = Policies.LabManagers)]
    public async Task<ActionResult<ResourceDto>> Update(Guid resourceId, ResourceRequest request, CancellationToken ct) =>
        await resources.UpdateAsync(resourceId, request, ct);
}
