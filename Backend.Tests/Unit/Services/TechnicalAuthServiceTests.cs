using Backend.BLL;
using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

using Moq;

namespace Backend.Tests.Unit.Services;

/** TEC-04/05 business rules, without HTTP or persistence. */
public class TechnicalAuthServiceTests
{
    [Fact]
    public async Task LockedAccount_DoesNotCheckPasswordOrIssueToken()
    {
        var repo = new Mock<IAuthRepo>();
        var hasher = new Mock<IPasswordHasher<User>>(MockBehavior.Strict);
        repo.Setup(r => r.GetUserByEmail("locked@example.com")).ReturnsAsync(new User
        {
            Id = Guid.NewGuid(),
            LoginBlockedUntil = DateTime.UtcNow.AddMinutes(10)
        });
        var service = new AuthService(hasher.Object, repo.Object, Options.Create(new JwtConfig()), Mock.Of<ISupervisionLogger>());
        var error = await Assert.ThrowsAsync<LoginBlockedException>(() => service.Login("locked@example.com", "Password1!"));
        Assert.InRange(error.RetryAfterSeconds, 1, 600);
        repo.Verify(r => r.CreateUserToken(It.IsAny<UserToken>()), Times.Never);
    }

    [Fact]
    public async Task Export_UsesAuthenticatedIdAndPropagatesCancellation()
    {
        var id = Guid.NewGuid();
        using var cancellation = new CancellationTokenSource();
        var repo = new Mock<IAuthRepo>();
        var expected = new PersonalDataExport(DateTime.UtcNow, new PersonalDataProfile(id, "name", "mail@example.com", "User", false), []);
        repo.Setup(r => r.GetPersonalDataAsync(id, It.IsAny<DateTime>(), cancellation.Token)).ReturnsAsync(expected);
        var service = new AuthService(Mock.Of<IPasswordHasher<User>>(), repo.Object, Options.Create(new JwtConfig()), Mock.Of<ISupervisionLogger>());
        Assert.Same(expected, await service.ExportPersonalDataAsync(id, cancellation.Token));
        await Assert.ThrowsAsync<NotFoundException>(() => service.ExportPersonalDataAsync(Guid.NewGuid(), cancellation.Token));
    }
}
