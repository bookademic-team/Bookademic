using System.Globalization;
using System.Threading.RateLimiting;
using Bookademic.SharedKernel.Errors;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Bookademic.Api.Infrastructure;

/// <summary>
/// ADR-0006 (NFR-SEC-08): at most 5 login attempts per minute and client IP; the next one is 429 TOO_MANY_REQUESTS.
/// Only actions with [EnableRateLimiting(RateLimitPolicies.Login)] are limited. Settings:
/// RateLimiting:Login:PermitLimit (default 5) and RateLimiting:Login:WindowSeconds (default 60).
/// </summary>
public static class LoginRateLimitSetup
{
    private const int DefaultPermitLimit = 5;
    private const int DefaultWindowSeconds = 60;

    public static IServiceCollection AddBookademicLoginRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = (context, _) => WriteProblemAsync(context.HttpContext);
            options.AddPolicy(RateLimitPolicies.Login, http =>
            {
                // Per IP and not per account: otherwise anybody could lock a user out with wrong passwords (ADR-0006 §5).
                var client = http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
                var configuration = http.RequestServices.GetRequiredService<IConfiguration>();
                return RateLimitPartition.GetFixedWindowLimiter(client, _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = configuration.GetValue("RateLimiting:Login:PermitLimit", DefaultPermitLimit),
                    Window = TimeSpan.FromSeconds(WindowSeconds(configuration)),
                    QueueLimit = 0
                });
            });
        });

    private static int WindowSeconds(IConfiguration configuration) =>
        configuration.GetValue("RateLimiting:Login:WindowSeconds", DefaultWindowSeconds);

    private static async ValueTask WriteProblemAsync(HttpContext http)
    {
        var configuration = http.RequestServices.GetRequiredService<IConfiguration>();
        http.Response.Headers.RetryAfter = WindowSeconds(configuration).ToString(CultureInfo.InvariantCulture);

        var problem = new ProblemDetails
        {
            Status = StatusCodes.Status429TooManyRequests,
            Title = "Too Many Requests",
            Detail = "Too many login attempts. Try again in a minute."
        };
        problem.Extensions["code"] = ErrorCodes.TooManyRequests;
        await http.RequestServices.GetRequiredService<IProblemDetailsService>()
            .TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = problem });
    }
}
