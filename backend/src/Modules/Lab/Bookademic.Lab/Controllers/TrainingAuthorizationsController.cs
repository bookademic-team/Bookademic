using Bookademic.Lab.Services;
using Bookademic.SharedKernel;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

/// <summary>
/// OpenAPI tag M3. GET, POST /training-authorizations – US-14 Melih (RESEARCH_ASSISTANT; IBookingEngine.CompleteAsync).
/// Pattern: thin controller → Service (rules + LINQ) → DbContext. See backend/README.md "Writing a story".
/// Every action needs a token unless it has [AllowAnonymous] (fallback policy, ADR-0002).
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix + "/training-authorizations")]
public class TrainingAuthorizationsController(TrainingService trainings) : ControllerBase
{
    /// <summary>
    /// grantTrainingAuthorization – 201; 400 VALIDATION_ERROR / NOT_A_TRAINING_APPOINTMENT; 401;
    /// 403 FORBIDDEN (not a research assistant, or not the host of the training); 404 NOT_FOUND;
    /// 409 TRAINING_ALREADY_GRANTED (same student and category), INVALID_STATE_TRANSITION (training not approved or not started yet).
    /// Only RESEARCH_ASSISTANT, as in OpenAPI and SRS FR-M3-07: an admin never hosts a training, so it could only get 403.
    /// </summary>
    [HttpPost]
    [Authorize(Roles = Roles.ResearchAssistant)]
    public async Task<ActionResult<TrainingAuthorizationDto>> Grant(NewTrainingAuthorization request, CancellationToken ct)
    {
        var granted = await trainings.GrantAsync(request.AppointmentId!.Value, User.GetUserId(), ct);
        return StatusCode(201, granted);
    }

    /// <summary>listTrainingAuthorizations – staff and admins see all, a student their own; SECRETARY gets 403.</summary>
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TrainingAuthorizationDto>>> List(
        [FromQuery] Guid? studentId, [FromQuery] string? deviceCategory, CancellationToken ct) =>
        Ok(await trainings.ListAsync(User.GetUserId(), User.GetRole(), studentId, deviceCategory, ct));
}
