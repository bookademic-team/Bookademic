using Microsoft.AspNetCore.Mvc;

namespace Bookademic.OfficeHours.Controllers;

// Owner: Mirac. US-20 (#24): POST /office-hours/{id}/cancellations
// Get your own service in the action, not in a constructor (the other file owns the constructor):
//     public async Task<IActionResult> X(..., [FromServices] MyService service, CancellationToken ct)
// Same controller as OfficeHoursController.cs, split into its own file so two people never edit the same file.
public partial class OfficeHoursController
{
}
