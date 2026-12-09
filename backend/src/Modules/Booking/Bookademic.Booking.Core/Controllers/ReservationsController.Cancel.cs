using Microsoft.AspNetCore.Mvc;

namespace Bookademic.Booking.Core.Controllers;

// Owner: Sıla. US-09 (#13): POST /reservations/{id}/cancel
// Get your own service in the action, not in a constructor (the other file owns the constructor):
//     public async Task<IActionResult> X(..., [FromServices] MyService service, CancellationToken ct)
// Same controller as ReservationsController.cs, split into its own file so two people never edit the same file.
public partial class ReservationsController
{
}
