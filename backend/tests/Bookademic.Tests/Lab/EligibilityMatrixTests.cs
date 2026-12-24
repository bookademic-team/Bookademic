using Bookademic.Booking.Contracts;
using Bookademic.Lab.Domain;
using Bookademic.Lab.Eligibility;
using Bookademic.SharedKernel.Errors;

namespace Bookademic.Tests.Lab;

/// <summary>
/// US-07 (#11): every combination of the lab access rules (resource exists, maintenance, lab approval, training).
/// The expected result follows the order of the contract and sequence/US-06.md:
/// 404 NOT_FOUND → 409 RESOURCE_IN_MAINTENANCE → 403 LAB_APPROVAL_REQUIRED → 403 TRAINING_REQUIRED → allowed.
/// The single branches are in LabEligibilityPolicyTests; this matrix proves that no combination is missed.
/// </summary>
public class EligibilityMatrixTests
{
    public static TheoryData<bool, ResourceStatus, bool, bool> AllCombinations()
    {
        var data = new TheoryData<bool, ResourceStatus, bool, bool>();
        foreach (var exists in new[] { true, false })
            foreach (var status in new[] { ResourceStatus.AVAILABLE, ResourceStatus.MAINTENANCE })
                foreach (var approval in new[] { true, false })
                    foreach (var training in new[] { true, false })
                        data.Add(exists, status, approval, training);
        return data; // 2 × 2 × 2 × 2 = 16 cases
    }

    [Theory]
    [MemberData(nameof(AllCombinations))]
    public void Decision_follows_the_contract_order(bool exists, ResourceStatus status, bool approval, bool training)
    {
        var (allowed, expectedStatus, expectedCode) = Expected(exists, status, approval, training);

        var result = LabEligibilityPolicy.Decide(exists, status, approval, training);

        result.Allowed.ShouldBe(allowed);
        if (allowed)
        {
            result.ShouldBe(EligibilityResult.Ok);
            return;
        }
        result.Status.ShouldBe(expectedStatus);
        result.ErrorCode.ShouldBe(expectedCode);
        result.Detail.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Only_one_of_the_16_combinations_is_allowed() =>
        AllCombinations()
            .Count(row => LabEligibilityPolicy.Decide((bool)row[0], (ResourceStatus)row[1], (bool)row[2], (bool)row[3]).Allowed)
            .ShouldBe(1);

    // Written separately from LabEligibilityPolicy on purpose, so the test does not repeat the code under test.
    private static (bool Allowed, int Status, string? Code) Expected(bool exists, ResourceStatus status, bool approval, bool training) =>
        (exists, status, approval, training) switch
        {
            (false, _, _, _) => (false, 404, ErrorCodes.NotFound),
            (true, ResourceStatus.MAINTENANCE, _, _) => (false, 409, ErrorCodes.ResourceInMaintenance),
            (true, ResourceStatus.AVAILABLE, false, _) => (false, 403, ErrorCodes.LabApprovalRequired),
            (true, ResourceStatus.AVAILABLE, true, false) => (false, 403, ErrorCodes.TrainingRequired),
            _ => (true, 0, null)
        };
}
