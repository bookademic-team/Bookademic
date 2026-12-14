using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Bookademic.SharedKernel.Events;

/// <summary>Scoped dispatcher: resolves every IEventHandler&lt;T&gt; from DI and calls them in turn.</summary>
public sealed class EventPublisher(IServiceProvider services, ILogger<EventPublisher> logger) : IEventPublisher
{
    private List<Func<CancellationToken, Task>>? _pending;

    public Task PublishAsync<TEvent>(TEvent e, CancellationToken ct = default) where TEvent : notnull
    {
        if (_pending is not null)
        {
            _pending.Add(token => DispatchAsync(e, token));
            return Task.CompletedTask;
        }
        return DispatchAsync(e, ct);
    }

    internal bool IsBuffering => _pending is not null;

    internal void BeginBuffering() => _pending = [];

    internal void DiscardBuffered() => _pending = null;

    internal async Task FlushAsync(CancellationToken ct)
    {
        var pending = _pending;
        _pending = null;
        if (pending is null) return;
        foreach (var dispatch in pending)
            await dispatch(ct);
    }

    private async Task DispatchAsync<TEvent>(TEvent e, CancellationToken ct) where TEvent : notnull
    {
        foreach (var handler in services.GetServices<IEventHandler<TEvent>>())
        {
            try
            {
                await handler.HandleAsync(e, ct);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Event handler {Handler} failed for {Event}",
                    handler.GetType().Name, typeof(TEvent).Name);
            }
        }
    }
}
