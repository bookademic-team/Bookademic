namespace Bookademic.SharedKernel.Events;

/// <summary>
/// Publishes an in-process domain event (ADR-0003).
/// Inside <see cref="Persistence.IUnitOfWork"/> the event is held back and delivered only after the
/// transaction commits; a rolled-back transaction publishes nothing. Outside a unit of work it is delivered at once.
/// </summary>
public interface IEventPublisher
{
    Task PublishAsync<TEvent>(TEvent e, CancellationToken ct = default) where TEvent : notnull;
}

/// <summary>
/// Subscribes to an event type. Register with <c>services.AddScoped&lt;IEventHandler&lt;X&gt;, MyHandler&gt;()</c>.
/// An exception in a handler is logged and never fails the user's request.
/// </summary>
public interface IEventHandler<in TEvent>
{
    Task HandleAsync(TEvent e, CancellationToken ct);
}
