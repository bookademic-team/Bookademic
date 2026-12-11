using Bookademic.Identity.Services;
using Microsoft.Extensions.Options;

namespace Bookademic.Tests.Identity;

public class EmailDomainPolicyTests
{
    private static EmailDomainPolicy Policy(params string[] domains) =>
        new(Options.Create(new RegistrationOptions { AllowedEmailDomains = domains }));

    [Theory]
    [InlineData("ayse@ankarabilim.edu.tr")]
    [InlineData("ayse.yilmaz@ogr.ankarabilim.edu.tr")]   // sub-domain of an allowed domain
    [InlineData("AYSE@ANKARABILIM.EDU.TR")]              // case does not matter
    [InlineData("  ayse@ankarabilim.edu.tr ")]
    public void School_addresses_are_allowed(string email) =>
        Policy("ankarabilim.edu.tr").IsAllowed(email).ShouldBeTrue();

    [Theory]
    [InlineData("ayse@gmail.com")]
    [InlineData("ayse@notankarabilim.edu.tr")]       // only a real sub-domain counts, not a suffix
    [InlineData("ayse@ankarabilim.edu.tr.evil.com")]
    [InlineData("ayse@")]
    [InlineData("@ankarabilim.edu.tr")]
    [InlineData("no-at-sign")]
    public void Other_addresses_are_rejected(string email) =>
        Policy("ankarabilim.edu.tr").IsAllowed(email).ShouldBeFalse();

    [Fact]
    public void Configured_domains_are_trimmed_and_may_start_with_at() =>
        Policy(" @School.Edu ", "").IsAllowed("x@school.edu").ShouldBeTrue();

    [Fact]
    public void Default_options_allow_the_school_domain() =>
        new EmailDomainPolicy(Options.Create(new RegistrationOptions())).IsAllowed("x@ankarabilim.edu.tr").ShouldBeTrue();
}
