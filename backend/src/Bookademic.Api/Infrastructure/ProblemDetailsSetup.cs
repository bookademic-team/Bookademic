using Bookademic.SharedKernel.Errors;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Bookademic.Api.Infrastructure;

/// <summary>
/// Every error leaves the API as RFC 9457 problem+json with a "code" from the OpenAPI ErrorCode enum (C4 §3.3 rule 4).
/// Modules only throw DomainException; they never build responses for errors themselves.
/// </summary>
public static class ProblemDetailsSetup
{
    public static IServiceCollection AddBookademicProblemDetails(this IServiceCollection services)
    {
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            if (!problem.Extensions.ContainsKey("code") && ErrorCodes.ForStatus(problem.Status) is { } code)
                problem.Extensions["code"] = code;
            problem.Extensions.TryAdd("traceId", context.HttpContext.TraceIdentifier);
        });
        services.AddExceptionHandler<BookademicExceptionHandler>();
        return services;
    }
}

internal sealed class BookademicExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken ct)
    {
        var (status, code, title, detail) = exception switch
        {
            DomainException e => (e.Status, e.Code, Title(e.Status), e.Detail),

            // Second line of defence: the EXCLUDE constraint rejected a concurrent duplicate (SQLSTATE 23P01).
            DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } } =>
                (409, ErrorCodes.SlotUnavailable, "Conflict", "The time slot is no longer available."),
            PostgresException { SqlState: PostgresErrorCodes.ExclusionViolation } =>
                (409, ErrorCodes.SlotUnavailable, "Conflict", "The time slot is no longer available."),

            _ => (0, "", "", (string?)null)
        };
        if (status == 0) return false; // anything else → default 500 problem

        http.Response.StatusCode = status;
        var problem = new ProblemDetails { Status = status, Title = title, Detail = detail };
        problem.Extensions["code"] = code;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = problem,
            Exception = exception
        });
    }

    private static string Title(int status) => status switch
    {
        400 => "Bad Request",
        401 => "Unauthorized",
        403 => "Forbidden",
        404 => "Not Found",
        409 => "Conflict",
        _ => "Error"
    };
}
