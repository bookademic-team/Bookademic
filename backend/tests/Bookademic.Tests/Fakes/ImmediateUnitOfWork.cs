using Bookademic.SharedKernel.Persistence;

namespace Bookademic.Tests.Fakes;

/// <summary>IUnitOfWork that runs the work at once (no real transaction) and counts the calls.</summary>
internal sealed class ImmediateUnitOfWork : IUnitOfWork
{
    public int Calls { get; private set; }

    public async Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken ct = default)
    {
        Calls++;
        await work(ct);
    }

    public Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default)
    {
        Calls++;
        return work(ct);
    }
}
