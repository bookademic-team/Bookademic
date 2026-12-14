using Bookademic.SharedKernel.Events;

namespace Bookademic.Tests.Fakes;

/// <summary>IEventPublisher that only remembers what was published.</summary>
internal sealed class RecordingEventPublisher : IEventPublisher
{
    public List<object> Published { get; } = [];

    public Task PublishAsync<TEvent>(TEvent e, CancellationToken ct = default) where TEvent : notnull
    {
        Published.Add(e);
        return Task.CompletedTask;
    }
}
