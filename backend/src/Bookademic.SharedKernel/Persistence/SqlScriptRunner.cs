using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Bookademic.SharedKernel.Persistence;

/// <summary>
/// Creates and changes the database from plain PostgreSQL files (no EF Core migrations).
/// Every module keeps its files in <c>Persistence/Sql/</c>, named <c>000_…sql</c>, <c>001_…sql</c>, …
/// At API startup the files that have not run yet are applied in name order, each in its own
/// transaction, and recorded in <c>public.schema_versions</c>. A file that has run is never run again,
/// so a merged file must never be edited: a change is a new file with the next number.
/// </summary>
public static class SqlScriptRunner
{
    private const long LockKey = 32_101_2026; // one API instance applies scripts at a time

    /// <summary>The SQL files embedded in a module assembly, in the order they are applied.</summary>
    public static IReadOnlyList<string> ScriptNames(Assembly moduleAssembly) =>
        moduleAssembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("sql/", StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Select(n => n["sql/".Length..])
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    public static string ReadScript(Assembly moduleAssembly, string name)
    {
        using var stream = moduleAssembly.GetManifestResourceStream("sql/" + name)
                           ?? throw new InvalidOperationException($"SQL file {name} not found in {moduleAssembly.GetName().Name}.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Applies every module's new SQL files (modules in registration order: identity, booking, lab, office_hours).</summary>
    public static async Task ApplySqlScriptsAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        var dataSource = services.GetRequiredService<NpgsqlDataSource>();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(SqlScriptRunner));
        var modules = services.GetServices<ModuleDbContextRegistration>().ToList();

        await using var connection = await dataSource.OpenConnectionAsync(ct);
        await ExecuteAsync(connection, null, $"SELECT pg_advisory_lock({LockKey})", ct);
        try
        {
            await ExecuteAsync(connection, null, """
                CREATE TABLE IF NOT EXISTS public.schema_versions (
                    module     varchar(40)  NOT NULL,
                    script     varchar(200) NOT NULL,
                    applied_at timestamptz  NOT NULL DEFAULT now(),
                    CONSTRAINT pk_schema_versions PRIMARY KEY (module, script)
                )
                """, ct);

            foreach (var module in modules)
            {
                var assembly = module.ContextType.Assembly;
                var applied = await AppliedScriptsAsync(connection, module.Schema, ct);

                foreach (var name in ScriptNames(assembly).Where(n => !applied.Contains(n)))
                {
                    await using var transaction = await connection.BeginTransactionAsync(ct);
                    await ExecuteAsync(connection, transaction, ReadScript(assembly, name), ct);

                    await using (var record = new NpgsqlCommand(
                        "INSERT INTO public.schema_versions (module, script) VALUES (@module, @script)", connection, transaction))
                    {
                        record.Parameters.AddWithValue("module", module.Schema);
                        record.Parameters.AddWithValue("script", name);
                        await record.ExecuteNonQueryAsync(ct);
                    }

                    await transaction.CommitAsync(ct);
                    logger.LogInformation("Applied SQL {Module}/{Script}", module.Schema, name);
                }
            }
        }
        finally
        {
            await ExecuteAsync(connection, null, $"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
        }
    }

    private static async Task<HashSet<string>> AppliedScriptsAsync(NpgsqlConnection connection, string module, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT script FROM public.schema_versions WHERE module = @module", connection);
        command.Parameters.AddWithValue("module", module);
        var applied = new HashSet<string>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            applied.Add(reader.GetString(0));
        return applied;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(ct);
    }
}
