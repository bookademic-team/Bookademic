using Bookademic.Booking.Core.Engine;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bookademic.Booking.Core.Jobs;

/// <summary>
/// US-08 (#12): closes PENDING lab requests whose start time has passed (BookingEngine.ExpireStartedRequestsAsync),
/// so they do not stay in the research assistant's queue and in "My reservations" forever.
/// Settings: Booking:PendingExpiry:Enabled (default true; false in the integration tests, which insert past rows on
/// purpose) and Booking:PendingExpiry:IntervalMinutes (default 5).
/// </summary>
internal sealed class PendingExpiryJob(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<PendingExpiryJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Booking:PendingExpiry:Enabled", true))
        {
            logger.LogInformation("Pending request expiry is disabled.");
            return;
        }

        var minutes = Math.Max(1, configuration.GetValue("Booking:PendingExpiry:IntervalMinutes", 5));
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes), clock);

        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var engine = scope.ServiceProvider.GetRequiredService<BookingEngine>();
                var closed = await engine.ExpireStartedRequestsAsync(stoppingToken);
                if (closed > 0)
                    logger.LogInformation("Closed {Count} pending request(s) whose start time had passed.", closed);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // A failed run (e.g. the database restarting) must not stop the API; the next tick tries again.
                logger.LogError(ex, "Pending request expiry failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
