using Bookademic.SharedKernel.Persistence;
using Npgsql;

namespace Bookademic.IntegrationTests;

[Collection(ApiCollection.Name)]
public class SqlScriptRunnerTests(ApiFactory api)
{
    private async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    [Fact]
    public async Task Startup_created_the_four_module_schemas()
    {
        _ = api.Services; // starts the API, which applies the SQL files
        Convert.ToInt64(await ScalarAsync("""
            SELECT count(*) FROM information_schema.schemata
            WHERE schema_name IN ('identity', 'booking', 'lab', 'office_hours')
            """)).ShouldBe(4);
    }

    [Fact]
    public async Task Applied_files_are_recorded_with_a_checksum_and_not_run_twice()
    {
        _ = api.Services;
        var before = Convert.ToInt64(await ScalarAsync("SELECT count(*) FROM public.schema_versions"));
        before.ShouldBeGreaterThanOrEqualTo(4);
        Convert.ToInt64(await ScalarAsync("SELECT count(*) FROM public.schema_versions WHERE checksum IS NULL")).ShouldBe(0);

        // Running again (as on the next API start) must change nothing and must not fail.
        await api.Services.ApplySqlScriptsAsync();

        Convert.ToInt64(await ScalarAsync("SELECT count(*) FROM public.schema_versions")).ShouldBe(before);
    }

    [Fact]
    public async Task An_applied_file_whose_content_changed_stops_startup()
    {
        _ = api.Services;
        const string Where = "module = 'booking' AND script = '001_create_booking_tables.sql'";
        var original = (string)(await ScalarAsync($"SELECT checksum FROM public.schema_versions WHERE {Where}"))!;
        try
        {
            // Simulate "someone edited a merged file": the recorded checksum no longer matches the file.
            await ScalarAsync($"UPDATE public.schema_versions SET checksum = repeat('0', 64) WHERE {Where}");

            var ex = await Should.ThrowAsync<InvalidOperationException>(() => api.Services.ApplySqlScriptsAsync());
            ex.Message.ShouldContain("booking/001_create_booking_tables.sql");
        }
        finally
        {
            await ScalarAsync($"UPDATE public.schema_versions SET checksum = '{original}' WHERE {Where}");
        }
    }
}
