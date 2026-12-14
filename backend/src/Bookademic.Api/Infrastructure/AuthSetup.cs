using System.Text;
using Bookademic.SharedKernel.Security;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.Tokens;

namespace Bookademic.Api.Infrastructure;

/// <summary>
/// JWT validation exactly as ADR-0002 §5: HS256, iss bookademic-api, aud bookademic-web, claims used as they are,
/// fallback policy = every endpoint needs a token unless it says .AllowAnonymous().
/// Issuing tokens (login) is US-02 in M1 Identity, not here.
/// </summary>
public static class AuthSetup
{
    public const string Issuer = "bookademic-api";
    public const string Audience = "bookademic-web";

    public static IServiceCollection AddBookademicAuth(this IServiceCollection services)
    {
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IConfiguration>((options, configuration) =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = Issuer,
                    ValidAudience = Audience,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:SigningKey"] ?? "")),
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    ClockSkew = TimeSpan.FromMinutes(1),
                    RoleClaimType = "role",
                    NameClaimType = "name"
                };
                options.Events = new JwtBearerEvents
                {
                    OnChallenge = async context =>
                    {
                        context.HandleResponse();
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        await WriteProblemAsync(context.HttpContext, 401, "Unauthorized",
                            "A valid access token is required.");
                    },
                    OnForbidden = context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status403Forbidden;
                        return WriteProblemAsync(context.HttpContext, 403, "Forbidden",
                            "Your role does not allow this action.");
                    }
                };
            });

        services.AddAuthorizationBuilder()
            .AddPolicy(Policies.StaffOnly, p => p.RequireRole(Roles.Instructor, Roles.ResearchAssistant))
            .AddPolicy(Policies.LabManagers, p => p.RequireRole(Roles.ResearchAssistant, Roles.Admin))
            .AddPolicy(Policies.SecretaryOrAdmin, p => p.RequireRole(Roles.Secretary, Roles.Admin))
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }

    /// <summary>ADR-0002: the API refuses to start without a signing key of at least 32 bytes.</summary>
    public static void EnsureSigningKey(IConfiguration configuration)
    {
        var key = configuration["Jwt:SigningKey"];
        if (string.IsNullOrEmpty(key) || Encoding.UTF8.GetByteCount(key) < 32)
            throw new InvalidOperationException(
                "Jwt:SigningKey (env Jwt__SigningKey) must be set and at least 32 bytes long (ADR-0002).");
    }

    private static Task WriteProblemAsync(HttpContext http, int status, string title, string detail)
    {
        var problems = http.RequestServices.GetRequiredService<IProblemDetailsService>();
        return problems.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = new ProblemDetails { Status = status, Title = title, Detail = detail }
        }).AsTask();
    }
}
