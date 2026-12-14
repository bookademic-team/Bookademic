using System.Data;
using System.Data.Common;
using Bookademic.SharedKernel.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.SharedKernel.Persistence;

internal sealed class UnitOfWork(
    DbConnection connection,
    EventPublisher events,
    IEnumerable<ModuleDbContextRegistration> modules,
    IServiceProvider services) : IUnitOfWork
{
    private DbTransaction? _current;

    public async Task ExecuteAsync(Func<CancellationToken, Task> work, CancellationToken ct = default) =>
        await ExecuteAsync<bool>(async token => { await work(token); return true; }, ct);

    public async Task<T> ExecuteAsync<T>(Func<CancellationToken, Task<T>> work, CancellationToken ct = default)
    {
        if (_current is not null)
            return await work(ct); // nested: join the outer transaction

        if (connection.State != ConnectionState.Open)
            await connection.OpenAsync(ct);

        var contexts = modules
            .Select(m => (ModuleDbContext)services.GetRequiredService(m.ContextType))
            .ToList();

        await using var transaction = await connection.BeginTransactionAsync(ct);
        _current = transaction;
        events.BeginBuffering();
        try
        {
            foreach (var context in contexts)
                await context.Database.UseTransactionAsync(transaction, ct);

            var result = await work(ct);
            await transaction.CommitAsync(ct);
            Detach(contexts);
            await events.FlushAsync(ct);
            return result;
        }
        catch
        {
            events.DiscardBuffered();
            Detach(contexts);
            throw; // disposing the transaction rolls it back
        }
    }

    private void Detach(List<ModuleDbContext> contexts)
    {
        _current = null;
        foreach (var context in contexts)
            context.Database.UseTransaction(null);
    }
}
