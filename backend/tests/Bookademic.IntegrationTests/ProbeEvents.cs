using System.Collections.Concurrent;
using Bookademic.SharedKernel.Events;

namespace Bookademic.IntegrationTests;

/// <summary>Test-only event and handler, registered in ApiFactory, to see when events are delivered.</summary>
public sealed record ProbeEvent(Guid Id);

public sealed class ProbeEventRecorder
{
    private readonly ConcurrentDictionary<Guid, bool> _seen = new();
    public void Record(Guid id) => _seen[id] = true;
    public bool HasSeen(Guid id) => _seen.ContainsKey(id);
}

public sealed class ProbeEventHandler(ProbeEventRecorder recorder) : IEventHandler<ProbeEvent>
{
    public Task HandleAsync(ProbeEvent e, CancellationToken ct)
    {
        recorder.Record(e.Id);
        return Task.CompletedTask;
    }
}
