using Bookademic.Booking.Contracts;
using Bookademic.Booking.Core.Domain;
using Bookademic.Booking.Core.Engine;
using Bookademic.Booking.Core.Jobs;
using Bookademic.Booking.Core.Persistence;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Bookademic.Tests.Booking;

/// <summary>
/// US-08 (#160): when PendingExpiryJob runs, and that a failed run or a parallel decision does not stop it.
/// Which requests are closed is tested in BookingInMemoryTests; the job is switched off in the integration tests.
/// </summary>
public class PendingExpiryJobTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 7, 7, 0, 0, TimeSpan.Zero);

    private readonly FakeTimeProvider _clock = new(Now);
    private readonly CallbackPublisher _events = new();
    private readonly DbContextOptions<BookingDbContext> _options = new DbContextOptionsBuilder<BookingDbContext>()
        .UseInMemoryDatabase($"expiry-{Guid.NewGuid()}")
        .Options;

    private int _runs;
    private int _failingRuns;

    private BookingEngine Engine() => new(new BookingDbContext(_options), [], _events, _clock);

    /// <summary>Every run of the job asks its own scope for the engine, so the factory counts the runs.</summary>
    private PendingExpiryJob Job(string enabled = "true")
    {
        var services = new ServiceCollection();
        services.AddScoped(_ =>
        {
            if (Interlocked.Increment(ref _runs) <= _failingRuns)
                throw new InvalidOperationException("The database is restarting.");
            return Engine();
        });
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Booking:PendingExpiry:Enabled"] = enabled,
            ["Booking:PendingExpiry:IntervalMinutes"] = "5"
        }).Build();
        return new PendingExpiryJob(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(),
            configuration, _clock, NullLogger<PendingExpiryJob>.Instance);
    }

    private async Task<Guid> AddStartedRequestAsync()
    {
        var owner = Guid.NewGuid();
        var reservation = new Reservation(Guid.NewGuid(), ReservationKind.LAB, Guid.NewGuid(), owner, Now.AddHours(-1), Now,
            "test", ReservationStatus.PENDING);
        await using var db = new BookingDbContext(_options);
        db.Reservations.Add(reservation);
        db.StatusChanges.Add(new StatusChange(reservation.Id, null, ReservationStatus.PENDING, owner, null));
        await db.SaveChangesAsync();
        return reservation.Id;
    }

    private async Task<ReservationStatus> StatusOfAsync(Guid id)
    {
        await using var db = new BookingDbContext(_options);
        return (await db.Reservations.AsNoTracking().SingleAsync(r => r.Id == id)).Status;
    }

    /// <summary>The job runs in the background, so the test waits for its effect (at most 10 seconds).</summary>
    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        for (var i = 0; i < 500; i++)
        {
            if (await condition()) return;
            await Task.Delay(20);
        }
        throw new TimeoutException("The job did not do its work in 10 seconds.");
    }

    private Task WaitForStatusAsync(Guid id, ReservationStatus status) =>
        WaitUntilAsync(async () => await StatusOfAsync(id) == status);

    [Fact]
    public async Task It_runs_at_startup_and_again_after_the_interval()
    {
        var first = await AddStartedRequestAsync();
        using var job = Job();

        await job.StartAsync(CancellationToken.None);
        await WaitForStatusAsync(first, ReservationStatus.CANCELLED);

        var second = await AddStartedRequestAsync();
        _clock.Advance(TimeSpan.FromMinutes(5));
        await WaitForStatusAsync(second, ReservationStatus.CANCELLED);

        await job.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_failed_run_does_not_stop_the_job()
    {
        var request = await AddStartedRequestAsync();
        _failingRuns = 1;
        using var job = Job();

        await job.StartAsync(CancellationToken.None);
        await WaitUntilAsync(() => Task.FromResult(Volatile.Read(ref _runs) >= 1));
        (await StatusOfAsync(request)).ShouldBe(ReservationStatus.PENDING);

        _clock.Advance(TimeSpan.FromMinutes(5));
        await WaitForStatusAsync(request, ReservationStatus.CANCELLED);

        await job.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Switched_off_it_ends_without_a_run()
    {
        var request = await AddStartedRequestAsync();
        using var job = Job(enabled: "false");

        await job.StartAsync(CancellationToken.None);
        await job.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(10));

        _runs.ShouldBe(0);
        (await StatusOfAsync(request)).ShouldBe(ReservationStatus.PENDING);
    }

    [Fact]
    public async Task A_request_that_is_rejected_at_the_same_moment_is_skipped()
    {
        Guid[] requests = [await AddStartedRequestAsync(), await AddStartedRequestAsync()];
        // While the first request is being closed, an assistant rejects the other one.
        _events.OnFirstEvent = async e =>
        {
            await using var db = new BookingDbContext(_options);
            var otherId = requests.Single(id => id != e.ReservationId);
            var other = await db.Reservations.SingleAsync(r => r.Id == otherId);
            db.StatusChanges.Add(other.MoveTo(ReservationStatus.REJECTED, Guid.NewGuid(), "Device is booked"));
            await db.SaveChangesAsync();
        };

        (await Engine().ExpireStartedRequestsAsync()).ShouldBe(1);

        var statuses = new[] { await StatusOfAsync(requests[0]), await StatusOfAsync(requests[1]) };
        statuses.ShouldBe([ReservationStatus.CANCELLED, ReservationStatus.REJECTED], ignoreOrder: true);
    }

    private sealed class CallbackPublisher : IEventPublisher
    {
        public Func<ReservationStatusChanged, Task>? OnFirstEvent { get; set; }

        public async Task PublishAsync<TEvent>(TEvent e, CancellationToken ct = default) where TEvent : notnull
        {
            if (OnFirstEvent is { } callback && e is ReservationStatusChanged change)
            {
                OnFirstEvent = null;
                await callback(change);
            }
        }
    }
}
