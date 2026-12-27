using Bookademic.Lab.Domain;

namespace Bookademic.Tests.Lab;

/// <summary>US-15 (#19), FR-M3-09, FR-M3-10, NFR-SEC-06: rules of the one-time handover code.</summary>
public class HandoverCodeTests
{
    private static readonly DateTimeOffset Now = new(2030, 3, 11, 7, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(15);

    private readonly HandoverCode _handover = new(Guid.NewGuid());

    private static string WrongFor(string code) => code == "000000" ? "000001" : "000000";

    [Fact]
    public void Code_has_six_digits_and_only_its_hash_is_kept()
    {
        var code = _handover.Renew(Now, Lifetime);

        code.ShouldMatch("^[0-9]{6}$");
        _handover.CodeHash.ShouldNotContain(code);
        _handover.CodeHash.Length.ShouldBeLessThanOrEqualTo(100);   // varchar(100)
        _handover.ExpiresAt.ShouldBe(Now + Lifetime);
    }

    [Fact]
    public void Correct_code_works_exactly_once()
    {
        var code = _handover.Renew(Now, Lifetime);

        _handover.TryUse(code, Now.AddMinutes(1)).ShouldBeTrue();
        _handover.UsedAt.ShouldBe(Now.AddMinutes(1));
        _handover.TryUse(code, Now.AddMinutes(2)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(-1, true)]   // the last second
    [InlineData(0, false)]   // exactly at the expiry time
    [InlineData(1, false)]
    public void Code_works_only_before_its_expiry_time(int secondsAfterExpiry, bool accepted)
    {
        var code = _handover.Renew(Now, Lifetime);

        _handover.TryUse(code, (Now + Lifetime).AddSeconds(secondsAfterExpiry)).ShouldBe(accepted);
    }

    [Theory]
    [InlineData(4, true)]
    [InlineData(5, false)]
    public void Fifth_wrong_attempt_makes_the_code_invalid(int wrongAttempts, bool accepted)
    {
        var code = _handover.Renew(Now, Lifetime);
        for (var i = 0; i < wrongAttempts; i++)
            _handover.TryUse(WrongFor(code), Now).ShouldBeFalse();

        _handover.TryUse(code, Now).ShouldBe(accepted);
    }

    [Fact]
    public void Attempts_after_the_limit_are_not_counted()
    {
        var code = _handover.Renew(Now, Lifetime);
        for (var i = 0; i < 7; i++)
            _handover.TryUse(WrongFor(code), Now);

        _handover.FailedAttempts.ShouldBe((short)HandoverCode.MaxFailedAttempts);   // ck_handover_codes_failed_attempts
    }

    [Fact]
    public void New_code_starts_again_with_no_failed_attempts()
    {
        var first = _handover.Renew(Now, Lifetime);
        for (var i = 0; i < 5; i++)
            _handover.TryUse(WrongFor(first), Now);

        var second = _handover.Renew(Now.AddMinutes(1), Lifetime);

        _handover.FailedAttempts.ShouldBe((short)0);
        _handover.TryUse(second, Now.AddMinutes(1)).ShouldBeTrue();
    }
}
