/**
 * Unit tests for AuthService.
 *
 * The repository and password hasher are mocked with Moq so
 * these tests only check the business rules of the service
 * (conflict, bad credentials, JWT claims, token revoke, …).
 */

//
//  Imports
//

namespace Backend.Tests.Unit.Services;

using Backend.BLL;
using Backend.BLL.Interfaces;
using Backend.BLL.Services;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;

using Moq;

using System.IdentityModel.Tokens.Jwt;

//
//  Class
//

public class AuthServiceTests
{
    //
    //  Properties
    //

    // 32 bytes Base64 (>= 44 chars) — matches JwtConfig rules.
    private const string TestJwtKey =
        "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA=";

    private readonly Mock<IAuthRepo> authRepo = new();
    private readonly Mock<IPasswordHasher<User>> passwordHasher = new();
    private readonly Mock<ISupervisionLogger> supervisionLogger = new();
    private readonly AuthService authService;

    //
    //  Constructor
    //

    public AuthServiceTests()
    {
        this.authRepo.Setup(r => r.ResetLoginFailuresAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var jwtOptions = Options.Create(new JwtConfig
        {
            Issuer = "alfred_backend_test",
            Audience = "alfred_backend_test",
            Key = TestJwtKey,
            ExpirationTime = 60
        });

        this.authService = new AuthService(
            this.passwordHasher.Object,
            this.authRepo.Object,
            jwtOptions,
            this.supervisionLogger.Object
        );
    }

    //
    //  Methods — Register
    //

    [Fact]
    public async Task Register_WhenEmailAlreadyExists_ShouldThrowConflict()
    {
        this.authRepo
            .Setup(r => r.GetUserByEmail("taken@example.com"))
            .ReturnsAsync(new User
            {
                Id = Guid.NewGuid(),
                Username = "existing",
                Email = "taken@example.com",
                PasswordHash = "hash",
                Role = "User"
            });

        ConflictException ex = await Assert.ThrowsAsync<ConflictException>(
            () => this.authService.Register(
                "new-user",
                "taken@example.com",
                "Password1!"
            )
        );

        Assert.Equal("Email déjà utilisé.", ex.Message);
        Assert.Equal(409, ex.StatusCode);
        this.authRepo.Verify(
            r => r.CreateUser(It.IsAny<User>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Register_WhenEmailIsFree_ShouldPersistHashedUserAndReturnJwt()
    {
        User? createdUser = null;
        UserToken? createdToken = null;

        this.authRepo
            .Setup(r => r.GetUserByEmail("free@example.com"))
            .ReturnsAsync((User?)null);
        this.passwordHasher
            .Setup(h => h.HashPassword(It.IsAny<User>(), "Password1!"))
            .Returns("hashed-password");
        this.authRepo
            .Setup(r => r.CreateUser(It.IsAny<User>()))
            .Callback<User>(user => createdUser = user)
            .Returns(Task.CompletedTask);
        this.authRepo
            .Setup(r => r.CreateUserToken(It.IsAny<UserToken>()))
            .Callback<UserToken>(token => createdToken = token)
            .Returns(Task.CompletedTask);

        string jwt = await this.authService.Register(
            "alice",
            "free@example.com",
            "Password1!"
        );

        Assert.NotNull(createdUser);
        Assert.Equal("alice", createdUser!.Username);
        Assert.Equal("free@example.com", createdUser.Email);
        Assert.Equal("hashed-password", createdUser.PasswordHash);
        Assert.Equal("User", createdUser.Role);
        Assert.NotEqual("Password1!", createdUser.PasswordHash);

        Assert.NotNull(createdToken);
        Assert.Equal(createdUser.Id, createdToken!.UserId);
        Assert.False(string.IsNullOrWhiteSpace(createdToken.Jti));
        Assert.True(createdToken.ExpiresAt > DateTime.UtcNow);

        JwtSecurityToken parsed = new JwtSecurityTokenHandler()
            .ReadJwtToken(jwt);

        Assert.Equal("alfred_backend_test", parsed.Issuer);
        Assert.Contains("alfred_backend_test", parsed.Audiences);
        Assert.Equal(
            createdUser.Id.ToString(),
            parsed.Claims.First(
                c => c.Type == JwtRegisteredClaimNames.Sub
            ).Value
        );
        Assert.Equal(
            "alice",
            parsed.Claims.First(c => c.Type == "name").Value
        );
        Assert.Equal(
            "User",
            parsed.Claims.First(c => c.Type == "role").Value
        );
        Assert.Equal(
            createdToken.Jti,
            parsed.Claims.First(
                c => c.Type == JwtRegisteredClaimNames.Jti
            ).Value
        );
    }

    //
    //  Methods — Login
    //

    [Fact]
    public async Task Login_WhenUserMissing_ShouldThrowUnauthorized()
    {
        this.authRepo
            .Setup(r => r.GetUserByEmail("unknown@example.com"))
            .ReturnsAsync((User?)null);

        UnauthorizedException ex = await Assert.ThrowsAsync<UnauthorizedException>(
            () => this.authService.Login(
                "unknown@example.com",
                "Password1!"
            )
        );

        // Same message as a wrong password on purpose
        // (do not leak whether the email exists).
        Assert.Equal("Mot de passe invalide.", ex.Message);
        Assert.Equal(401, ex.StatusCode);
        this.authRepo.Verify(
            r => r.CreateUserToken(It.IsAny<UserToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Login_WhenPasswordIsWrong_ShouldThrowUnauthorized()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "alice",
            Email = "alice@example.com",
            PasswordHash = "hashed",
            Role = "User"
        };

        this.authRepo
            .Setup(r => r.GetUserByEmail(user.Email))
            .ReturnsAsync(user);
        this.passwordHasher
            .Setup(h => h.VerifyHashedPassword(
                user,
                user.PasswordHash,
                "WrongPass1!"
            ))
            .Returns(PasswordVerificationResult.Failed);

        UnauthorizedException ex = await Assert.ThrowsAsync<UnauthorizedException>(
            () => this.authService.Login(user.Email, "WrongPass1!")
        );

        Assert.Equal("Mot de passe invalide.", ex.Message);
        this.authRepo.Verify(
            r => r.CreateUserToken(It.IsAny<UserToken>()),
            Times.Never
        );
    }

    [Fact]
    public async Task Login_WhenCredentialsAreValid_ShouldReturnUserIdAndPersistToken()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "alice",
            Email = "alice@example.com",
            PasswordHash = "hashed",
            Role = "User"
        };
        UserToken? createdToken = null;

        this.authRepo
            .Setup(r => r.GetUserByEmail(user.Email))
            .ReturnsAsync(user);
        this.passwordHasher
            .Setup(h => h.VerifyHashedPassword(
                user,
                user.PasswordHash,
                "Password1!"
            ))
            .Returns(PasswordVerificationResult.Success);
        this.authRepo
            .Setup(r => r.CreateUserToken(It.IsAny<UserToken>()))
            .Callback<UserToken>(token => createdToken = token)
            .Returns(Task.CompletedTask);

        (Guid userId, string jwt) = await this.authService.Login(
            user.Email,
            "Password1!"
        );

        Assert.Equal(user.Id, userId);
        Assert.False(string.IsNullOrWhiteSpace(jwt));
        Assert.NotNull(createdToken);
        Assert.Equal(user.Id, createdToken!.UserId);

        JwtSecurityToken parsed = new JwtSecurityTokenHandler()
            .ReadJwtToken(jwt);

        Assert.Equal(
            user.Id.ToString(),
            parsed.Claims.First(
                c => c.Type == JwtRegisteredClaimNames.Sub
            ).Value
        );
        Assert.Equal(
            createdToken.Jti,
            parsed.Claims.First(
                c => c.Type == JwtRegisteredClaimNames.Jti
            ).Value
        );
    }

    //
    //  Methods — Token helpers
    //

    [Fact]
    public async Task IsTokenActiveAsync_ShouldAskTheRepository()
    {
        this.authRepo
            .Setup(r => r.ExistsUserTokenByJti("active-jti"))
            .ReturnsAsync(true);

        bool isActive = await this.authService.IsTokenActiveAsync(
            "active-jti"
        );

        Assert.True(isActive);
        this.authRepo.Verify(
            r => r.ExistsUserTokenByJti("active-jti"),
            Times.Once
        );
    }

    [Fact]
    public async Task Logout_ShouldDeleteTokenByJti()
    {
        this.authRepo
            .Setup(r => r.DeleteUserToken("to-revoke"))
            .Returns(Task.CompletedTask);

        await this.authService.Logout("to-revoke");

        this.authRepo.Verify(
            r => r.DeleteUserToken("to-revoke"),
            Times.Once
        );
    }

    [Fact]
    public async Task CleanupExpiredTokensAsync_ShouldReturnDeletedCount()
    {
        this.authRepo
            .Setup(r => r.DeleteExpiredUserTokensAsync())
            .ReturnsAsync(3);

        int deleted = await this.authService.CleanupExpiredTokensAsync();

        Assert.Equal(3, deleted);
    }

    [Fact]
    public async Task GetUserById_ShouldReturnRepositoryResult()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "alice",
            Email = "alice@example.com",
            PasswordHash = "hashed",
            Role = "User"
        };

        this.authRepo
            .Setup(r => r.GetUserById(user.Id.ToString()))
            .ReturnsAsync(user);

        User? result = await this.authService.GetUserById(
            user.Id.ToString()
        );

        Assert.Same(user, result);
    }

    //
    //  Methods — Profile (AUTH-05, AUTH-06, AUTH-07)
    //

    [Fact]
    public async Task UpdateUsername_WhenTaken_ShouldThrowConflict()
    {
        User user = this.SetupUser();
        this.authRepo
            .Setup(r => r.ExistsUsername("bob", user.Id))
            .ReturnsAsync(true);

        ConflictException ex = await Assert.ThrowsAsync<ConflictException>(
            () => this.authService.UpdateUsername(user.Id.ToString(), " bob ")
        );

        Assert.Equal(409, ex.StatusCode);
        this.authRepo.Verify(r => r.UpdateUser(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task UpdateUsername_WhenFree_ShouldSaveTrimmedName()
    {
        User user = this.SetupUser();
        this.authRepo
            .Setup(r => r.ExistsUsername("bob", user.Id))
            .ReturnsAsync(false);

        User result = await this.authService.UpdateUsername(
            user.Id.ToString(),
            "  bob "
        );

        Assert.Equal("bob", result.Username);
        this.authRepo.Verify(r => r.UpdateUser(user), Times.Once);
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordWrong_ShouldThrowForbidden()
    {
        User user = this.SetupUser();
        this.SetupPasswordCheck(user, "Wrong1!", PasswordVerificationResult.Failed);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => this.authService.ChangePassword(
                user.Id.ToString(),
                "current-jti",
                "Wrong1!",
                "NewPassword1!"
            )
        );

        this.authRepo.Verify(r => r.UpdateUser(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task ChangePassword_WhenCurrentPasswordValid_ShouldHashAndRevokeOtherSessions()
    {
        User user = this.SetupUser();
        this.SetupPasswordCheck(user, "Password1!", PasswordVerificationResult.Success);
        this.passwordHasher
            .Setup(h => h.HashPassword(user, "NewPassword1!"))
            .Returns("new-hash");

        await this.authService.ChangePassword(
            user.Id.ToString(),
            "current-jti",
            "Password1!",
            "NewPassword1!"
        );

        Assert.Equal("new-hash", user.PasswordHash);
        this.authRepo.Verify(r => r.UpdateUser(user), Times.Once);
        this.authRepo.Verify(
            r => r.DeleteUserTokensExcept(user.Id, "current-jti"),
            Times.Once
        );
    }

    [Fact]
    public async Task DeleteAccount_WhenLastAdminOfHousehold_ShouldThrowConflict()
    {
        User user = this.SetupUser();
        this.SetupPasswordCheck(user, "Password1!", PasswordVerificationResult.Success);
        this.authRepo
            .Setup(r => r.GetHouseholdsWhereLastAdmin(user.Id))
            .ReturnsAsync(["Maison"]);

        ConflictException ex = await Assert.ThrowsAsync<ConflictException>(
            () => this.authService.DeleteAccount(user.Id.ToString(), "Password1!")
        );

        Assert.Contains("Maison", ex.Message);
        this.authRepo.Verify(r => r.DeleteUser(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAccount_WhenPasswordWrong_ShouldThrowForbidden()
    {
        User user = this.SetupUser();
        this.SetupPasswordCheck(user, "Wrong1!", PasswordVerificationResult.Failed);

        await Assert.ThrowsAsync<ForbiddenException>(
            () => this.authService.DeleteAccount(user.Id.ToString(), "Wrong1!")
        );

        this.authRepo.Verify(r => r.DeleteUser(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task DeleteAccount_WhenAllowed_ShouldDeleteUser()
    {
        User user = this.SetupUser();
        this.SetupPasswordCheck(user, "Password1!", PasswordVerificationResult.Success);
        this.authRepo
            .Setup(r => r.GetHouseholdsWhereLastAdmin(user.Id))
            .ReturnsAsync([]);

        await this.authService.DeleteAccount(user.Id.ToString(), "Password1!");

        this.authRepo.Verify(r => r.DeleteUser(user), Times.Once);
    }

    //
    //  Helpers
    //

    private User SetupUser()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "alice",
            Email = "alice@example.com",
            PasswordHash = "hashed",
            Role = "User"
        };

        this.authRepo
            .Setup(r => r.GetUserById(user.Id.ToString()))
            .ReturnsAsync(user);

        return user;
    }

    private void SetupPasswordCheck(
        User user,
        string password,
        PasswordVerificationResult result
    )
    {
        this.passwordHasher
            .Setup(h => h.VerifyHashedPassword(user, "hashed", password))
            .Returns(result);
    }

    //
    //  Methods — SUP-03 / SUP-04
    //

    [Fact]
    public async Task Login_WhenAccountSuspended_ShouldThrowForbiddenAndLog()
    {
        var user = new User
        {
            Id = Guid.NewGuid(),
            Username = "spammer",
            Email = "spam@example.com",
            PasswordHash = "hashed",
            Role = "User",
            IsSuspended = true
        };
        this.authRepo.Setup(r => r.GetUserByEmail(user.Email)).ReturnsAsync(user);
        this.passwordHasher
            .Setup(h => h.VerifyHashedPassword(user, "hashed", "Password1!"))
            .Returns(PasswordVerificationResult.Success);

        ForbiddenException ex = await Assert.ThrowsAsync<ForbiddenException>(
            () => this.authService.Login(user.Email, "Password1!"));

        Assert.Contains("suspendu", ex.Message);
        this.authRepo.Verify(r => r.CreateUserToken(It.IsAny<UserToken>()), Times.Never);
        this.supervisionLogger.Verify(s => s.LogAsync(
            SupervisionLogType.Security, SupervisionLogLevel.Warning, It.IsAny<string>(),
            user.Id, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ShouldLogASecurityWarning()
    {
        this.authRepo.Setup(r => r.GetUserByEmail("ghost@example.com")).ReturnsAsync((User?)null);

        await Assert.ThrowsAsync<UnauthorizedException>(
            () => this.authService.Login("ghost@example.com", "Password1!"));

        this.supervisionLogger.Verify(s => s.LogAsync(
            SupervisionLogType.Security, SupervisionLogLevel.Warning,
            It.Is<string>(m => m.Contains("ghost@example.com")), null, null, It.IsAny<CancellationToken>()),
            Times.Once);
    }
}
