using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Bookademic.SharedKernel.Persistence;

/// <summary>
/// Creates and changes the database from plain PostgreSQL files (no EF Core migrations).
/// <list type="bullet">
/// <item><c>Persistence/Sql/NNN_name.sql</c>: schema files, applied everywhere.</item>
/// <item><c>Persistence/Seed/NNN_name.sql</c>: synthetic demo data, applied only when
/// <c>Database:ApplySeedData</c> is true (Development and docker compose; never in tests).</item>
/// </list>
/// At API startup the files that have not run yet are applied in name order, each in its own transaction,
/// and recorded in <c>public.schema_versions</c> with a SHA-256 checksum. A file that has run is never run
/// again; if its content changes afterwards, startup fails with a clear message instead of silently skipping it.
/// So a merged file is never edited: a change is a new file with the next number.
/// </summary>
public static partial class SqlScriptRunner
{
    public const string SchemaFolder = "sql";
    public const string SeedFolder = "seed";

    private const long LockKey = 32_101_2026; // one API instance applies scripts at a time

    /// <summary>File names must look like 001_create_resources.sql (three digits, underscore, lowercase).</summary>
    [GeneratedRegex(@"^\d{3}_[a-z0-9_]+\.sql$")]
    public static partial Regex FileNamePattern();

    /// <summary>The embedded files of one folder ("sql" or "seed") of a module, in the order they are applied.</summary>
    public static IReadOnlyList<string> ScriptNames(Assembly moduleAssembly, string folder = SchemaFolder) =>
        moduleAssembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(folder + "/", StringComparison.Ordinal) && n.EndsWith(".sql", StringComparison.Ordinal))
            .Select(n => n[(folder.Length + 1)..])
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();

    public static string ReadScript(Assembly moduleAssembly, string name, string folder = SchemaFolder)
    {
        using var stream = moduleAssembly.GetManifestResourceStream(folder + "/" + name)
                           ?? throw new InvalidOperationException($"SQL file {folder}/{name} not found in {moduleAssembly.GetName().Name}.");
        using var reader = new StreamReader(stream); // drops a UTF-8 BOM
        return reader.ReadToEnd();
    }

    /// <summary>
    /// SHA-256 of the file text with line endings normalised to LF, so the same file gives the same
    /// checksum on Windows (Git may check it out with CRLF), Linux and in the Docker image.
    /// </summary>
    public static string Checksum(string sql) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(sql.Replace("\r\n", "\n"))));

    /// <summary>
    /// Applies every module's new schema files (modules in registration order: identity, booking, lab,
    /// office_hours), then, if <paramref name="includeSeedData"/>, every module's new seed files.
    /// </summary>
    public static async Task ApplySqlScriptsAsync(this IServiceProvider services, bool includeSeedData = false,
        CancellationToken ct = default)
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
                    checksum   char(64),
                    applied_at timestamptz  NOT NULL DEFAULT now(),
                    CONSTRAINT pk_schema_versions PRIMARY KEY (module, script)
                );
                ALTER TABLE public.schema_versions ADD COLUMN IF NOT EXISTS checksum char(64);
                """, ct);

            var folders = includeSeedData ? new[] { SchemaFolder, SeedFolder } : new[] { SchemaFolder };
            foreach (var folder in folders)              // all schema files of all modules before any seed file
                foreach (var module in modules)
                    await ApplyFolderAsync(connection, module, folder, logger, ct);
        }
        finally
        {
            await ExecuteAsync(connection, null, $"SELECT pg_advisory_unlock({LockKey})", CancellationToken.None);
        }
    }

    private static async Task ApplyFolderAsync(NpgsqlConnection connection, ModuleDbContextRegistration module,
        string folder, ILogger logger, CancellationToken ct)
    {
        var assembly = module.ContextType.Assembly;
        var applied = await AppliedScriptsAsync(connection, module.Schema, ct);

        foreach (var name in ScriptNames(assembly, folder))
        {
            var key = folder == SchemaFolder ? name : folder + "/" + name; // seed files are recorded as "seed/001_….sql"
            var sql = ReadScript(assembly, name, folder);
            var checksum = Checksum(sql);

            if (applied.TryGetValue(key, out var recorded))
            {
                if (recorded is null)
                {
                    // Row written before checksums existed: record the checksum now.
                    await RecordAsync(connection, null, "UPDATE public.schema_versions SET checksum = @checksum WHERE module = @module AND script = @script",
                        module.Schema, key, checksum, ct);
                }
                else if (!string.Equals(recorded.Trim(), checksum, StringComparison.Ordinal))
                {
                    throw new InvalidOperationException(
                        $"SQL file {module.Schema}/{key} was changed after it had been applied to this database. " +
                        "A merged SQL file must never be edited: revert the change and put it in a new file with the next number. " +
                        "(Local database only and the change is intended? Reset it with: docker compose down -v)");
                }
                continue;
            }

            await using var transaction = await connection.BeginTransactionAsync(ct);
            await ExecuteAsync(connection, transaction, sql, ct);
            await RecordAsync(connection, transaction,
                "INSERT INTO public.schema_versions (module, script, checksum) VALUES (@module, @script, @checksum)",
                module.Schema, key, checksum, ct);
            await transaction.CommitAsync(ct);
            logger.LogInformation("Applied SQL {Module}/{Script}", module.Schema, key);
        }
    }

    private static async Task<Dictionary<string, string?>> AppliedScriptsAsync(NpgsqlConnection connection, string module, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand("SELECT script, checksum FROM public.schema_versions WHERE module = @module", connection);
        command.Parameters.AddWithValue("module", module);
        var applied = new Dictionary<string, string?>(StringComparer.Ordinal);
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            applied[reader.GetString(0)] = await reader.IsDBNullAsync(1, ct) ? null : reader.GetString(1);
        return applied;
    }

    private static async Task RecordAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql,
        string module, string script, string checksum, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        command.Parameters.AddWithValue("module", module);
        command.Parameters.AddWithValue("script", script);
        command.Parameters.AddWithValue("checksum", checksum);
        await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, NpgsqlTransaction? transaction, string sql, CancellationToken ct)
    {
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        await command.ExecuteNonQueryAsync(ct);
    }
}
