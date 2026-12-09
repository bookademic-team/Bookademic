using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Lab.Controllers;

// Owner: Sıla. US-12 (#16): GET /resources?type&category&from&to
// Get your own service in the action, not in a constructor (the other file owns the constructor):
//     public async Task<IActionResult> X(..., [FromServices] MyService service, CancellationToken ct)
// Same controller as ResourcesController.cs, split into its own file so two people never edit the same file.
public partial class ResourcesController
{
}
