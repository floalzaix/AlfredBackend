/**
 * Unit tests for HouseholdService.
 *
 * Covers member listing and invitation-code business rules
 * without hitting the database (Moq repository).
 */

//
//  Imports
//

namespace Backend.Tests.Unit.Services;

using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Moq;

//
//  Class
//

public class HouseholdServiceTests
{
    private readonly Mock<IHouseholdRepository> householdRepository = new();
    private readonly HouseholdService householdService;

    public HouseholdServiceTests()
    {
        this.householdService = new HouseholdService(
            this.householdRepository.Object);
    }

    [Fact]
    public async Task ListMembers_WhenCallerCannotAccessHousehold_ShouldThrowNotFound()
    {
        var householdId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        this.householdRepository
            .Setup(r => r.ListMembersForUserAsync(
                householdId,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(Array.Empty<HouseholdMemberInfo>());

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            this.householdService.ListMembersAsync(householdId, userId));

        Assert.Equal("Foyer introuvable ou inaccessible.", exception.Message);
    }

    [Fact]
    public async Task GetOrGenerateInvitationCode_WhenCallerIsNotAdmin_ShouldThrowForbidden()
    {
        var householdId = Guid.NewGuid();
        var userId = Guid.NewGuid();

        this.householdRepository
            .Setup(r => r.GetInvitationStateAsync(
                householdId,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdInvitationState(
                HouseholdRole.Member,
                null,
                null));

        await Assert.ThrowsAsync<ForbiddenException>(() =>
            this.householdService.GetOrGenerateInvitationCodeAsync(
                householdId,
                userId));
    }

    [Fact]
    public async Task GetOrGenerateInvitationCode_WhenActiveCodeExists_ShouldReturnIt()
    {
        var householdId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        const string activeCode = "ABCD2345EFGH6789";

        this.householdRepository
            .Setup(r => r.GetInvitationStateAsync(
                householdId,
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new HouseholdInvitationState(
                HouseholdRole.Admin,
                activeCode,
                DateTime.UtcNow.AddHours(2)));

        var code = await this.householdService.GetOrGenerateInvitationCodeAsync(
            householdId,
            userId);

        Assert.Equal(activeCode, code);
        this.householdRepository.Verify(
            r => r.TrySetInvitationCodeAsync(
                It.IsAny<Guid>(),
                It.IsAny<Guid>(),
                It.IsAny<string>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task JoinByInvitationCode_WhenCodeMissing_ShouldThrowNotFound()
    {
        var userId = Guid.NewGuid();

        this.householdRepository
            .Setup(r => r.AddMemberByCodeAsync(
                "ABCD2345EFGH6789",
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid?)null);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            this.householdService.JoinByInvitationCodeAsync(
                "abcd2345efgh6789",
                userId));

        Assert.Equal(
            "Code d’invitation invalide ou expiré.",
            exception.Message);
    }
}
