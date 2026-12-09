/**
 * Service for the authentication of the user.
 * 
 * It is meant to validate the user's credentials and
 * return a token if the credentials are valid.
 * 
 * The auth uses JWT Bearer tokens (local validation, no
 * external auth server).
 * 
 * It also allow to register a new user given a username
 * and the personal information.
 */

//
//  Imports
//

namespace Backend.BLL.Services;

using Backend.BLL.Interfaces;
using Backend.DAL.Interfaces;
using Backend.Models;
using Backend.Models.Exceptions;

using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;

//
//  Class
//


public class AuthService(
    IPasswordHasher<User> passwordHasher,
    IAuthRepo userRepository,
    IOptions<JwtConfig> jwtConfig,
    ISupervisionLogger supervisionLogger,
    TimeProvider? timeProvider = null
) : IAuthService
{
    //
    //  Properties
    //

    private readonly IPasswordHasher<User> passwordHasher = passwordHasher;
    private readonly IAuthRepo userRepository = userRepository;
    private readonly JwtConfig jwtConfig = jwtConfig.Value;

    //
    //  Methods
    //

    public async Task<string> Register(
        string username,
        string email,
        string password
    )
    {
        User? existingUser = await this.userRepository.GetUserByEmail(
            email
        );

        if (existingUser is not null)
        {
            throw new ConflictException("Email déjà utilisé.");
        }

        var user = new User
        {
            Username = username,
            Email = email,
            PasswordHash = string.Empty,
            Role = "User"
        };

        user.PasswordHash = passwordHasher.HashPassword(user, password);

        await this.userRepository.CreateUser(user);
        await supervisionLogger.LogAsync(
            SupervisionLogType.Account, SupervisionLogLevel.Info,
            $"Nouveau compte « {user.Username} ».", userId: user.Id);

        return await this.generateToken(user);
    }

    public async Task<PersonalDataExport> ExportPersonalDataAsync(Guid userId, CancellationToken cancellationToken) =>
        await userRepository.GetPersonalDataAsync(userId, (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime, cancellationToken)
            ?? throw new NotFoundException("Utilisateur introuvable.");

    public async Task<(Guid, string)> Login(string email, string password, CancellationToken cancellationToken = default)
    {
        User? user = await this.userRepository.GetUserByEmail(email);
        var now = (timeProvider ?? TimeProvider.System).GetUtcNow().UtcDateTime;
        if (user?.LoginBlockedUntil > now)
            throw new LoginBlockedException((int)Math.Ceiling((user.LoginBlockedUntil.Value - now).TotalSeconds));

        bool isPasswordValid = user is not null
            && passwordHasher.VerifyHashedPassword(
                user,
                user.PasswordHash,
                password
            ) == PasswordVerificationResult.Success;

        if (!isPasswordValid)
        {
            if (user is not null)
            {
                var until = await userRepository.RecordLoginFailureAsync(user.Id, now, cancellationToken);
                if (until > now)
                    throw new LoginBlockedException((int)Math.Ceiling((until.Value - now).TotalSeconds));
            }
            await supervisionLogger.LogAsync(
                SupervisionLogType.Security, SupervisionLogLevel.Warning,
                $"Échec de connexion pour « {email} ».", userId: user?.Id);
            throw new UnauthorizedException("Mot de passe invalide.");
        }

        // SUP-03: checked after the password, so the suspension is only
        // revealed to the account owner.
        if (user!.IsSuspended)
        {
            await supervisionLogger.LogAsync(
                SupervisionLogType.Security, SupervisionLogLevel.Warning,
                $"Tentative de connexion du compte suspendu « {user.Username} ».", userId: user.Id);
            throw new ForbiddenException(
                "Ce compte est suspendu. Contactez l'administrateur de la plateforme.");
        }

        if (!await userRepository.ResetLoginFailuresAsync(user.Id, now, cancellationToken))
            throw new LoginBlockedException(900);

        await supervisionLogger.LogAsync(
            SupervisionLogType.Security, SupervisionLogLevel.Info,
            $"Connexion de « {user.Username} ».", userId: user.Id);

        return (user.Id, await this.generateToken(user));
    }

    private async Task<string> generateToken(User user)
    {
        var key = new SymmetricSecurityKey(
            Convert.FromBase64String(jwtConfig.Key!)
        );

        string jti = Guid.NewGuid().ToString();
        DateTime expiresAt = DateTime.UtcNow.AddMinutes(
            jwtConfig.ExpirationTime
        );

        var token = new JwtSecurityToken(
            issuer: jwtConfig.Issuer,
            audience: jwtConfig.Audience,
            claims: [
                new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
                new Claim("name", user.Username),
                new Claim("role", user.Role),
                new Claim(JwtRegisteredClaimNames.Jti, jti),
            ],
            // We could created a refresh token system
            // to avoid the user to login again and again every hour.
            // But for the sake of simplicity for this project, we will
            // just use a JWT token that expires every hour.
            expires: expiresAt,
            signingCredentials: new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256
            )
        );

        // Persists the token id to the database to handle the logout process.
        await this.userRepository.CreateUserToken(new UserToken
        {
            Id = Guid.NewGuid(),
            Jti = jti,
            UserId = user.Id,
            ExpiresAt = expiresAt
        });

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public async Task<bool> IsTokenActiveAsync(string jti)
    {
        return await this.userRepository.ExistsUserTokenByJti(jti);
    }

    public async Task<int> CleanupExpiredTokensAsync()
    {
        return await this.userRepository.DeleteExpiredUserTokensAsync();
    }

    public async Task Logout(string jti)
    {
        await this.userRepository.DeleteUserToken(jti);
    }

    public async Task<User?> GetUserById(string userId)
    {
        return await this.userRepository.GetUserById(userId);
    }

    /**
     * AUTH-05: change the username shown to the other members.
     *
     * Usernames are unique, case-insensitive (409 otherwise). The
     * "name" claim of already issued tokens keeps the old value until
     * the next login; clients read the profile from /auth/me.
     */
    public async Task<User> UpdateUsername(string userId, string username)
    {
        User user = await this.getUserOrThrow(userId);
        string trimmed = username.Trim();

        if (trimmed == user.Username)
        {
            return user;
        }

        if (await this.userRepository.ExistsUsername(trimmed, user.Id))
        {
            throw new ConflictException("Ce nom d'utilisateur est déjà pris.");
        }

        user.Username = trimmed;
        await this.userRepository.UpdateUser(user);

        return user;
    }

    /**
     * AUTH-06: change the password from the profile.
     *
     * The current password is required (403 if wrong, not 401, so the
     * client does not take it for an expired session). Every other
     * session is revoked; the one making the request stays valid.
     */
    public async Task ChangePassword(
        string userId,
        string currentJti,
        string currentPassword,
        string newPassword
    )
    {
        User user = await this.getUserOrThrow(userId);

        this.verifyPasswordOrThrow(
            user,
            currentPassword,
            "Le mot de passe actuel est incorrect."
        );

        user.PasswordHash = passwordHasher.HashPassword(user, newPassword);
        await this.userRepository.UpdateUser(user);
        await this.userRepository.DeleteUserTokensExcept(user.Id, currentJti);
    }

    /**
     * AUTH-07: delete the account after a password confirmation.
     *
     * A household must always keep an admin: if the user is its last
     * one, they must first promote someone or delete the household.
     * Memberships and tokens are removed by the FK cascade.
     */
    public async Task DeleteAccount(string userId, string password)
    {
        User user = await this.getUserOrThrow(userId);

        this.verifyPasswordOrThrow(
            user,
            password,
            "Mot de passe incorrect."
        );

        List<string> blockingHouseholds =
            await this.userRepository.GetHouseholdsWhereLastAdmin(user.Id);

        if (blockingHouseholds.Count > 0)
        {
            throw new ConflictException(
                "Vous êtes le dernier administrateur de : "
                + string.Join(", ", blockingHouseholds)
                + ". Nommez un autre administrateur ou supprimez ces foyers avant de supprimer votre compte."
            );
        }

        await this.userRepository.DeleteUser(user);
        await supervisionLogger.LogAsync(
            SupervisionLogType.Account, SupervisionLogLevel.Info,
            $"Compte « {user.Username} » supprimé par son propriétaire.", userId: user.Id);
    }

    //
    //  Helpers
    //

    private async Task<User> getUserOrThrow(string userId)
    {
        return await this.userRepository.GetUserById(userId)
            ?? throw new NotFoundException("Utilisateur introuvable.");
    }

    private void verifyPasswordOrThrow(
        User user,
        string password,
        string forbiddenMessage
    )
    {
        PasswordVerificationResult result = passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            password
        );

        if (result == PasswordVerificationResult.Failed)
        {
            throw new ForbiddenException(forbiddenMessage);
        }
    }
}
