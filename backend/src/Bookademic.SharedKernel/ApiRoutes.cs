namespace Bookademic.SharedKernel;

/// <summary>Base path of the OpenAPI contract (servers: http://localhost:8080/api/v1).
/// Use it on every controller: [Route(ApiRoutes.Prefix + "/resources")].</summary>
public static class ApiRoutes
{
    public const string Prefix = "api/v1";
}
