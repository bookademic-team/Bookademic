using System.ComponentModel.DataAnnotations;

namespace Bookademic.Identity.Contracts;

/// <summary>
/// OpenAPI <c>RoleUpdate</c> (US-03). A missing role → 400 VALIDATION_ERROR via [ApiController];
/// a value outside the Role enum → 400 VALIDATION_ERROR from <see cref="Services.RoleAssignmentService"/>.
/// </summary>
public sealed record RoleUpdate([Required] string? Role);
