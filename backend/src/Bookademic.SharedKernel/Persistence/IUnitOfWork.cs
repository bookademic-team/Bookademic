namespace Bookademic.SharedKernel.Persistence;

/// <summary>
/// Runs work in ONE database transaction shared by all module DbContexts (M4 + M2 in US-18/US-20,
/// see ADR-0004). Events published inside are delivered after commit (ADR-0003).
/// Nested calls join the outer transaction.
/// <code>
/// await uow.ExecuteAsync(async ct =>
/// {
///     var reservation = await bookingEngine.CreateAsync(command, ct); // M2
///     db.Appointments.Add(...);                                       // M4
///     await db.SaveChangesAsync(ct);
/// }, ct);
/// </code>
/// </summary>
public interface IUnitOfWork
{
    Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken ct = default);

    Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default);
}
