/**
 * Interface for the AuthService
 */

//
//  Imports
//

namespace Backend.BLL.Interfaces;

using Backend.Models;

//
//  Interface
//

public interface IAuthService
{
    Task<string> Register(string username, string email, string password);
    Task<(Guid, string)> Login(string email, string password, CancellationToken cancellationToken = default);
    Task<PersonalDataExport> ExportPersonalDataAsync(Guid userId, CancellationToken cancellationToken);
    Task<bool> IsTokenActiveAsync(string jti);
    Task<int> CleanupExpiredTokensAsync();
    Task Logout(string jti);
    Task<User?> GetUserById(string userId);
    Task<User> UpdateUsername(string userId, string username);
    Task ChangePassword(
        string userId,
        string currentJti,
        string currentPassword,
        string newPassword
    );
    Task DeleteAccount(string userId, string password);
}
