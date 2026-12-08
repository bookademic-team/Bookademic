using Bookademic.SharedKernel.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Bookademic.IntegrationTests;

[Collection(ApiCollection.Name)]
public class SqlScriptRunnerTests(ApiFactory api)
{
    private async Task<long> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(api.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return Convert.ToInt64(await command.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Startup_created_the_four_module_schemas()
    {
        _ = api.Services; // starts the API, which applies the SQL files
        (await ScalarAsync("""
            SELECT count(*) FROM information_schema.schemata
            WHERE schema_name IN ('identity', 'booking', 'lab', 'office_hours')
            """)).ShouldBe(4);
    }

    [Fact]
    public async Task Applied_files_are_recorded_and_not_run_twice()
    {
        _ = api.Services;
        var before = await ScalarAsync("SELECT count(*) FROM public.schema_versions");
        before.ShouldBeGreaterThanOrEqualTo(4);

        // Running again (as on the next API start) must change nothing and must not fail.
        await api.Services.ApplySqlScriptsAsync();

        (await ScalarAsync("SELECT count(*) FROM public.schema_versions")).ShouldBe(before);
    }
}
