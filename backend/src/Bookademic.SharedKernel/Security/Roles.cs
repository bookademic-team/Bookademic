namespace Bookademic.SharedKernel.Security;

/// <summary>The five roles of ADR-0002. The JWT claim "role" holds exactly one of these strings.</summary>
public static class Roles
{
    public const string Student = "STUDENT";
    public const string Instructor = "INSTRUCTOR";
    public const string ResearchAssistant = "RESEARCH_ASSISTANT";
    public const string Secretary = "SECRETARY";
    public const string Admin = "ADMIN";

    public static readonly IReadOnlyList<string> All = [Student, Instructor, ResearchAssistant, Secretary, Admin];
}

/// <summary>Named authorization policies (registered in the API host). Use with .RequireAuthorization(Policies.X).</summary>
public static class Policies
{
    /// <summary>INSTRUCTOR or RESEARCH_ASSISTANT (ADR-0002).</summary>
    public const string StaffOnly = "StaffOnly";

    /// <summary>RESEARCH_ASSISTANT or ADMIN: catalogue, approval queue, training (US-08, US-11, US-14).</summary>
    public const string LabManagers = "LabManagers";

    /// <summary>SECRETARY or ADMIN (US-20; the host check is done in the endpoint).</summary>
    public const string SecretaryOrAdmin = "SecretaryOrAdmin";
}

/// <summary>Named rate limiting policies (registered in the API host). Use with [EnableRateLimiting(RateLimitPolicies.X)].</summary>
public static class RateLimitPolicies
{
    /// <summary>Login attempts per client IP (ADR-0006).</summary>
    public const string Login = "login";
}
