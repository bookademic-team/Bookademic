namespace Bookademic.Identity.Services;

/// <summary>
/// Registration settings of M1 Identity, section "Identity" in configuration (env: Identity__AllowedEmailDomains__0=...).
/// </summary>
public sealed class RegistrationOptions
{
    public const string SectionName = "Identity";

    /// <summary>
    /// School e-mail domains allowed to self-register (FR-M1-01). A sub-domain of an allowed domain is also
    /// allowed, so "ankarabilim.edu.tr" accepts both "x@ankarabilim.edu.tr" and "x@ogr.ankarabilim.edu.tr".
    /// The default is the school's domain; override it per environment if needed.
    /// </summary>
    public string[] AllowedEmailDomains { get; set; } = ["ankarabilim.edu.tr"];
}
