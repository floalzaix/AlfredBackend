/**
 * Checks leave-household outcomes and propagation of the caller and cancellation token.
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

public class HouseholdLeaveServiceTests
{
    //
    //  Methods
    //

    [Fact]
    public async Task Leave_WhenRemoved_ShouldForwardCallerAndCancellationToken()
    {
        var repository = new Mock<IHouseholdRepository>(MockBehavior.Strict);
        var householdId = Guid.NewGuid();
        var userId = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();
        repository.Setup(repo => repo.LeaveHouseholdAsync(householdId, userId, cancellation.Token))
            .ReturnsAsync(HouseholdLeaveResult.Left);

        await new HouseholdService(repository.Object).LeaveHouseholdAsync(
            householdId, userId, cancellation.Token);

        repository.Verify(repo => repo.LeaveHouseholdAsync(householdId, userId, cancellation.Token), Times.Once);
    }

    [Theory]
    [InlineData(HouseholdLeaveResult.LastAdmin,
        "Vous êtes le dernier administrateur de ce foyer. Promouvez un autre membre ou supprimez le foyer avant de le quitter.")]
    [InlineData(HouseholdLeaveResult.ConcurrentChange,
        "Les membres du foyer ont changé. Veuillez réessayer.")]
    public async Task Leave_WhenBlocked_ShouldExplainConflict(HouseholdLeaveResult result, string message)
    {
        var repository = new Mock<IHouseholdRepository>();
        repository.Setup(repo => repo.LeaveHouseholdAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(result);

        var exception = await Assert.ThrowsAsync<ConflictException>(() =>
            new HouseholdService(repository.Object).LeaveHouseholdAsync(Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal(message, exception.Message);
        Assert.Equal(409, exception.StatusCode);
    }

    [Fact]
    public async Task Leave_WhenNotMember_ShouldReturnNotFound()
    {
        var repository = new Mock<IHouseholdRepository>();
        repository.Setup(repo => repo.LeaveHouseholdAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(HouseholdLeaveResult.NotMember);

        var exception = await Assert.ThrowsAsync<NotFoundException>(() =>
            new HouseholdService(repository.Object).LeaveHouseholdAsync(Guid.NewGuid(), Guid.NewGuid()));

        Assert.Equal("Foyer introuvable ou vous n'en êtes pas membre.", exception.Message);
    }
}
