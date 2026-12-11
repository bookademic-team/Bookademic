using Microsoft.Extensions.Options;

namespace Bookademic.Identity.Services;

/// <summary>Decides whether an e-mail address belongs to the school (US-01, FR-M1-01).</summary>
public sealed class EmailDomainPolicy(IOptions<RegistrationOptions> options)
{
    private readonly string[] _domains = options.Value.AllowedEmailDomains
        .Select(d => d.Trim().TrimStart('@').ToLowerInvariant())
        .Where(d => d.Length > 0)
        .ToArray();

    public bool IsAllowed(string email)
    {
        var at = email.LastIndexOf('@');
        if (at <= 0 || at == email.Length - 1) return false;
        var domain = email[(at + 1)..].Trim().ToLowerInvariant();
        return _domains.Any(d => domain == d || domain.EndsWith("." + d, StringComparison.Ordinal));
    }
}
