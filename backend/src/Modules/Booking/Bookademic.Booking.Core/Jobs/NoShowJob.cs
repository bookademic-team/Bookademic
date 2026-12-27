using Bookademic.Booking.Core.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Bookademic.Booking.Core.Jobs;

/// <summary>
/// US-15 (#19), ADR-0008 §3: runs NoShowService at startup and then every 5 minutes.
/// Settings: Booking:NoShow:Enabled (default true; false in the integration tests, which insert past reservations on
/// purpose) and Booking:NoShow:IntervalMinutes (default 5).
/// </summary>
internal sealed class NoShowJob(
    IServiceScopeFactory scopes,
    IConfiguration configuration,
    TimeProvider clock,
    ILogger<NoShowJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Booking:NoShow:Enabled", true))
            return;

        var minutes = Math.Max(1, configuration.GetValue("Booking:NoShow:IntervalMinutes", 5));
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(minutes), clock);

        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var closed = await scope.ServiceProvider.GetRequiredService<NoShowService>().CloseMissedAsync(stoppingToken);
                if (closed > 0)
                    logger.LogInformation("Closed {Count} lab reservation(s) as NO_SHOW.", closed);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // A failed run (e.g. the database restarting) must not stop the API; the next run tries again.
                logger.LogError(e, "Closing missed lab reservations failed.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
