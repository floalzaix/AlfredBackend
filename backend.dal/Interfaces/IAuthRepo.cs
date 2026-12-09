/**
 * Interface for the AuthRepo.
 */

//
//  Imports
//

namespace Backend.DAL.Interfaces;

using Backend.Models;

//
//  Interface
//

public interface IAuthRepo
{
    Task<DateTime?> RecordLoginFailureAsync(Guid userId, DateTime now, CancellationToken cancellationToken);
    Task<bool> ResetLoginFailuresAsync(Guid userId, DateTime now, CancellationToken cancellationToken);
    Task<PersonalDataExport?> GetPersonalDataAsync(Guid userId, DateTime exportedAt, CancellationToken cancellationToken);
    public Task CreateUser(User user);
    public Task<User?> GetUserByEmail(string email);
    public Task CreateUserToken(UserToken userToken);
    public Task<bool> ExistsUserTokenByJti(string jti);
    public Task DeleteUserToken(string jti);
    public Task<int> DeleteExpiredUserTokensAsync();
    public Task<User?> GetUserById(string userId);

    // AUTH-05: case-insensitive, the user being renamed excluded.
    public Task<bool> ExistsUsername(string username, Guid excludedUserId);
    public Task UpdateUser(User user);

    // AUTH-06: revoke every session of the user but the current one.
    public Task DeleteUserTokensExcept(Guid userId, string keptJti);

    // AUTH-07: names of the households where the user is the only admin.
    public Task<List<string>> GetHouseholdsWhereLastAdmin(Guid userId);

    // AUTH-07: memberships and tokens go with it (FK cascade).
    public Task DeleteUser(User user);
}
