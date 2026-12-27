using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Bookademic.IntegrationTests.Identity;

/// <summary>
/// ADR-0006, NFR-SEC-08 (#141): the 6th login attempt within one minute from the same IP is 429 with problem details.
/// Every test starts its own API, so its counters are empty; ApiFactory switches the limit off for the other tests.
/// </summary>
[Collection(ApiCollection.Name)]
public class LoginRateLimitTests(ApiFactory api)
{
    private const string LoginUrl = "/api/v1/auth/login";
    private const string ClientIpHeader = "X-Test-Client-Ip";
    private const string Password = "CorrectHorse42!";

    private WebApplicationFactory<Program> StartLimitedApi() => api.WithWebHostBuilder(b =>
    {
        b.UseSetting("RateLimiting:Login:PermitLimit", "5");
        b.UseSetting("RateLimiting:Login:WindowSeconds", "60");
        b.ConfigureTestServices(s => s.AddSingleton<IStartupFilter, ClientIpFilter>());
    });

    private static async Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password, string ip)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, LoginUrl);
        request.Headers.Add(ClientIpHeader, ip);
        request.Content = JsonContent.Create(new { email, password });
        return await client.SendAsync(request);
    }

    private static string UnknownEmail() => $"nobody-{Guid.NewGuid():N}@ankarabilim.edu.tr";

    [Fact]
    public async Task The_6th_attempt_within_a_minute_is_429_with_problem_details()
    {
        await using var app = StartLimitedApi();
        var client = app.CreateClient();

        for (var i = 1; i <= 5; i++)
            (await LoginAsync(client, UnknownEmail(), "wrong-password", "192.0.2.1")).StatusCode
                .ShouldBe(HttpStatusCode.Unauthorized, $"attempt {i}");
        var sixth = await LoginAsync(client, UnknownEmail(), "wrong-password", "192.0.2.1");

        sixth.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        sixth.Content.Headers.ContentType?.MediaType.ShouldBe("application/problem+json");
        sixth.Headers.GetValues("Retry-After").Single().ShouldBe("60");
        using var body = JsonDocument.Parse(await sixth.Content.ReadAsStringAsync());
        body.RootElement.GetProperty("status").GetInt32().ShouldBe(429);
        body.RootElement.GetProperty("code").GetString().ShouldBe("TOO_MANY_REQUESTS");
        body.RootElement.GetProperty("detail").GetString().ShouldBe("Too many login attempts. Try again in a minute.");
    }

    [Fact]
    public async Task Another_address_and_other_endpoints_are_not_limited()
    {
        await using var app = StartLimitedApi();
        var client = app.CreateClient();
        var email = $"student-{Guid.NewGuid():N}@ankarabilim.edu.tr";
        for (var i = 0; i < 5; i++) await LoginAsync(client, email, "wrong-password", "192.0.2.1");

        // Registering from the limited address still works ...
        using var register = new HttpRequestMessage(HttpMethod.Post, "/api/v1/auth/register");
        register.Headers.Add(ClientIpHeader, "192.0.2.1");
        register.Content = JsonContent.Create(new { email, password = Password, fullName = "Ayşe Yılmaz" });
        (await client.SendAsync(register)).StatusCode.ShouldBe(HttpStatusCode.Created);

        // ... the right password does not help there, but the same user can log in from another address.
        (await LoginAsync(client, email, Password, "192.0.2.1")).StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        (await LoginAsync(client, email, Password, "192.0.2.2")).StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    /// <summary>The test server has no network connection, so the client address comes from a header (tests only).</summary>
    private sealed class ClientIpFilter : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use(async (context, following) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[ClientIpHeader].ToString(), out var ip))
                    context.Connection.RemoteIpAddress = ip;
                await following(context);
            });
            next(app);
        };
    }
}
