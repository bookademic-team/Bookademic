using System.Net.Http.Headers;
using System.Text;
using Bookademic.SharedKernel.Events;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;

namespace Bookademic.IntegrationTests;

/// <summary>
/// Starts PostgreSQL 17 in Docker once per test run and the API in memory on top of it.
/// The SQL files of every module are applied at startup, exactly as in docker compose. Use it with [Collection(ApiCollection.Name)].
/// </summary>
public sealed class ApiFactory : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string SigningKey = "integration-test-signing-key-0123456789abcdef";

    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:17-alpine")
         .WithDatabase("bookademic")
         .WithUsername("bookademic")
         .WithPassword("bookademic")
         .Build();

    public string ConnectionString => _db.GetConnectionString();

    public async Task InitializeAsync()
    {
        await _db.StartAsync();
        // Program reads these while it builds the host.
        Environment.SetEnvironmentVariable("ConnectionStrings__Default", ConnectionString);
        Environment.SetEnvironmentVariable("Jwt__SigningKey", SigningKey);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        // Always about two months ahead, so tests that need slots of the next weeks also pass near the real semester end.
        builder.UseSetting("Semester:EndDate", DateTime.UtcNow.AddDays(60).ToString("yyyy-MM-dd"));
        // Tests insert past APPROVED reservations on purpose; HandoverEndpointTests calls NoShowService directly.
        builder.UseSetting("Booking:NoShow:Enabled", "false");
        // Tests insert past PENDING rows on purpose; the US-08 expiry job must not close them in the background.
        builder.UseSetting("Booking:PendingExpiry:Enabled", "false");
        // Every test request has the same client address; only LoginRateLimitTests tests the login limit (ADR-0006).
        builder.UseSetting("RateLimiting:Login:PermitLimit", "100000");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<ProbeEventRecorder>();
            services.AddScoped<IEventHandler<ProbeEvent>, ProbeEventHandler>();
        });
    }

    /// <summary>
    /// A valid access token as US-02 will issue it (ADR-0002: HS256, iss bookademic-api, aud bookademic-web,
    /// claims sub/role/name). Lets tests call protected endpoints before login exists.
    /// </summary>
    public static string CreateToken(Guid userId, string role, string name = "Test User") =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = "bookademic-api",
            Audience = "bookademic-web",
            Expires = DateTime.UtcNow.AddMinutes(60),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = userId.ToString(),
                ["role"] = role,
                ["name"] = name
            },
            SigningCredentials = new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)), SecurityAlgorithms.HmacSha256)
        });

    /// <summary>An HttpClient that sends a token for a new user with the given role, e.g. CreateClientAs(Roles.Student).</summary>
    public HttpClient CreateClientAs(string role, Guid? userId = null)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", CreateToken(userId ?? Guid.NewGuid(), role));
        return client;
    }

    /// <summary>A new DI scope with its own connection, e.g. to use a module DbContext directly.</summary>
    public AsyncServiceScope CreateScope() => Services.CreateAsyncScope();

    async Task IAsyncLifetime.DisposeAsync()
    {
        await base.DisposeAsync();
        await _db.DisposeAsync();
    }
}

[CollectionDefinition(Name)]
public sealed class ApiCollection : ICollectionFixture<ApiFactory>
{
    public const string Name = "api";
}
