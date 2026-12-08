using Bookademic.SharedKernel.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace Bookademic.Tests.SharedKernel;

public class EventPublisherTests
{
    private sealed record Ping(int Value);

    private sealed class Recorder : IEventHandler<Ping>
    {
        public List<int> Seen { get; } = [];
        public Task HandleAsync(Ping e, CancellationToken ct) { Seen.Add(e.Value); return Task.CompletedTask; }
    }

    private sealed class Failing : IEventHandler<Ping>
    {
        public Task HandleAsync(Ping e, CancellationToken ct) => throw new InvalidOperationException("boom");
    }

    private static (EventPublisher publisher, Recorder recorder) Create(bool withFailingHandler = false)
    {
        var recorder = new Recorder();
        var services = new ServiceCollection();
        if (withFailingHandler) services.AddSingleton<IEventHandler<Ping>, Failing>();
        services.AddSingleton<IEventHandler<Ping>>(recorder);
        var provider = services.BuildServiceProvider();
        return (new EventPublisher(provider, NullLogger<EventPublisher>.Instance), recorder);
    }

    [Fact]
    public async Task Outside_a_unit_of_work_the_event_is_delivered_at_once()
    {
        var (publisher, recorder) = Create();
        await publisher.PublishAsync(new Ping(1));
        recorder.Seen.ShouldBe([1]);
    }

    [Fact]
    public async Task Inside_a_unit_of_work_the_event_waits_for_the_commit()
    {
        var (publisher, recorder) = Create();
        publisher.BeginBuffering();
        await publisher.PublishAsync(new Ping(1));
        await publisher.PublishAsync(new Ping(2));
        recorder.Seen.ShouldBeEmpty();

        await publisher.FlushAsync(CancellationToken.None);
        recorder.Seen.ShouldBe([1, 2]);
        publisher.IsBuffering.ShouldBeFalse();
    }

    [Fact]
    public async Task A_rolled_back_unit_of_work_publishes_nothing()
    {
        var (publisher, recorder) = Create();
        publisher.BeginBuffering();
        await publisher.PublishAsync(new Ping(1));
        publisher.DiscardBuffered();
        await publisher.FlushAsync(CancellationToken.None);
        recorder.Seen.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_failing_handler_does_not_stop_the_others_or_the_caller()
    {
        var (publisher, recorder) = Create(withFailingHandler: true);
        await Should.NotThrowAsync(() => publisher.PublishAsync(new Ping(7)));
        recorder.Seen.ShouldBe([7]);
    }
}
